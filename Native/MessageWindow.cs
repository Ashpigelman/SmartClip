namespace SmartClip.Native;

/// <summary>
/// Hidden message-only Win32 window running on the UI thread to receive
/// WM_CLIPBOARDUPDATE and WM_HOTKEY notifications without polling.
/// </summary>
internal sealed class MessageWindow : NativeWindow, IDisposable
{
    private const int PopupHotkeyId = 0x5343; // "SC"
    private const int TypeHotkeyId = 0x5344;  // "SD"

    private bool _isListening;
    private bool _isPopupHotkeyRegistered;
    private bool _isTypeHotkeyRegistered;
    private bool _disposed;

    public event EventHandler? ClipboardUpdated;
    public event EventHandler? HotkeyPressed;
    public event EventHandler? TypeHotkeyPressed;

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

        UnregisterPopupHotkey();

        _isPopupHotkeyRegistered = NativeMethods.RegisterHotKey(
            Handle,
            PopupHotkeyId,
            modifiers | NativeMethods.MOD_NOREPEAT,
            (uint)virtualKey);

        return _isPopupHotkeyRegistered;
    }

    public bool RegisterTypeHotkey(uint modifiers, int virtualKey)
    {
        if (_disposed || Handle == IntPtr.Zero)
            return false;

        UnregisterTypeHotkey();

        _isTypeHotkeyRegistered = NativeMethods.RegisterHotKey(
            Handle,
            TypeHotkeyId,
            modifiers | NativeMethods.MOD_NOREPEAT,
            (uint)virtualKey);

        return _isTypeHotkeyRegistered;
    }

    public void UnregisterPopupHotkey()
    {
        if (_isPopupHotkeyRegistered && Handle != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(Handle, PopupHotkeyId);
            _isPopupHotkeyRegistered = false;
        }
    }

    public void UnregisterTypeHotkey()
    {
        if (_isTypeHotkeyRegistered && Handle != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(Handle, TypeHotkeyId);
            _isTypeHotkeyRegistered = false;
        }
    }

    public void UnregisterAllHotkeys()
    {
        UnregisterPopupHotkey();
        UnregisterTypeHotkey();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_CLIPBOARDUPDATE)
        {
            ClipboardUpdated?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (m.Msg == NativeMethods.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == PopupHotkeyId)
            {
                HotkeyPressed?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (id == TypeHotkeyId)
            {
                TypeHotkeyPressed?.Invoke(this, EventArgs.Empty);
                return;
            }
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopClipboardListener();
        UnregisterAllHotkeys();

        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }
}
