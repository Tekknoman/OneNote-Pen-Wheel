using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace OneNotePenWheel;

enum WheelAction { Undo, Redo, StrokeEraser, PointEraser }

class PenInfo
{
    public AutomationElement El = null!;
    public double X, Y, W, H;
}

static class Driver
{
    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr handle, out NativeRect bounds);

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    public static Rectangle GetWindowBounds(IntPtr handle) =>
        GetWindowRect(handle, out var bounds)
            ? Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom)
            : Rectangle.Empty;

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr handle);

    public static async Task<bool> RunAction(AutomationElement window, WheelAction action, Action<string> report)
    {
        try
        {
            var handle = new IntPtr(window.Current.NativeWindowHandle);
            if (handle == IntPtr.Zero) return false;
            if (GetForegroundWindow() != handle) SetForegroundWindow(handle);
            if (GetForegroundWindow() != handle) return false;

            if (action is WheelAction.Undo or WheelAction.Redo)
            {
                SendKeys.SendWait(action == WheelAction.Undo ? "^z" : "^y");
                return true;
            }

            return await SelectEraser(window, handle, action, report);
        }
        catch (Exception ex) when (IsAutomationFailure(ex))
        {
            report($"OneNote automation: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    static bool IsAutomationFailure(Exception ex) =>
        ex is ElementNotAvailableException or ElementNotEnabledException or InvalidOperationException or COMException;

    static readonly Regex EraserName = new(@"eraser|radier", RegexOptions.IgnoreCase);
    static readonly Regex StrokeMode = new(
        @"stroke\s+eraser|^stroke$|\b(?:freihand\s*)?strich[\s-]*radier|radier.*(?:freihandstrich|strich|ganze)", RegexOptions.IgnoreCase);
    static readonly Regex PointMode = new(
        @"(?:point|small|medium|large)\s+eraser|^(?:small|medium|large|point)(?:\s*\(.*\))?$|punkt[\s-]*radier|klein\w*\s+radier|radier.*(?:punkt|klein)", RegexOptions.IgnoreCase);
    static readonly Regex MenuName = new(@"menu|menü|dropdown|drop-down|options|optionen",
        RegexOptions.IgnoreCase);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    static async Task<bool> SelectEraser(AutomationElement window, IntPtr handle,
        WheelAction action, Action<string> report)
    {
        int processId = window.Current.ProcessId;
        var mode = action == WheelAction.StrokeEraser ? StrokeMode : PointMode;
        var previousPen = FindPens(window).FirstOrDefault(pen => IsSelected(pen.El));
        report(previousPen == null ? "No selected pen found before switching."
            : "Previous pen: " + previousPen.El.Current.Name);
        var ribbon = VisibleControls(window);
        var erasers = ribbon.Where(item => EraserName.IsMatch(item.Current.Name)).ToArray();
        report("Ribbon eraser controls: " + Describe(erasers));

        // Office may put the dropdown on a child of the named split button.
        var dropdowns = erasers.Concat(erasers.SelectMany(item => VisibleControls(item)))
            .Distinct().ToArray();
        bool opened = false;
        foreach (var item in dropdowns)
        {
            if (!item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var pattern)) continue;
            var expand = (ExpandCollapsePattern)pattern;
            if (expand.Current.ExpandCollapseState == ExpandCollapseState.LeafNode) continue;
            if (expand.Current.ExpandCollapseState == ExpandCollapseState.Collapsed)
            {
                try { expand.Expand(); }
                catch (Exception ex) when (IsAutomationFailure(ex))
                {
                    // Office can open the popup while invalidating the original ribbon element.
                    report("Dropdown expand returned: " + ex.Message);
                }
            }
            opened = true;
            break;
        }

        if (!opened)
        {
            foreach (var item in dropdowns)
            {
                if (MenuName.IsMatch(item.Current.Name) && InvokeControl(item))
                {
                    opened = true;
                    break;
                }
            }
        }

        if (!opened)
        {
            report("No accessible eraser dropdown found.");
            return false;
        }

        string visibleOptions = "";
        for (int attempt = 0; attempt < 12; attempt++)
        {
            await Task.Delay(70);
            var foreground = GetForegroundWindow();
            GetWindowThreadProcessId(foreground, out uint foregroundProcess);
            if (foreground != IntPtr.Zero && foregroundProcess != (uint)processId)
            {
                report("OneNote lost foreground focus while opening its eraser menu.");
                return false;
            }

            AutomationElement? chosen = null;
            try
            {
                var popups = AutomationElement.RootElement.FindAll(TreeScope.Children,
                    new PropertyCondition(AutomationElement.ProcessIdProperty, processId))
                    .Cast<AutomationElement>().Where(item => item.Current.NativeWindowHandle != handle.ToInt64());
                var options = VisibleControls(window).Concat(popups.SelectMany(VisibleControls))
                    .Concat(FocusedMenuControls(processId))
                    .Distinct().Where(item => !ribbon.Contains(item) &&
                        (EraserName.IsMatch(item.Current.Name) || mode.IsMatch(item.Current.Name) ||
                         item.Current.ControlType == ControlType.MenuItem)).ToArray();
                visibleOptions = Describe(options);
                foreach (var item in options)
                {
                    if (!mode.IsMatch(item.Current.Name)) continue;
                    string name = item.Current.Name;
                    if (!InvokeControl(item) && !ActivateFocusedMenuItem(item, processId)) continue;
                    report("Selected eraser control: " + name);
                    chosen = item;
                    break;
                }
            }
            catch (Exception ex) when (IsAutomationFailure(ex))
            {
                report("Eraser popup scan: " + ex.Message);
            }

            if (chosen == null) continue;

            await Task.Delay(180);
            if (previousPen != null && GetForegroundWindow() == handle)
            {
                SelectPen(previousPen);
                if (!IsSelected(previousPen.El))
                {
                    var refreshed = FindPens(window).FirstOrDefault(pen =>
                        pen.X == previousPen.X && pen.Y == previousPen.Y);
                    if (refreshed != null) SelectPen(refreshed);
                    report(refreshed != null && IsSelected(refreshed.El)
                        ? "Previous pen restored." : "Could not confirm previous pen was restored.");
                }
                else report("Previous pen restored.");
            }
            return true;
        }

        report("Eraser dropdown opened. Visible options: " + visibleOptions);
        return false;
    }

    static IEnumerable<AutomationElement> FocusedMenuControls(int processId)
    {
        var focused = AutomationElement.FocusedElement;
        if (focused == null || focused.Current.ProcessId != processId) yield break;
        yield return focused;
        var parent = TreeWalker.RawViewWalker.GetParent(focused);
        if (parent != null && parent.Current.ProcessId == processId &&
            (parent.Current.ControlType == ControlType.Menu || focused.Current.ControlType == ControlType.MenuItem))
            foreach (var item in VisibleControls(parent)) yield return item;
    }

    static bool ActivateFocusedMenuItem(AutomationElement item, int processId)
    {
        if (item.Current.ControlType != ControlType.MenuItem || !item.Current.IsKeyboardFocusable)
            return false;
        item.SetFocus();
        GetWindowThreadProcessId(GetForegroundWindow(), out uint foregroundProcess);
        if (foregroundProcess != (uint)processId || !item.Equals(AutomationElement.FocusedElement))
            return false;
        SendKeys.SendWait("{ENTER}");
        return true;
    }

    static bool IsSelected(AutomationElement element)
    {
        try
        {
            return element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pattern) &&
                ((SelectionItemPattern)pattern).Current.IsSelected;
        }
        catch (Exception ex) when (IsAutomationFailure(ex)) { return false; }
    }

    static AutomationElement[] VisibleControls(AutomationElement root) =>
        root.FindAll(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.IsOffscreenProperty, false),
            new PropertyCondition(AutomationElement.IsEnabledProperty, true)))
            .Cast<AutomationElement>().ToArray();

    static string Describe(IEnumerable<AutomationElement> controls) =>
        string.Join(", ", controls.Select(item => item.Current.Name + " [" +
            item.Current.ControlType.ProgrammaticName + "]").Distinct().Take(20));

    static bool InvokeControl(AutomationElement item)
    {
        if (item.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
        {
            ((InvokePattern)invoke).Invoke();
            return true;
        }
        if (item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select))
        {
            ((SelectionItemPattern)select).Select();
            return true;
        }
        return false;
    }

    static readonly Regex PenName = new Regex(
        @"\b(pens?|highlighters?|stift(?:e)?|textmarker|textmarkierer)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsOneNoteWindow(IntPtr active)
    {
        GetWindowThreadProcessId(active, out uint processId);
        if (processId == 0) return false;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return string.Equals(process.ProcessName, "ONENOTE", StringComparison.OrdinalIgnoreCase)
                && process.MainWindowHandle == active;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    public static List<PenInfo> FindPens(AutomationElement win)
    {
        var list = new List<PenInfo>();
        var windowBounds = win.Current.BoundingRectangle;
        var cond = new AndCondition(
            new PropertyCondition(AutomationElement.IsSelectionItemPatternAvailableProperty, true),
            new PropertyCondition(AutomationElement.IsOffscreenProperty, false));
        var request = new CacheRequest
        {
            TreeScope = TreeScope.Element,
            TreeFilter = Automation.RawViewCondition,
            AutomationElementMode = AutomationElementMode.Full
        };
        request.Add(AutomationElement.NameProperty);
        request.Add(AutomationElement.BoundingRectangleProperty);

        AutomationElementCollection candidates;
        using (request.Activate())
            candidates = win.FindAll(TreeScope.Descendants, cond);

        foreach (AutomationElement e in candidates)
        {
            if (!PenName.IsMatch(e.Cached.Name)) continue;

            var r = e.Cached.BoundingRectangle;
            if (r.Width < 5 || r.Height < 5 || !windowBounds.Contains(r)) continue;

            list.Add(new PenInfo { El = e, X = r.X, Y = r.Y, W = r.Width, H = r.Height });
        }

        return list.OrderBy(p => p.X).ThenBy(p => p.Y).Take(8).ToList();
    }

    public static Bitmap Capture(PenInfo p)
    {
        var bmp = new Bitmap((int)p.W, (int)p.H);
        try
        {
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen((int)p.X, (int)p.Y, 0, 0, bmp.Size);
            return bmp;
        }
        catch
        {
            bmp.Dispose();
            throw;
        }
    }

    public static bool SelectDisplayedPen(PenInfo pen)
    {
        try
        {
            var current = pen.El.Current;
            var bounds = current.BoundingRectangle;
            if (bounds.X != pen.X || bounds.Y != pen.Y || bounds.Width != pen.W ||
                bounds.Height != pen.H || current.Name != pen.El.Cached.Name)
                return false;

            return TrySelectPen(pen);
        }
        catch (Exception ex) when (IsAutomationFailure(ex)) { return false; }
    }

    public static void SelectPen(PenInfo pen)
    {
        try { TrySelectPen(pen); }
        catch (Exception ex) when (IsAutomationFailure(ex)) { }
    }

    static bool TrySelectPen(PenInfo pen)
    {
        if (pen.El.Current.IsOffscreen || !pen.El.Current.IsEnabled ||
            !pen.El.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pattern))
            return false;

        ((SelectionItemPattern)pattern).Select();
        return true;
    }
}
