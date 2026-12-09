using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OneNotePenWheel;

class PenWheel : Form
{
    const int R = 150;
    const int INNER = 45;
    const int GripCenter = 5 + R;
    const int WheelTop = 38;
    const int GripY = WheelTop + R;
    static readonly (Rectangle Bounds, string Label, WheelAction Action)[] Toolbar =
    {
        (new Rectangle(7, 3, 58, 34), "Undo", WheelAction.Undo),
        (new Rectangle(69, 3, 58, 34), "Redo", WheelAction.Redo),
        (new Rectangle(131, 3, 84, 34), "Stroke eraser", WheelAction.StrokeEraser),
        (new Rectangle(219, 3, 84, 34), "Point eraser", WheelAction.PointEraser)
    };

    readonly List<Bitmap> imgs;
    readonly Action<int> onPick;
    readonly Action<WheelAction> onAction;
    WheelAction? penAction;
    readonly Point anchor;
    readonly bool exactTapPosition;

    int hot = -1;
    bool dragging;
    Point dragOffset;
    public Action<Point>? Moved;
    public Point GripScreenPosition => PointToScreen(new Point(GripCenter, GripY));

    public bool ContainsScreenPoint(Point point)
    {
        var client = PointToClient(point);
        double dx = client.X - GripCenter;
        double dy = client.Y - GripY;
        return dx * dx + dy * dy <= R * R || ToolbarHit(client).HasValue;
    }

    public PenWheel(List<Bitmap> imgs, Action<int> onPick, Action<WheelAction> onAction,
        Point at, bool exactTapPosition)
    {
        this.imgs = imgs;
        this.onPick = onPick;
        this.onAction = onAction;
        this.exactTapPosition = exactTapPosition;
        anchor = at;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None; // Painting and hit testing share pixel coordinates.
        ClientSize = new Size(2 * R + 10, WheelTop + 2 * R + 5);
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;

        // Start on the tap's monitor before the window handle is created.
        Location = new Point(at.X - GripCenter, at.Y - GripY);

    }

    static WheelAction? ToolbarHit(Point point)
    {
        foreach (var item in Toolbar)
            if (item.Bounds.Contains(point)) return item.Action;
        return null;
    }

    public void BeginPenAction(Point screenPoint)
    {
        penAction = ToolbarHit(PointToClient(screenPoint));
        if (penAction.HasValue) Invalidate();
    }

    public void EndPenAction()
    {
        if (penAction is WheelAction action) RunAction(action);
    }

    void RunAction(WheelAction action)
    {
        Close();
        onAction(action);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (exactTapPosition) AlignGrip();
    }

    protected override void OnShown(EventArgs e)
    {
        AlignGrip();
        base.OnShown(e);
    }

    void AlignGrip()
    {
        var grip = GripScreenPosition;
        int x = Left + anchor.X - grip.X;
        int y = Top + anchor.Y - grip.Y;

        // Keyboard and tray launches keep the wheel inside the working area.
        // Pen launches keep the grip directly on the tap, including at edges.
        if (!exactTapPosition)
        {
            var area = Screen.FromPoint(anchor).WorkingArea;
            x = Math.Max(area.Left, Math.Min(area.Right - Width, x));
            y = Math.Max(area.Top, Math.Min(area.Bottom - Height, y));
        }

        Location = new Point(x, y);
    }

    float Sweep => 360f / imgs.Count;

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        DrawToolbar(g);
        g.SmoothingMode = SmoothingMode.None;

        var outer = new Rectangle(5, WheelTop, 2 * R, 2 * R);
        var inner = new Rectangle(
            GripCenter - INNER, GripY - INNER, 2 * INNER, 2 * INNER);

        using (var gripFill = new SolidBrush(Color.FromArgb(60, 60, 60)))
        {
            g.FillEllipse(gripFill, inner);
            g.DrawEllipse(Pens.Gray, inner);
        }

