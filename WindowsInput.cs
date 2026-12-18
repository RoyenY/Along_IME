using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class WindowsInput
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Key, Scan;
        public uint Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputValue
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputValue Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X, Y;
    }

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);

    public static bool TryCaret(IntPtr target, out Point location, out int height)
    {
        location = Point.Empty;
        height = 0;
        var info = new GuiThreadInfo { Size = Marshal.SizeOf(typeof(GuiThreadInfo)) };
        if (!GetGUIThreadInfo(0, ref info) || info.Active != target || info.Caret == IntPtr.Zero ||
            info.Bottom <= info.Top) return false;
        var point = new NativePoint { X = info.Left, Y = info.Top };
        if (!ClientToScreen(info.Caret, ref point)) return false;
        location = new Point(point.X, point.Y);
        height = info.Bottom - info.Top;
        return true;
    }

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    public static IntPtr FocusedControl(IntPtr target)
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf(typeof(GuiThreadInfo)) };
        if (!GetGUIThreadInfo(0, ref info) || info.Active != target) return target;
        return info.Focus == IntPtr.Zero ? target : info.Focus;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    private static Input KeyEvent(ushort key, ushort scan, uint flags)
    {
        var input = new Input { Type = 1 };
        input.Value.Keyboard = new KeyboardInput { Key = key, Scan = scan, Flags = flags };
        return input;
    }

    public static bool Text(IntPtr target, string text)
    {
        var events = new Input[text.Length * 2];
        for (int i = 0; i < text.Length; i++)
        {
            events[i * 2] = KeyEvent(0, text[i], 4);
            events[i * 2 + 1] = KeyEvent(0, text[i], 4 | 2);
        }
        return Send(target, events);
    }

    public static bool Key(IntPtr target, Keys key)
    {
        return Send(target, new[] { KeyEvent((ushort)key, 0, 0), KeyEvent((ushort)key, 0, 2) });
    }

    private static bool Send(IntPtr target, Input[] events)
    {
        return target != IntPtr.Zero && GetForegroundWindow() == target &&
            SendInput((uint)events.Length, events, Marshal.SizeOf(typeof(Input))) == events.Length;
    }
}
