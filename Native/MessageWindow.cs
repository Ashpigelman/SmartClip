namespace SmartClip.Native;

/// <summary>
/// Hidden message-only Win32 window running on the UI thread to receive
/// WM_CLIPBOARDUPDATE and WM_HOTKEY notifications without polling.
/// </summary>
internal sealed class MessageWindow : NativeWindow, IDisposable
{
    private const int HotkeyId = 0x5343; // "SC"
    private bool _isListening;
    private bool _isHotkeyRegistered;
    private bool _disposed;

    public event EventHandler? ClipboardUpdated;
    public event EventHandler? HotkeyPressed;

    public MessageWindow()
    {
        CreateHandle(new CreateParams
        {
            Caption = "SmartClipMessageWindow",
            Parent = NativeMethods.HWND_MESSAGE
        });
    }

    public bool StartClipboardListener()
    {
        if (_disposed || _isListening || Handle == IntPtr.Zero)
            return _isListening;

        _isListening = NativeMethods.AddClipboardFormatListener(Handle);
        return _isListening;
    }

    public void StopClipboardListener()
    {
        if (_isListening && Handle != IntPtr.Zero)
        {
            NativeMethods.RemoveClipboardFormatListener(Handle);
            _isListening = false;
        }
    }

    public bool RegisterGlobalHotkey(uint modifiers, int virtualKey)
    {
        if (_disposed || Handle == IntPtr.Zero)
            return false;

        UnregisterGlobalHotkey();

        // MOD_NOREPEAT prevents repeated WM_HOTKEY firing while held down
        _isHotkeyRegistered = NativeMethods.RegisterHotKey(
            Handle,
            HotkeyId,
            modifiers | NativeMethods.MOD_NOREPEAT,
            (uint)virtualKey);

        return _isHotkeyRegistered;
    }

    public void UnregisterGlobalHotkey()
    {
        if (_isHotkeyRegistered && Handle != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            _isHotkeyRegistered = false;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_CLIPBOARDUPDATE)
        {
            ClipboardUpdated?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopClipboardListener();
        UnregisterGlobalHotkey();

        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }
}
