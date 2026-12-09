using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace OneNotePenWheel;

class Host : Form
{
    const int WM_INPUT = 0x00FF;
    const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);

    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr h, int id);

    readonly PenGesture gesture = new();
    readonly NotifyIcon tray;
    PenWheel? wheel;
    string? lastPlacement;
    string? lastOpeningTiming;
    DateTime lastClosed = DateTime.MinValue;
    readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 500 };
    Task<PenSnapshot?>? refresh;
    PenSnapshot? snapshot;
    bool opening;
    long nextRefresh;

    sealed record PenSnapshot(IntPtr Handle, Rectangle Bounds, AutomationElement Window,
        List<PenInfo> Pens, long LookupMs, long ScanMs);

    static readonly string PosFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "OneNotePenWheel", "pos.txt");

    public Host(EventWaitHandle signal)
    {
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        Opacity = 0;

        tray = new NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Visible = true,
            Text = "OneNote Pen Wheel (Ctrl+Alt+F10)"
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Reset wheel position", null, (s, e) => ResetPos());
        var placement = menu.Items.Add("Copy last pen placement", null, (s, e) =>
        {
            if (lastPlacement is string report) Clipboard.SetText(report);
        });
        var timing = menu.Items.Add("Copy last wheel timing", null, (s, e) =>
        {
            if (lastOpeningTiming is string report) Clipboard.SetText(report);
        });
        menu.Opening += (s, e) =>
        {
            placement.Enabled = lastPlacement != null;
            timing.Enabled = lastOpeningTiming != null;
        };
        menu.Items.Add("Quit", null, (s, e) =>
        {
            tray.Visible = false;
            Application.Exit();
        });
        tray.ContextMenuStrip = menu;

        if (!gesture.Register(Handle))
        {
            tray.ShowBalloonTip(3000, "OneNote Pen Wheel",
                "Windows could not register the pen gesture.", ToolTipIcon.Warning);
        }

        new Thread(() =>
        {
            while (true)
            {
                signal.WaitOne();
                BeginInvoke((Action)ShowWheel);
            }
        })
        { IsBackground = true }.Start();

        refreshTimer.Tick += (s, e) => RefreshInBackground();
        refreshTimer.Start();
    }

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(false);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!RegisterHotKey(Handle, 1, 0x0001 | 0x0002 | 0x4000, (uint)Keys.F10))
        {
            BeginInvoke((Action)(() => tray.ShowBalloonTip(3000, "OneNote Pen Wheel",
                "Could not register Ctrl+Alt+F10. It may already be in use.",
                ToolTipIcon.Warning)));
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterHotKey(Handle, 1);
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) refreshTimer.Dispose();
        base.Dispose(disposing);
    }

    static Icon LoadTrayIcon()
    {
        using var stream = typeof(Host).Assembly.GetManifestResourceStream("PenWheel.ico")!;
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT)
        {
            var tap = gesture.Read(m.LParam, out var drawingContact, out bool contactReleased);
            if (tap is PenTap gestureTap)
            {
                long released = Stopwatch.GetTimestamp();
                BeginInvoke((Action)(() => OpenWheel(gestureTap, released)));
            }
            else if (wheel is { IsDisposed: false, Visible: true } openWheel)
            {
                if (drawingContact is Point point)
                {
                    if (!openWheel.ContainsScreenPoint(point)) openWheel.Close();
                    else openWheel.BeginPenAction(point);
                }
                if (contactReleased && !openWheel.IsDisposed) openWheel.EndPenAction();
            }
        }

        if (m.Msg == WM_HOTKEY)
            ShowWheel();

        base.WndProc(ref m);
    }

    static Point? LoadPos()
    {
        try
        {
            var p = File.ReadAllText(PosFile).Split(',');
            return new Point(int.Parse(p[0]), int.Parse(p[1]));
        }
        catch { return null; }
    }

    static void SavePos(Point center)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PosFile)!);
            File.WriteAllText(PosFile, $"{center.X},{center.Y}");
        }
        catch { }
    }

    static void ResetPos()
    {
        try { File.Delete(PosFile); }
        catch { }
    }

    void ShowWheel() => OpenWheel(null, Stopwatch.GetTimestamp());

    static PenSnapshot? ReadPens(IntPtr handle, Rectangle bounds)
    {
        if (Driver.GetForegroundWindow() != handle || !Driver.IsOneNoteWindow(handle))
            return null;

        long started = Stopwatch.GetTimestamp();
        var window = AutomationElement.FromHandle(handle);
        long foundWindow = Stopwatch.GetTimestamp();
        var pens = Driver.FindPens(window);
        return Driver.GetWindowBounds(handle) == bounds
            ? new PenSnapshot(handle, bounds, window, pens,
                (long)Stopwatch.GetElapsedTime(started, foundWindow).TotalMilliseconds,
                (long)Stopwatch.GetElapsedTime(foundWindow).TotalMilliseconds)
            : null;
    }

    Task<PenSnapshot?> Refresh(IntPtr handle, Rectangle bounds) =>
        refresh = Task.Run(() => ReadPens(handle, bounds));

    async void RefreshInBackground()
    {
        if (opening || refresh != null || wheel is { IsDisposed: false, Visible: true })
            return;

        var active = Driver.GetForegroundWindow();
        var bounds = Driver.GetWindowBounds(active);
        if (snapshot is { } current && (current.Handle != active || current.Bounds != bounds))
        {
            snapshot = null;
            nextRefresh = 0;
        }

        if (bounds.IsEmpty || Environment.TickCount64 < nextRefresh) return;
        try
        {
            var updated = await Refresh(active, bounds);
            if (Driver.GetForegroundWindow() == active && Driver.GetWindowBounds(active) == bounds)
                snapshot = updated;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or ElementNotAvailableException)
        {
            snapshot = null;
        }
        finally
        {
            refresh = null;
            nextRefresh = Environment.TickCount64 + (snapshot is { Pens.Count: > 0 } ? 5000 : 1000);
        }
    }

    async void OpenWheel(PenTap? tap, long triggered)
    {
        long started = Stopwatch.GetTimestamp();
        if (wheel != null && !wheel.IsDisposed && wheel.Visible)
        {
            wheel.Close();
            return;
        }

        if (opening || (DateTime.Now - lastClosed).TotalMilliseconds < 700)
            return;

        var imgs = new List<Bitmap>();
        opening = true;

        try
        {
            var active = Driver.GetForegroundWindow();
            var bounds = Driver.GetWindowBounds(active);
            if (bounds.IsEmpty) return;
            var data = snapshot;
            bool prepared = data?.Handle == active && data.Bounds == bounds && data.Pens.Count > 0;
            if (!prepared)
            {
                // Reuse a pending scan for this window before starting another one.
                data = refresh is { } pending ? await pending : null;
                if (data?.Handle != active || data.Bounds != bounds)
                {
                    if (Driver.GetForegroundWindow() != active ||
                        Driver.GetWindowBounds(active) != bounds) return;
                    var scan = Refresh(active, bounds);
                    try { snapshot = data = await scan; }
                    finally
                    {
                        refresh = null;
                        nextRefresh = Environment.TickCount64 + 5000;
                    }
                }
            }
            if (data == null || IsDisposed || Driver.GetForegroundWindow() != active ||
                Driver.GetWindowBounds(active) != bounds) return;
            var win = data.Window;
            var pens = data.Pens;
            long foundPens = Stopwatch.GetTimestamp();
            if (pens.Count == 0)
            {
                tray.ShowBalloonTip(2000, "No pens found",
                    "Open the Draw tab in desktop OneNote.", ToolTipIcon.Info);
                return;
            }

            foreach (var pen in pens)
            {
                if (Driver.GetForegroundWindow() != active)
                    return;

                imgs.Add(Driver.Capture(pen));
            }
            long captured = Stopwatch.GetTimestamp();

            var anchor = tap?.Anchor ?? LoadPos();
            if (anchor == null)
            {
                anchor = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            }
            if (Driver.GetForegroundWindow() != active) return;

            var display = new PenWheel(
                imgs,
                i =>
                {
                    if (!Driver.SelectDisplayedPen(pens[i]))
                    {
                        snapshot = null;
                        nextRefresh = 0;
                    }
                },
                action => BeginInvoke((Action)(async () =>
                {
                    bool sent = await Driver.RunAction(win, action, detail =>
                        lastPlacement = (lastPlacement ?? "") + Environment.NewLine + detail);
                    lastPlacement = (lastPlacement ?? "") + $"\r\nToolbar action: {action}. Dispatched: {sent}";
                    if (!sent)
                        tray.ShowBalloonTip(2500, "OneNote Pen Wheel",
                            $"Could not dispatch {action} to OneNote.", ToolTipIcon.Info);
                })),
                anchor.Value,
                exactTapPosition: tap.HasValue);

            display.Moved = SavePos;
            display.FormClosed += (s, e) => lastClosed = DateTime.Now;
            display.Paint += RecordFirstPaint;
            void RecordFirstPaint(object? sender, PaintEventArgs e)
            {
                long painted = Stopwatch.GetTimestamp();
                display.Paint -= RecordFirstPaint;
                lastOpeningTiming =
                    $"Wheel opening ({(tap.HasValue ? "pen" : "shortcut")}): {Elapsed(triggered, painted)} total\r\n" +
                    $"Dispatch: {Elapsed(triggered, started)}, Pen list ({pens.Count}, " +
                    $"{(prepared ? "prepared" : "on demand")}): {Elapsed(started, foundPens)}, " +
                    $"Screen capture: {Elapsed(foundPens, captured)}, Window and paint: {Elapsed(captured, painted)}";
                lastOpeningTiming += $"\r\nSnapshot lookup: {data.LookupMs} ms, snapshot scan: {data.ScanMs} ms";
            }
            if (tap is PenTap contact)
            {
                display.Shown += (s, e) =>
                {
                    var finalGrip = display.GripScreenPosition;
                    string physical = contact.PhysicalCursorAtContact?.ToString() ?? "unavailable";
                    lastPlacement = $"Tap anchor: {contact.Anchor}\r\n" +
                        $"Digitizer at contact: {contact.DigitizerAtContact?.ToString() ?? "unavailable"}\r\n" +
                        $"Cursor.Position at contact: {contact.CursorAtContact}\r\n" +
                        $"Physical cursor at contact: {physical}\r\n" +
                        $"WM_INPUT message cursor at contact: {contact.MessageCursorAtContact}\r\n" +
                        $"Cursor at second release: {contact.CursorAtRelease}\r\n" +
                        $"Cursor at wheel show: {Cursor.Position}\r\n" +
                        $"Final grip centre: {finalGrip}\r\n" +
                        $"Grip minus anchor: {finalGrip - (Size)contact.Anchor}\r\n" +
                        $"Wheel DPI: {display.DeviceDpi}";
                };
            }
            display.Show();
            wheel = display;

            // The wheel now owns the captured images.
            imgs = new List<Bitmap>();
        }
        catch (Exception)
        {
            tray.ShowBalloonTip(2000, "OneNote Pen Wheel",
                "Could not read the OneNote pen buttons.", ToolTipIcon.Warning);
        }
        finally
        {
            opening = false;
            foreach (var bitmap in imgs) bitmap.Dispose();
        }
    }

    static string Elapsed(long start, long end) =>
        $"{Stopwatch.GetElapsedTime(start, end).TotalMilliseconds:F0} ms";
}
