using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace HizliSS;

[Flags]
internal enum HotkeyModifiers
{
    None = 0,
    Alt = 0x0001,
    Ctrl = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,
}

/// <summary>A global keyboard shortcut such as Ctrl + Alt + S or F9.</summary>
internal readonly record struct Hotkey(Keys Key, HotkeyModifiers Modifiers)
{
    [JsonIgnore]
    public bool IsNone => Key == Keys.None;

    /// <summary>
    /// True when the shortcut is a key that would be swallowed everywhere — a letter, digit, Tab, … —
    /// which makes it unusable in every other program.
    /// </summary>
    [JsonIgnore]
    public bool IsBareCharacter
    {
        get
        {
            if (Modifiers != HotkeyModifiers.None)
            {
                return false;
            }

            int key = (int)Key;
            bool functionKey = key is >= 0x70 and <= 0x87;
            bool harmlessKey = key is 0x13 or 0x2C or 0x91 or >= 0xA2 and <= 0xB7; // Pause, PrintScreen, Scroll Lock, browser/media keys
            return !(functionKey || harmlessKey);
        }
    }

    /// <summary>
    /// Shortcuts Windows uses for window management; taking one of them over disables it everywhere.
    /// </summary>
    [JsonIgnore]
    public bool IsSystemCombo =>
        Modifiers.HasFlag(HotkeyModifiers.Win)
        || (Modifiers == HotkeyModifiers.Alt && Key is Keys.Tab or Keys.Escape or Keys.F4);

    public override string ToString()
    {
        if (IsNone)
        {
            return "yok";
        }

        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(Key));
        return string.Join(" + ", parts);
    }

    private static string KeyName(Keys key)
    {
        if (key is >= Keys.A and <= Keys.Z) return key.ToString();
        if (key is >= Keys.D0 and <= Keys.D9) return ((int)key - (int)Keys.D0).ToString();
        if (key == Keys.PrintScreen) return "PrtSc";
        if (key is >= (Keys)0xBA and <= (Keys)0xE2) return PunctuationName(key); // OEM keys, labels vary per keyboard
        return new KeysConverter().ConvertToInvariantString(key) ?? key.ToString();
    }

    // "Oemtilde" means nothing to anyone: ask the active keyboard layout what the key types instead
    // (a double quote on a Turkish keyboard, a backtick on a US one).
    private static string PunctuationName(Keys key)
    {
        uint character = MapVirtualKey((uint)key, MAPVK_VK_TO_CHAR);
        return character == 0
            ? new KeysConverter().ConvertToInvariantString(key) ?? key.ToString()
            : $"`{(char)(character & 0xFFFF)}`";
    }

    private const uint MAPVK_VK_TO_CHAR = 2;

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint virtualKey, uint mapType);
}

/// <summary>Thrown when Windows refuses to register a shortcut.</summary>
internal sealed class HotkeyException : Exception
{
    private const int ERROR_HOTKEY_ALREADY_REGISTERED = 1409;

    public HotkeyException(int errorCode)
        : base(errorCode == ERROR_HOTKEY_ALREADY_REGISTERED
            ? "Bu kısayolu başka bir program kullanıyor. Farklı bir tuş seçin."
            : $"Kısayol kaydedilemedi (Windows hata kodu: {errorCode}).")
    {
    }
}

/// <summary>
/// Message-only window that owns the global shortcut and reports every time it is pressed.
/// </summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int HotkeyId = 0x5353; // arbitrary, only has to be unique within this window

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    private Hotkey _registered;

    public event EventHandler? Pressed;

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
    }

    /// <summary>Replaces the current shortcut; throws <see cref="HotkeyException"/> if Windows refuses it.</summary>
    public void Register(Hotkey hotkey)
    {
        Hotkey previous = _registered;
        Unregister();
        if (hotkey.IsNone)
        {
            return;
        }

        if (RegisterHotKey(Handle, HotkeyId, (uint)hotkey.Modifiers | MOD_NOREPEAT, (uint)hotkey.Key))
        {
            _registered = hotkey;
            return;
        }

        int error = Marshal.GetLastWin32Error();
        TryRegister(previous); // the user is not left without a working shortcut
        throw new HotkeyException(error);
    }

    private void Unregister()
    {
        if (_registered.IsNone)
        {
            return;
        }

        UnregisterHotKey(Handle, HotkeyId);
        _registered = default;
    }

    public void Dispose()
    {
        Unregister();
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            Pressed?.Invoke(this, EventArgs.Empty);
            return;
        }

        base.WndProc(ref m);
    }

    private void TryRegister(Hotkey hotkey)
    {
        if (!hotkey.IsNone && RegisterHotKey(Handle, HotkeyId, (uint)hotkey.Modifiers | MOD_NOREPEAT, (uint)hotkey.Key))
        {
            _registered = hotkey;
        }
    }
}
