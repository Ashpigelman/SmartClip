using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using SmartClip.Models;
using SmartClip.Native;

namespace SmartClip.Services;

/// <summary>
/// Handles reading/writing Text, Images, and File lists on the Windows clipboard
/// with retry protection, password-manager privacy filtering, source app icon caching,
/// auto-paste (including trimmed plain-text paste), and app shortcut launching.
/// </summary>
internal sealed class ClipboardService : IDisposable
{
    private const int MaxRetries = 5;
    private const int RetryDelayMs = 25;

    private readonly uint _fmtExcludeMonitor;
    private readonly uint _fmtCanIncludeHistory;
    private readonly uint _fmtClipboardViewerIgnore;

    private readonly Dictionary<string, Bitmap> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private bool _suppressSelfCapture;
    private uint _lastWrittenSequence;
    private bool _disposed;

    public ClipboardService()
    {
        _fmtExcludeMonitor = NativeMethods.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        _fmtCanIncludeHistory = NativeMethods.RegisterClipboardFormat("CanIncludeInClipboardHistory");
        _fmtClipboardViewerIgnore = NativeMethods.RegisterClipboardFormat("Clipboard Viewer Ignore");
    }

    public ClipItem? TryCaptureCurrentClip(StorageService storage)
    {
        if (_disposed)
            return null;

        uint seq = NativeMethods.GetClipboardSequenceNumber();
        if (_suppressSelfCapture || (seq != 0 && seq == _lastWrittenSequence))
        {
            _suppressSelfCapture = false;
            return null;
        }

        // Security & Privacy check BEFORE reading clipboard content
        if (IsSensitiveClipboardData())
            return null;

        var (procName, procPath) = GetSourceApplicationInfo();

        // 1. Files copied in Explorer
        List<string>? files = TryReadFileDropList();
        if (files is { Count: > 0 })
        {
            return new ClipItem
            {
                Type = ClipItemType.Files,
                FilePaths = files,
                Preview = ClipItem.BuildFilesPreview(files),
                SourceProcessName = procName,
                SourceProcessPath = procPath,
                CreatedAtUtc = DateTime.UtcNow
            };
        }

        // 2. Images (screenshots / copied images)
        (byte[] PngBytes, int Width, int Height, int Bpp)? imgData = TryReadClipboardImage(storage.Settings.MaxImageSizeBytes);
        if (imgData is not null)
        {
            var item = new ClipItem
            {
                Type = ClipItemType.Image,
                ImageWidth = imgData.Value.Width,
                ImageHeight = imgData.Value.Height,
                ImageBitsPerPixel = imgData.Value.Bpp,
                Preview = $"{imgData.Value.Width} x {imgData.Value.Height} ({imgData.Value.Bpp} bit)",
                SourceProcessName = procName,
                SourceProcessPath = procPath,
                CreatedAtUtc = DateTime.UtcNow
            };

            string? savedFile = storage.SaveImageBytes(item.Id, imgData.Value.PngBytes);
            if (savedFile is null)
                return null;

            item.ImageFileName = savedFile;
            return item;
        }

        // 3. Unicode Text
        string? text = TryReadClipboardText();
        if (string.IsNullOrWhiteSpace(text))
            return null;

        if (Encoding.UTF8.GetByteCount(text) > storage.Settings.MaxItemSizeBytes)
            return null;

        return new ClipItem
        {
            Type = ClipItemType.Text,
            TextContent = text,
            Preview = ClipItem.BuildPreview(text),
            SourceProcessName = procName,
            SourceProcessPath = procPath,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Reads live clipboard text directly for Type Clipboard (Ctrl+Alt+T),
    /// including sensitive password-manager clips, without saving to history.
    /// </summary>
    public bool TryReadLiveTextForTyping(out string text, out bool isSensitive)
    {
        text = string.Empty;
        isSensitive = false;

        if (_disposed)
            return false;

        isSensitive = IsSensitiveClipboardData();
        string? raw = TryReadClipboardText();
        if (string.IsNullOrEmpty(raw))
            return false;

        text = raw;
        return true;
    }

    public void ClearClipboardSafe()
    {
        if (_disposed)
            return;

        _suppressSelfCapture = true;
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            try
            {
                Clipboard.Clear();
                _lastWrittenSequence = NativeMethods.GetClipboardSequenceNumber();
                return;
            }
            catch (ExternalException)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch
            {
                return;
            }
        }
    }

    public async Task RestoreAndPasteAsync(
        ClipItem item,
        StorageService storage,
        IntPtr previousForegroundWindow,
        bool autoPaste,
        bool trimmedPlainText = false)
    {
        if (_disposed)
            return;

        _suppressSelfCapture = true;
        bool written = item.Type switch
        {
            ClipItemType.Text => TryWriteClipboardText(trimmedPlainText ? item.TextContent.Trim() : item.TextContent),
            ClipItemType.Image => TryWriteClipboardImage(storage.GetImagePath(item.ImageFileName)),
            ClipItemType.Files => TryWriteFileDropList(item.FilePaths),
            _ => false
        };

        if (written)
        {
            _lastWrittenSequence = NativeMethods.GetClipboardSequenceNumber();
        }
        else
        {
            _suppressSelfCapture = false;
            return;
        }

        if (autoPaste && previousForegroundWindow != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(previousForegroundWindow);
            await Task.Delay(75).ConfigureAwait(false);
            NativeMethods.SendCtrlV();
        }
    }

    public static void LaunchShortcut(AppShortcut shortcut)
    {
        if (string.IsNullOrWhiteSpace(shortcut.TargetPath))
            return;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = shortcut.TargetPath,
                Arguments = shortcut.Arguments ?? string.Empty,
                UseShellExecute = true
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not launch '{shortcut.Name}':\n{ex.Message}",
                "SmartClip",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    public Bitmap? GetAppIcon(string? filePath)
    {
        if (_disposed || string.IsNullOrWhiteSpace(filePath))
            return null;

        if (_iconCache.TryGetValue(filePath, out Bitmap? cached))
            return cached;

        if (!File.Exists(filePath) && !Directory.Exists(filePath))
            return null;

        try
        {
            IntPtr result = NativeMethods.SHGetFileInfo(
                filePath,
                0,
                out NativeMethods.SHFILEINFO shfi,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(),
                NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_SMALLICON);

            if (result == IntPtr.Zero || shfi.hIcon == IntPtr.Zero)
                return null;

            try
            {
                using Icon icon = Icon.FromHandle(shfi.hIcon);
                Bitmap bmp = new(icon.ToBitmap(), new Size(16, 16));
                _iconCache[filePath] = bmp;
                return bmp;
            }
            finally
            {
                NativeMethods.DestroyIcon(shfi.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private bool IsSensitiveClipboardData()
    {
        if (_fmtExcludeMonitor != 0 && NativeMethods.IsClipboardFormatAvailable(_fmtExcludeMonitor))
            return true;

        if (_fmtClipboardViewerIgnore != 0 && NativeMethods.IsClipboardFormatAvailable(_fmtClipboardViewerIgnore))
            return true;

        if (_fmtCanIncludeHistory != 0 && NativeMethods.IsClipboardFormatAvailable(_fmtCanIncludeHistory))
        {
            for (int attempt = 0; attempt < MaxRetries; attempt++)
            {
                try
                {
                    IDataObject? dataObj = Clipboard.GetDataObject();
                    if (dataObj?.GetData("CanIncludeInClipboardHistory") is MemoryStream ms && ms.Length >= 4)
                    {
                        byte[] bytes = ms.ToArray();
                        int allowed = BitConverter.ToInt32(bytes, 0);
                        if (allowed == 0)
                            return true;
                    }
                    break;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(RetryDelayMs);
                }
                catch
                {
                    break;
                }
            }
        }

        return false;
    }

    private static List<string>? TryReadFileDropList()
    {
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            try
            {
                if (!Clipboard.ContainsFileDropList())
                    return null;

                StringCollection list = Clipboard.GetFileDropList();
                if (list.Count == 0)
                    return null;

                var result = new List<string>(list.Count);
                foreach (string? path in list)
                {
                    if (!string.IsNullOrWhiteSpace(path))
                        result.Add(path);
                }

                return result.Count > 0 ? result : null;
            }
            catch (ExternalException)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static (byte[] PngBytes, int Width, int Height, int Bpp)? TryReadClipboardImage(int maxImageSizeBytes)
    {
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            try
            {
                if (!Clipboard.ContainsImage())
                    return null;

                using Image? img = Clipboard.GetImage();
                if (img is null)
                    return null;

                using var ms = new MemoryStream();
                img.Save(ms, ImageFormat.Png);
                if (ms.Length == 0 || ms.Length > maxImageSizeBytes)
                    return null;

                int bpp = Image.GetPixelFormatSize(img.PixelFormat);
                return (ms.ToArray(), img.Width, img.Height, bpp > 0 ? bpp : 32);
            }
            catch (ExternalException)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static string? TryReadClipboardText()
    {
        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            try
            {
                if (!Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    return null;

                return Clipboard.GetText(TextDataFormat.UnicodeText);
            }
            catch (ExternalException)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static bool TryWriteClipboardText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            try
            {
                Clipboard.SetText(text, TextDataFormat.UnicodeText);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    private static bool TryWriteClipboardImage(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
            return false;

        try
        {
            byte[] bytes = File.ReadAllBytes(imagePath);
            using var ms = new MemoryStream(bytes);
            using Image img = Image.FromStream(ms);

            for (int attempt = 0; attempt < MaxRetries; attempt++)
            {
                try
                {
                    Clipboard.SetImage(img);
                    return true;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(RetryDelayMs);
                }
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static bool TryWriteFileDropList(List<string>? paths)
    {
        if (paths is null || paths.Count == 0)
            return false;

        var collection = new StringCollection();
        foreach (string p in paths)
        {
            if (!string.IsNullOrWhiteSpace(p))
                collection.Add(p);
        }

        if (collection.Count == 0)
            return false;

        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            try
            {
                Clipboard.SetFileDropList(collection);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    private static (string? ProcessName, string? ProcessPath) GetSourceApplicationInfo()
    {
        IntPtr hwnd = NativeMethods.GetClipboardOwner();
        if (hwnd == IntPtr.Zero)
            hwnd = NativeMethods.GetForegroundWindow();

        if (hwnd == IntPtr.Zero)
            return (null, null);

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0)
            return (null, null);

        IntPtr hProcess = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProcess == IntPtr.Zero)
            return (null, null);

        try
        {
            int capacity = 1024;
            var sb = new StringBuilder(capacity);
            if (NativeMethods.QueryFullProcessImageName(hProcess, 0, sb, ref capacity))
            {
                string path = sb.ToString();
                string name = Path.GetFileNameWithoutExtension(path);
                return (name, path);
            }
        }
        catch
        {
            // Elevated processes or exited processes may fail — fallback gracefully
        }
        finally
        {
            NativeMethods.CloseHandle(hProcess);
        }

        return (null, null);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        foreach (Bitmap bmp in _iconCache.Values)
        {
            bmp.Dispose();
        }
        _iconCache.Clear();
    }
}
