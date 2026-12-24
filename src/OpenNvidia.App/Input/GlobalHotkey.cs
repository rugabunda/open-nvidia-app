using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace OpenNvidia.App.Input;

/// <summary>
/// Process-wide hotkey registered with the Win32 <c>RegisterHotKey</c> API and
/// delivered through the owning window's <c>WM_HOTKEY</c> message. No keyboard
/// hook or injection is involved; the hotkey works while any application (for
/// example a borderless game) has focus.
/// </summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int WmHotkey = 0x0312;
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;
    private const int HotkeyId = 0x4E56; // 'NV'

    /// <summary>Win32 error returned when another window already owns the hotkey.</summary>
    public const int AlreadyRegisteredError = 1409;

    /// <summary>
    /// Preferred overlay-toggle combinations, tried in order at startup.
    /// NVIDIA's overlay owns Alt+F3 (Game filter) and Alt+F1 (Screenshot)
    /// globally on this machine, and something else currently owns
    /// Ctrl+Alt+Z (both fail with error 1409), so the first candidate that
    /// registers wins and its label is shown in the UI.
    /// </summary>
    public static readonly IReadOnlyList<(uint Modifiers, uint VirtualKey, string Label)> DefaultCandidates = new[]
    {
        (ModControl | ModAlt | ModNoRepeat, 0x5Au, "Ctrl+Alt+Z"),
        (ModAlt | ModNoRepeat, 0x4Fu, "Alt+O"),
        (ModNoRepeat, 0x2Du, "Insert"),
        (ModControl | ModAlt | ModNoRepeat, 0x72u, "Ctrl+Alt+F3"),
    };

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _source;
    private readonly IntPtr _hwnd;
    private readonly Action _pressed;
    private bool _disposed;

    private GlobalHotkey(HwndSource source, Action pressed)
    {
        _source = source;
        _hwnd = source.Handle;
        _pressed = pressed;
        _source.AddHook(WndProc);
    }

    /// <summary>Formats a captured WPF key + modifiers as e.g. Ctrl+Alt+Z and Win32 values.</summary>
    public static bool TryFormat(ModifierKeys modifiers, Key key, out string label, out uint winModifiers, out uint virtualKey)
    {
        label = string.Empty;
        winModifiers = 0;
        virtualKey = 0;
        if ((modifiers & ModifierKeys.Control) != 0)
            winModifiers |= ModControl;
        if ((modifiers & ModifierKeys.Alt) != 0)
            winModifiers |= ModAlt;
        if ((modifiers & ModifierKeys.Shift) != 0)
            winModifiers |= ModShift;
        if ((modifiers & ModifierKeys.Windows) != 0)
            winModifiers |= ModWin;
        if (winModifiers == 0)
            return false;

        string? keyLabel = KeyLabel(key);
        if (keyLabel is null)
            return false;
        virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey == 0)
            return false;
        label = $"{FormatModifiers(winModifiers)}+{keyLabel}";
        return true;
    }

    /// <summary>Parses a stored/display hotkey label such as Ctrl+Alt+Z or Alt+Shift+F9.</summary>
    public static bool TryParseLabel(string? text, out uint modifiers, out string normalizedLabel, out uint virtualKey)
    {
        modifiers = 0;
        normalizedLabel = string.Empty;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string[] tokens = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length < 2)
            return false;
        for (int i = 0; i < tokens.Length - 1; i++)
        {
            switch (tokens[i].ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifiers |= ModControl;
                    break;
                case "alt":
                    modifiers |= ModAlt;
                    break;
                case "shift":
                    modifiers |= ModShift;
                    break;
                case "win":
                case "windows":
                    modifiers |= ModWin;
                    break;
                default:
                    return false;
            }
        }

        if (!TryParseKeyToken(tokens[^1], out virtualKey))
            return false;
        normalizedLabel = $"{FormatModifiers(modifiers)}+{KeyLabelForVirtualKey(tokens[^1])}";
        return true;
    }

    /// <summary>Registers a parsed label directly (e.g. the persisted custom overlay hotkey).</summary>
    public static GlobalHotkey? TryRegisterLabel(
        Window window,
        string? label,
        Action pressed,
        out string normalizedLabel,
        out int errorCode)
    {
        normalizedLabel = label?.Trim() ?? string.Empty;
        errorCode = 0;
        if (!TryParseLabel(label, out uint modifiers, out normalizedLabel, out uint virtualKey))
            return null;
        return TryRegister(window, modifiers | ModNoRepeat, virtualKey, pressed, out errorCode);
    }

    private static string FormatModifiers(uint modifiers)
    {
        var parts = new List<string>(4);
        if ((modifiers & ModControl) != 0)
            parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0)
            parts.Add("Alt");
        if ((modifiers & ModShift) != 0)
            parts.Add("Shift");
        if ((modifiers & ModWin) != 0)
            parts.Add("Win");
        return string.Join("+", parts);
    }

    private static string? KeyLabel(Key key)
    {
        if (key is >= Key.A and <= Key.Z)
            return key.ToString();
        if (key is >= Key.D0 and <= Key.D9)
            return key.ToString()[1..];
        if (key is >= Key.F1 and <= Key.F24)
            return key.ToString();
        return key switch
        {
            Key.Insert => "Insert",
            Key.Delete => "Delete",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Pause => "Pause",
            Key.PrintScreen => "PrintScreen",
            Key.Space => "Space",
            Key.Tab => "Tab",
            Key.Return => "Enter",
            Key.Back => "Backspace",
            _ => null,
        };
    }

    private static bool TryParseKeyToken(string token, out uint virtualKey)
    {
        virtualKey = 0;
        if (token.Length == 1)
        {
            char c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z')
            {
                virtualKey = c;
                return true;
            }
            if (c is >= '0' and <= '9')
            {
                virtualKey = c;
                return true;
            }
        }

        if (token.Length is 2 or 3 && (token[0] == 'F' || token[0] == 'f')
            && int.TryParse(token[1..], NumberStyles.None, CultureInfo.InvariantCulture, out int fn)
            && fn is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + fn - 1);
            return true;
        }

        switch (token.ToLowerInvariant())
        {
            case "insert":
                virtualKey = 0x2D;
                return true;
            case "delete":
                virtualKey = 0x2E;
                return true;
            case "home":
                virtualKey = 0x24;
                return true;
            case "end":
                virtualKey = 0x23;
                return true;
            case "pageup":
            case "pgup":
                virtualKey = 0x21;
                return true;
            case "pagedown":
            case "pgdn":
                virtualKey = 0x22;
                return true;
            case "pause":
                virtualKey = 0x13;
                return true;
            case "printscreen":
            case "prtsc":
                virtualKey = 0x2C;
                return true;
            case "space":
                virtualKey = 0x20;
                return true;
            case "tab":
                virtualKey = 0x09;
                return true;
            case "enter":
            case "return":
                virtualKey = 0x0D;
                return true;
            case "backspace":
            case "back":
                virtualKey = 0x08;
                return true;
            default:
                return false;
        }
    }

    private static string KeyLabelForVirtualKey(string token)
    {
        if (token.Length == 1)
            return char.ToUpperInvariant(token[0]).ToString();
        return token switch
        {
            _ when token.Equals("pgup", StringComparison.OrdinalIgnoreCase) => "PageUp",
            _ when token.Equals("pgdn", StringComparison.OrdinalIgnoreCase) => "PageDown",
            _ when token.Equals("prtsc", StringComparison.OrdinalIgnoreCase) => "PrintScreen",
            _ => char.ToUpperInvariant(token[0]) + token[1..].ToLowerInvariant(),
        };
    }


    /// <summary>
    /// Registers <paramref name="modifiers"/> + <paramref name="virtualKey"/> on
    /// <paramref name="window"/>'s handle. Returns null when the window has no
    /// source yet or Windows refused registration; <paramref name="errorCode"/>
    /// then carries the Win32 error (see <see cref="AlreadyRegisteredError"/>).
    /// </summary>
    public static GlobalHotkey? TryRegister(
        Window window,
        uint modifiers,
        uint virtualKey,
        Action pressed,
        out int errorCode)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        HwndSource? source = hwnd != IntPtr.Zero ? HwndSource.FromHwnd(hwnd) : null;
        if (source is null)
        {
            errorCode = 0;
            return null;
        }

        if (!RegisterHotKey(hwnd, HotkeyId, modifiers, virtualKey))
        {
            errorCode = Marshal.GetLastWin32Error();
            return null;
        }

        errorCode = 0;
        return new GlobalHotkey(source, pressed);
    }

    /// <summary>
    /// Tries each candidate in order and returns the first that registers.
    /// <paramref name="label"/> receives the winning candidate's display label
    /// (or the first candidate's label when every registration failed).
    /// </summary>
    public static GlobalHotkey? TryRegisterFirst(
        Window window,
        Action pressed,
        out string label,
        out int errorCode)
    {
        label = DefaultCandidates[0].Label;
        errorCode = 0;
        foreach ((uint modifiers, uint virtualKey, string candidateLabel) in DefaultCandidates)
        {
            GlobalHotkey? hotkey = TryRegister(window, modifiers, virtualKey, pressed, out errorCode);
            if (hotkey is not null)
            {
                label = candidateLabel;
                return hotkey;
            }
        }

        return null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            _pressed();
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _source.RemoveHook(WndProc);
        UnregisterHotKey(_hwnd, HotkeyId);
    }
}
