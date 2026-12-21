using System.Runtime.InteropServices;
using System.Windows;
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
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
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
