using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OneNotePenWheel;

readonly record struct PenTap(
    Point Anchor, Point CursorAtContact, Point? PhysicalCursorAtContact,
    Point MessageCursorAtContact, Point CursorAtRelease, Point? DigitizerAtContact);

sealed class PenGesture
{
    const ushort Digitizer = 0x0D;
    const ushort GenericDesktop = 0x01;
    const ushort X = 0x30, Y = 0x31;
    const int Success = 0x00110000;

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    struct AxisCaps
    {
        [FieldOffset(2)] public byte ReportId;
        [FieldOffset(6)] public ushort Collection;
        [FieldOffset(15)] public byte Absolute;
        [FieldOffset(40)] public int Minimum;
        [FieldOffset(44)] public int Maximum;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    static extern bool GetPointerDeviceRects(IntPtr device, out NativeRect digitizer,
        out NativeRect display);

    [DllImport("hid.dll")]
    static extern int HidP_GetSpecificValueCaps(int type, ushort page, ushort collection,
        ushort usage, [Out] AxisCaps[] caps, ref ushort count, IntPtr preparsed);

    [DllImport("hid.dll")]
    static extern int HidP_GetUsageValue(int type, ushort page, ushort collection,
        ushort usage, out uint value, IntPtr preparsed, IntPtr report, uint length);

    [StructLayout(LayoutKind.Sequential)]
    struct Device
    {
        public ushort Page, Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [DllImport("user32.dll")]
    static extern bool RegisterRawInputDevices(Device[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    static extern bool GetPhysicalCursorPos(out Point point);

    [DllImport("user32.dll")]
    static extern uint GetMessagePos();

    [DllImport("user32.dll")]
    static extern uint GetRawInputData(
        IntPtr input, uint command, IntPtr data, ref uint size, uint header);

    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")]
    static extern uint GetDeviceInfo(
        IntPtr device, uint command, IntPtr data, ref uint size);

    [DllImport("hid.dll")]
    static extern int HidP_GetUsages(
        int type, ushort page, ushort collection, [Out] ushort[] usages,
        ref uint count, IntPtr preparsed, IntPtr report, uint length);

    [DllImport("hid.dll")]
    static extern int HidP_GetButtonCaps(
        int type, IntPtr caps, ref ushort count, IntPtr preparsed);

    IntPtr currentDevice, window;
    byte[] descriptor = Array.Empty<byte>();
    int contactReport = -1;
    bool down, eligible;
    Point start, previous;
    Point? physicalStart;
    Point? digitizerStart;
    AxisCaps? xAxis, yAxis;
    Point messageStart;
    long started, last = -100000;

    public bool Register(IntPtr target) => RegisterRawInputDevices(
        new[] { new Device { Page = Digitizer, Usage = 2, Flags = 0x100, Target = target } },
        1, (uint)Marshal.SizeOf<Device>());

    static bool Near(Point a, Point b, Size size) =>
        Math.Abs(a.X - b.X) <= size.Width && Math.Abs(a.Y - b.Y) <= size.Height;

    void LoadDevice(IntPtr device)
    {
        currentDevice = device;
        down = false;
        last = -100000;
        contactReport = -1;
        xAxis = yAxis = null;
        descriptor = Array.Empty<byte>();

        uint size = 0;
        if (GetDeviceInfo(device, 0x20000005, IntPtr.Zero, ref size) != 0 ||
            size == 0 || size > 1048576) return;

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetDeviceInfo(device, 0x20000005, buffer, ref size) == uint.MaxValue)
                return;

            descriptor = new byte[(int)size];
            Marshal.Copy(buffer, descriptor, 0, (int)size);

            // Find the HID input report containing the Tip Switch usage.
            const int capSize = 72;
            ushort count = 256;
            var caps = Marshal.AllocHGlobal(count * capSize);
            try
            {
                if (HidP_GetButtonCaps(0, caps, ref count, buffer) != Success) return;

                for (int i = 0; i < count; i++)
                {
                    var cap = IntPtr.Add(caps, i * capSize);
                    int first = (ushort)Marshal.ReadInt16(cap, 56);
                    int end = Marshal.ReadByte(cap, 12) != 0
                        ? (ushort)Marshal.ReadInt16(cap, 58)
                        : first;

                    if (Marshal.ReadInt16(cap) == Digitizer && first <= 0x42 && end >= 0x42)
                        contactReport = Marshal.ReadByte(cap, 2);
                }
            }
            finally { Marshal.FreeHGlobal(caps); }

            xAxis = FindAxis(buffer, X);
            yAxis = FindAxis(buffer, Y);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    AxisCaps? FindAxis(IntPtr preparsed, ushort usage)
    {
        var caps = new AxisCaps[32];
        ushort count = (ushort)caps.Length;
        if (HidP_GetSpecificValueCaps(0, GenericDesktop, 0, usage, caps, ref count,
            preparsed) != Success) return null;

        for (int i = 0; i < count; i++)
        {
            var axis = caps[i];
            if (axis.ReportId == contactReport && axis.Absolute != 0 &&
                axis.Minimum >= 0 && axis.Maximum > axis.Minimum)
                return axis;
        }
        return null;
    }

    Point? ReadDigitizerPosition(IntPtr preparsed, IntPtr report, uint length)
    {
        if (xAxis is not AxisCaps x || yAxis is not AxisCaps y ||
            HidP_GetUsageValue(0, GenericDesktop, x.Collection, X, out uint rawX,
                preparsed, report, length) != Success ||
            HidP_GetUsageValue(0, GenericDesktop, y.Collection, Y, out uint rawY,
                preparsed, report, length) != Success ||
            rawX < x.Minimum || rawX > x.Maximum || rawY < y.Minimum || rawY > y.Maximum)
            return null;

        Rectangle screen;
        if (GetPointerDeviceRects(currentDevice, out _, out var display) &&
            display.Right > display.Left && display.Bottom > display.Top)
        {
            screen = Rectangle.FromLTRB(display.Left, display.Top, display.Right, display.Bottom);
        }
        else
        {
            // Raw Input and the pointer stack may expose different device handles.
            var screens = Screen.AllScreens;
            if (screens.Length != 1) return null;
            screen = screens[0].Bounds;
        }

        return new Point(MapAxis(rawX, x, screen.Left, screen.Width),
            MapAxis(rawY, y, screen.Top, screen.Height));
    }

    static int MapAxis(uint raw, AxisCaps axis, int origin, int pixels) =>
        origin + (int)Math.Round((raw - (double)axis.Minimum) /
            (axis.Maximum - (double)axis.Minimum) * (pixels - 1));

    public PenTap? Read(IntPtr input, out Point? drawingContact, out bool contactReleased)
    {
        drawingContact = null;
        contactReleased = false;
        uint header = (uint)(8 + 2 * IntPtr.Size);
        uint size = 0;

        if (GetRawInputData(input, 0x10000003, IntPtr.Zero, ref size, header) != 0 ||
            size < header + 8 || size > 1048576) return null;

        var data = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(input, 0x10000003, data, ref size, header) != size ||
                Marshal.ReadInt32(data) != 2) return null;

            var device = Marshal.ReadIntPtr(data, 8);
            if (device != currentDevice) LoadDevice(device);
            if (contactReport < 0) return null;

            int length = Marshal.ReadInt32(data, (int)header);
            int reports = Marshal.ReadInt32(data, (int)header + 4);

            if (length <= 0 || reports <= 0 ||
                (long)length * reports > size - header - 8) return null;

            var pin = GCHandle.Alloc(descriptor, GCHandleType.Pinned);
            try
            {
                for (int i = 0; i < reports; i++)
                {
                    var report = IntPtr.Add(data, (int)header + 8 + i * length);
                    if (contactReport != 0 && Marshal.ReadByte(report) != contactReport)
                        continue;

                    var usages = new ushort[64];
                    uint count = (uint)usages.Length;

                    if (HidP_GetUsages(0, Digitizer, 0, usages, ref count,
                        pin.AddrOfPinnedObject(), report, (uint)length) != Success)
                        continue;

                    bool touching = Array.IndexOf(usages, (ushort)0x42, 0, (int)count) >= 0;
                    bool barrel = Array.IndexOf(usages, (ushort)0x44, 0, (int)count) >= 0 ||
                                  Array.IndexOf(usages, (ushort)0x5A, 0, (int)count) >= 0;

                    var pos = Cursor.Position;
                    long now = Environment.TickCount64;
                    var active = Driver.GetForegroundWindow();

                    if (touching && !down)
                    {
                        if (active != window) last = -100000;
                        window = active;
                        start = pos;
                        digitizerStart = ReadDigitizerPosition(pin.AddrOfPinnedObject(),
                            report, (uint)length);
                        physicalStart = GetPhysicalCursorPos(out var physical) ? physical : null;
                        uint messagePos = GetMessagePos();
                        messageStart = new Point(unchecked((short)messagePos),
                            unchecked((short)(messagePos >> 16)));
                        started = now;
                        eligible = barrel;
                        if (!barrel)
                            drawingContact = digitizerStart ?? physicalStart ?? start;
                    }

                    if (touching)
                        eligible &= barrel && Near(start, pos, SystemInformation.DragSize);

                    bool released = down && !touching;
                    down = touching;
                    if (!released) continue;
                    contactReleased = true;

                    if (!eligible || active != window ||
                        now - started > SystemInformation.DoubleClickTime ||
                        !Near(start, pos, SystemInformation.DragSize))
                    {
                        last = -100000;
                        continue;
                    }

                    if (now - last <= SystemInformation.DoubleClickTime &&
                        Near(previous, pos, SystemInformation.DoubleClickSize))
                    {
                        last = -100000;
                        return new PenTap(digitizerStart ?? physicalStart ?? start,
                            start, physicalStart, messageStart, pos, digitizerStart);
                    }

                    previous = pos;
                    last = now;
                }
            }
            finally { pin.Free(); }
        }
        finally { Marshal.FreeHGlobal(data); }

        return null;
    }
}
