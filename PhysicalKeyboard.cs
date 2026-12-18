using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class PhysicalKeyboard : IDisposable
{
    private delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyEvent
    {
        public uint VirtualKey, ScanCode, Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int type, HookProcedure procedure, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    public const int LanguageHotkey = 1;
    public const int PanelHotkey = 2;
    private readonly Func<Keys, bool, bool, bool> handleKey;
    private readonly Action switchLanguage;
    private readonly Action toggleInput;
    private readonly HookProcedure callback;
    private readonly IntPtr window;
    private readonly HashSet<Keys> consumed = new HashSet<Keys>();
    private readonly HashSet<Keys> modifiers = new HashSet<Keys>();
    private IntPtr hook;
    private Keys shiftTap;
    private bool toggleArmed, combinationUsed;

    public bool Installed { get { return hook != IntPtr.Zero; } }
    public bool ShortcutRegistered { get; private set; }
    public bool PanelShortcutRegistered { get; private set; }

    public PhysicalKeyboard(IntPtr window, Func<Keys, bool, bool, bool> handleKey, Action switchLanguage,
        Action toggleInput)
    {
        this.window = window;
        this.handleKey = handleKey;
        this.switchLanguage = switchLanguage;
        this.toggleInput = toggleInput;
        callback = OnEvent;
        hook = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0); // WH_KEYBOARD_LL
        if (Installed)
            ShortcutRegistered = RegisterHotKey(window, LanguageHotkey, 0x4003, (uint)Keys.Space);
        PanelShortcutRegistered = RegisterHotKey(window, PanelHotkey, 0x4003, (uint)Keys.K);
    }

    private static bool Down(Keys key) { return GetAsyncKeyState((int)key) < 0; }

    private IntPtr OnEvent(int code, IntPtr message, IntPtr data)
    {
        if (code == 0)
        {
            var input = (KeyEvent)Marshal.PtrToStructure(data, typeof(KeyEvent));
            // Let software-generated input, including committed text, pass through.
            if ((input.Flags & 0x10) == 0)
            {
                Keys key = (Keys)input.VirtualKey;
                bool released = (input.Flags & 0x80) != 0;
                ObserveToggleChord(key, released);
                if (released)
                {
                    if (shiftTap == key)
                    {
                        shiftTap = Keys.None;
                        switchLanguage();
                    }
                    if (consumed.Remove(key)) return new IntPtr(1);
                }
                else
                {
                    bool repeat = consumed.Contains(key);
                    bool shortcut = (input.Flags & 0x20) != 0 || Down(Keys.ControlKey) ||
                        Down(Keys.Menu) || Down(Keys.LWin) || Down(Keys.RWin);
                    bool shiftHeld = Down(Keys.ShiftKey);
                    if (key == Keys.LShiftKey || key == Keys.RShiftKey || key == Keys.ShiftKey)
                    {
                        if (!shortcut && !shiftHeld) shiftTap = key;
                        else if (shiftTap != key) shiftTap = Keys.None;
                    }
                    else shiftTap = Keys.None;
                    if ((!repeat || Repeats(key)) && handleKey(key, shortcut, shiftHeld))
                        consumed.Add(key);
                    if (consumed.Contains(key)) return new IntPtr(1);
                }
            }
        }
        return CallNextHookEx(hook, code, message, data);
    }

    private static int ModifierGroup(Keys key)
    {
        switch (key)
        {
            case Keys.LShiftKey: case Keys.RShiftKey: case Keys.ShiftKey: return 1;
            case Keys.LControlKey: case Keys.RControlKey: case Keys.ControlKey: return 2;
            case Keys.LMenu: case Keys.RMenu: case Keys.Menu: return 4;
            default: return 0;
        }
    }

    private void ObserveToggleChord(Keys key, bool released)
    {
        if (ModifierGroup(key) == 0)
        {
            if (!released && modifiers.Count > 0)
            {
                toggleArmed = false;
                combinationUsed = true;
            }
            return;
        }
        if (released) modifiers.Remove(key);
        else modifiers.Add(key);
        int groups = 0;
        foreach (var modifier in modifiers) groups |= ModifierGroup(modifier);
        if (!released && groups == 7 && !combinationUsed)
        {
            toggleArmed = true;
            shiftTap = Keys.None;
        }
        if (released && groups != 7 && toggleArmed)
        {
            toggleArmed = false;
            combinationUsed = true;
            toggleInput();
        }
        if (groups == 0) combinationUsed = false;
    }

    private static bool Repeats(Keys key)
    {
        return (key >= Keys.A && key <= Keys.Z) || key == Keys.Back ||
            key == Keys.PageUp || key == Keys.PageDown;
    }

    public void Dispose()
    {
        if (PanelShortcutRegistered)
        {
            UnregisterHotKey(window, PanelHotkey);
            PanelShortcutRegistered = false;
        }
        if (ShortcutRegistered)
        {
            UnregisterHotKey(window, LanguageHotkey);
            ShortcutRegistered = false;
        }
        if (Installed)
        {
            UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }
        consumed.Clear();
        modifiers.Clear();
    }
}