        using (var gripFont = new Font("Segoe UI Symbol", 18f))
        {
            var sz = g.MeasureString("✥", gripFont);
            g.DrawString("✥", gripFont, Brushes.LightGray,
                GripCenter - sz.Width / 2, GripY - sz.Height / 2);
        }

        for (int i = 0; i < imgs.Count; i++)
        {
            float start = -90 + i * Sweep - Sweep / 2;

            using var path = new GraphicsPath();
            path.AddArc(outer, start, Sweep);
            path.AddArc(inner, start + Sweep, -Sweep);
            path.CloseFigure();

            using var fill = new SolidBrush(
                i == hot ? Color.FromArgb(90, 90, 90) : Color.FromArgb(40, 40, 40));
            g.FillPath(fill, path);
            g.DrawPath(Pens.Gray, path);

            double mid = (start + Sweep / 2) * Math.PI / 180;
            double rad = (R + INNER) / 2.0;
            float cx = GripCenter + (float)(Math.Cos(mid) * rad);
            float cy = GripY + (float)(Math.Sin(mid) * rad);

            var img = imgs[i];
            float scale = Math.Min(60f / img.Width, 60f / img.Height);
            float w = img.Width * scale;
            float h = img.Height * scale;
            g.DrawImage(img, cx - w / 2, cy - h / 2, w, h);
        }
        base.OnPaint(e);
    }

    void DrawToolbar(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var hover = ToolbarHit(PointToClient(Cursor.Position));
        using var font = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel);
        using var border = new Pen(Color.FromArgb(95, 110, 135));
        foreach (var item in Toolbar)
        {
            var bounds = item.Bounds;
            const int corner = 12;
            using var shape = new GraphicsPath();
            shape.AddArc(bounds.Left, bounds.Top, corner, corner, 180, 90);
            shape.AddArc(bounds.Right - corner, bounds.Top, corner, corner, 270, 90);
            shape.AddArc(bounds.Right - corner, bounds.Bottom - corner, corner, corner, 0, 90);
            shape.AddArc(bounds.Left, bounds.Bottom - corner, corner, corner, 90, 90);
            shape.CloseFigure();
            using var fill = new SolidBrush(penAction == item.Action || hover == item.Action
                ? Color.FromArgb(58, 84, 122) : Color.FromArgb(35, 42, 54));
            g.FillPath(fill, shape);
            g.DrawPath(border, shape);
            TextRenderer.DrawText(g, item.Label, font, bounds, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    int HitTest(int mx, int my)
    {
        double dx = mx - GripCenter;
        double dy = my - GripY;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        if (distance < INNER || distance > R) return -1;

        double angle = Math.Atan2(dy, dx) * 180 / Math.PI;
        double relative = ((angle + 90 + Sweep / 2) % 360 + 360) % 360;
        return (int)(relative / Sweep) % imgs.Count;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging)
        {
            var screen = PointToScreen(e.Location);
            Location = new Point(screen.X - dragOffset.X, screen.Y - dragOffset.Y);
            return;
        }

        Invalidate(new Rectangle(0, 0, ClientSize.Width, WheelTop));
        int hit = HitTest(e.X, e.Y);
        if (hit != hot)
        {
            hot = hit;
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (ToolbarHit(e.Location) is WheelAction action)
        {
            RunAction(action);
            return;
        }

        double dx = e.X - GripCenter;
        double dy = e.Y - GripY;

        if (Math.Sqrt(dx * dx + dy * dy) < INNER)
        {
            dragging = true;
            dragOffset = e.Location;
            Capture = true;
            return;
        }

        int hit = HitTest(e.X, e.Y);
        if (hit >= 0) onPick(hit);
        Close();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            dragging = false;
            Capture = false;
            Moved?.Invoke(GripScreenPosition);
        }

        base.OnMouseUp(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        foreach (var bitmap in imgs) bitmap.Dispose();
        base.OnFormClosed(e);
    }
}
