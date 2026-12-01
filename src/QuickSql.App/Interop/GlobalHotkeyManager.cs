using System.Runtime.InteropServices;
using QuickSql.Core.Models;

namespace QuickSql.App.Interop;

/// <summary>
/// Manages registration and cleanup of a Win32 global hotkey on a target window handle.
/// </summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private const int HotkeyId = 0x5153; // 'QS'
    private IntPtr _windowHandle;
    private bool _isRegistered;

    public bool IsRegistered => _isRegistered;
    public string? LastError { get; private set; }

    public bool Register(IntPtr windowHandle, HotkeySetting hotkey)
    {
        Unregister();

        if (windowHandle == IntPtr.Zero)
        {
            LastError = "Janela ainda não inicializada.";
            return false;
        }

        _windowHandle = windowHandle;
        bool ok = Win32Native.RegisterHotKey(
            _windowHandle,
            HotkeyId,
            hotkey.Modifiers | Win32Native.MOD_NOREPEAT,
            hotkey.VirtualKey);

        if (!ok)
        {
            int err = Marshal.GetLastWin32Error();
            LastError = err == 1409
                ? $"Atalho '{hotkey.FormatDisplay()}' já está em uso por outro aplicativo ou pelo Windows."
                : $"Falha ao registrar atalho '{hotkey.FormatDisplay()}' (erro Win32 {err}).";
            _isRegistered = false;
            return false;
        }

        LastError = null;
        _isRegistered = true;
        return true;
    }

    public static bool IsHotkeyMessage(ref System.Windows.Forms.Message m)
        => m.Msg == Win32Native.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId;

    public void Unregister()
    {
        if (_isRegistered && _windowHandle != IntPtr.Zero)
        {
            Win32Native.UnregisterHotKey(_windowHandle, HotkeyId);
            _isRegistered = false;
        }
    }

    public void Dispose() => Unregister();
}
