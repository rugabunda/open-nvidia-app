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
    /// Ctrl+Alt (no auto-repeat) for the default overlay hotkey. NVIDIA's overlay
    /// owns Alt+F3 (Game filter) and Alt+F1 (Screenshot) globally on this machine
    /// (error 1409 when registering either); Ctrl+Alt+Z is free.
    /// </summary>
    public const uint DefaultModifiers = ModControl | ModAlt | ModNoRepeat;

    /// <summary>Z virtual-key code, paired with Ctrl+Alt for the overlay toggle.</summary>
    public const uint DefaultVirtualKey = 0x5A;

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
