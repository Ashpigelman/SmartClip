using System.Diagnostics;
using SmartClip.Models;
using SmartClip.Native;

namespace SmartClip.Features.TypeClipboard;

internal enum TypeStopReason
{
    Completed,
    Cancelled,
    FocusLost,
    EscapePressed,
    TargetNotFocused,
    ElevatedTargetBlocked,
    AlreadyTyping,
    EmptyText
}

internal sealed record TypeResult(TypeStopReason Reason, int TypedChars, int TotalChars, string? Message = null);

/// <summary>
/// Simulates keyboard typing (character-by-character via SendInput KEYEVENTF_UNICODE)
/// with 300ms focus-return delay, Esc & focus-loss emergency stop, >500-char confirmation,
/// Hebrew/English layout-fix confirmation, UIPI elevation check, and optional post-type
/// clipboard clearing for sensitive items. Never logs typed content.
/// </summary>
internal sealed class TypeClipboardService
{
    private const int StartDelayMs = 300;
    private const int ModifierReleaseTimeoutMs = 600;
    private const int LongTextThreshold = 500;

    private int _isTyping;

    public async Task<TypeResult> TypeTextAsync(
        string text,
        IntPtr targetHwnd,
        AppSettings settings,
        bool isSensitive,
        Action<string, ToolTipIcon>? notifyBalloon,
        Action? clearClipboardOnUiThread)
    {
        if (string.IsNullOrEmpty(text))
            return new TypeResult(TypeStopReason.EmptyText, 0, 0, "Nothing to type (clipboard has no text).");

        if (Interlocked.CompareExchange(ref _isTyping, 1, 0) != 0)
            return new TypeResult(TypeStopReason.AlreadyTyping, 0, text.Length);

        try
        {
            string textToType = text;
            bool showedDialog = false;

            // 1. Optional Hebrew/English wrong-layout suggestion (skip for sensitive passwords)
            if (!isSensitive && KeyboardLayoutHelper.TrySuggestLayoutFix(textToType, out string suggested))
            {
                showedDialog = true;
                DialogResult choice = MessageBox.Show(
                    $"The text looks like it was typed in the wrong keyboard layout:\n\n" +
                    $"Original:   {TruncateForDialog(textToType)}\n" +
                    $"Suggested:  {TruncateForDialog(suggested)}\n\n" +
                    $"Yes = Type suggested text\n" +
                    $"No = Type original text\n" +
                    $"Cancel = Abort",
                    "SmartClip — Layout Check",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);

                if (choice == DialogResult.Cancel)
                    return new TypeResult(TypeStopReason.Cancelled, 0, textToType.Length);

                if (choice == DialogResult.Yes)
                    textToType = suggested;
            }

            // 2. Normalize CRLF (\r\n) and CR (\r) to a single LF (\n) so newlines never double-fire
            textToType = textToType.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

            TypingNewlineMode effectiveNewlineMode = settings.TypingNewlineMode;
            int lineCount = CountLines(textToType);
            bool isMultiLine = lineCount > 1;
            bool isLongText = textToType.Length > LongTextThreshold;

            // 3. Explicit confirmation for multi-line text (when enabled, default ON) OR long text (> 500 chars)
            bool requireMultiLineConfirm = isMultiLine && settings.ConfirmMultiLineTyping;
            if (requireMultiLineConfirm || isLongText)
            {
                showedDialog = true;
                string targetTitle = NativeMethods.GetWindowTitle(targetHwnd);
                TypingNewlineMode? chosenMode = ShowTypingConfirmDialog(
                    targetTitle,
                    lineCount,
                    textToType.Length,
                    requireMultiLineConfirm,
                    settings.TypingNewlineMode);

                if (chosenMode is null)
                    return new TypeResult(TypeStopReason.Cancelled, 0, textToType.Length);

                effectiveNewlineMode = chosenMode.Value;
            }

            // 3. Restore focus to target window if a dialog/popup was just closed
            if (targetHwnd != IntPtr.Zero && (showedDialog || NativeMethods.GetForegroundWindow() != targetHwnd))
            {
                NativeMethods.SetForegroundWindow(targetHwnd);
            }

            // 4. Mandatory 300ms start delay + wait for trigger modifier keys (Ctrl/Alt/Shift) to be released
            bool abortedDuringWait = await WaitForStartAndModifierReleaseAsync().ConfigureAwait(false);
            if (abortedDuringWait)
            {
                notifyBalloon?.Invoke("Typing cancelled (Esc pressed).", ToolTipIcon.Info);
                return new TypeResult(TypeStopReason.EscapePressed, 0, textToType.Length);
            }

            // 5. Verify focus returned to the exact intended target window
            IntPtr currentForeground = NativeMethods.GetForegroundWindow();
            if (targetHwnd == IntPtr.Zero || currentForeground != targetHwnd)
            {
                const string msg = "Typing aborted: focus did not return to the target window.";
                notifyBalloon?.Invoke(msg, ToolTipIcon.Warning);
                return new TypeResult(TypeStopReason.TargetNotFocused, 0, textToType.Length, msg);
            }

            // 6. UIPI check: cannot type into an elevated (Administrator) window from a standard process
            if (NativeMethods.IsWindowProcessElevated(targetHwnd))
            {
                const string msg = "Cannot type into an elevated (Administrator) window due to Windows UIPI security.";
                notifyBalloon?.Invoke(msg, ToolTipIcon.Warning);
                return new TypeResult(TypeStopReason.ElevatedTargetBlocked, 0, textToType.Length, msg);
            }

            // 7. Type character-by-character with emergency stop checks before every character
            int delayMs = Math.Clamp(settings.TypingDelayMs, 0, 100);
            int typedCount = 0;

            for (int i = 0; i < textToType.Length; i++)
            {
                if (NativeMethods.IsKeyPressed(NativeMethods.VK_ESCAPE))
                {
                    notifyBalloon?.Invoke($"Typing stopped by Esc ({typedCount}/{textToType.Length}).", ToolTipIcon.Info);
                    return new TypeResult(TypeStopReason.EscapePressed, typedCount, textToType.Length);
                }

                if (NativeMethods.GetForegroundWindow() != targetHwnd)
                {
                    notifyBalloon?.Invoke($"Typing stopped: target window lost focus ({typedCount}/{textToType.Length}).", ToolTipIcon.Warning);
                    return new TypeResult(TypeStopReason.FocusLost, typedCount, textToType.Length);
                }

                char ch = textToType[i];
                bool sent;

                if (ch == '\n')
                {
                    sent = HandleNewline(effectiveNewlineMode);
                }
                else if (char.IsHighSurrogate(ch) && i + 1 < textToType.Length && char.IsLowSurrogate(textToType[i + 1]))
                {
                    sent = NativeMethods.SendUnicodeSurrogatePair(ch, textToType[i + 1]);
                    i++;
                }
                else
                {
                    sent = NativeMethods.SendUnicodeChar(ch);
                }

                if (!sent)
                {
                    const string msg = "Typing was blocked by Windows (UIPI / elevated target window).";
                    notifyBalloon?.Invoke(msg, ToolTipIcon.Warning);
                    return new TypeResult(TypeStopReason.ElevatedTargetBlocked, typedCount, textToType.Length, msg);
                }

                typedCount++;

                if (delayMs > 0 && i + 1 < textToType.Length)
                {
                    TypeStopReason? stop = await DelayWithEmergencyChecksAsync(delayMs, targetHwnd).ConfigureAwait(false);
                    if (stop is not null)
                    {
                        string reasonMsg = stop == TypeStopReason.EscapePressed
                            ? $"Typing stopped by Esc ({typedCount}/{textToType.Length})."
                            : $"Typing stopped: target window lost focus ({typedCount}/{textToType.Length}).";
                        notifyBalloon?.Invoke(reasonMsg, ToolTipIcon.Info);
                        return new TypeResult(stop.Value, typedCount, textToType.Length);
                    }
                }
            }

            // 8. Clear clipboard after typing if item was marked sensitive and setting is enabled
            if (isSensitive && settings.ClearSensitiveAfterTyping)
            {
                clearClipboardOnUiThread?.Invoke();
                notifyBalloon?.Invoke("Sensitive item typed and cleared from clipboard.", ToolTipIcon.Info);
            }

            return new TypeResult(TypeStopReason.Completed, typedCount, textToType.Length);
        }
        finally
        {
            Interlocked.Exchange(ref _isTyping, 0);
        }
    }

    private static bool HandleNewline(TypingNewlineMode mode) => mode switch
    {
        TypingNewlineMode.Enter => NativeMethods.SendEnter(withShift: false),
        TypingNewlineMode.ShiftEnter => NativeMethods.SendEnter(withShift: true),
        TypingNewlineMode.Ignore => true,
        _ => true
    };

    private static async Task<bool> WaitForStartAndModifierReleaseAsync()
    {
        var sw = Stopwatch.StartNew();

        // Always wait at least 300ms so popup closes and focus settles
        while (sw.ElapsedMilliseconds < StartDelayMs)
        {
            if (NativeMethods.IsKeyPressed(NativeMethods.VK_ESCAPE))
                return true;
            await Task.Delay(15).ConfigureAwait(false);
        }

        // Wait briefly for user to lift Ctrl/Alt/Shift from the global trigger hotkey
        while (NativeMethods.AreAnyModifierKeysPressed() &&
               sw.ElapsedMilliseconds < StartDelayMs + ModifierReleaseTimeoutMs)
        {
            if (NativeMethods.IsKeyPressed(NativeMethods.VK_ESCAPE))
                return true;
            await Task.Delay(15).ConfigureAwait(false);
        }

        return false;
    }

    private static async Task<TypeStopReason?> DelayWithEmergencyChecksAsync(int delayMs, IntPtr targetHwnd)
    {
        int remaining = delayMs;
        while (remaining > 0)
        {
            int slice = Math.Min(remaining, 10);
            await Task.Delay(slice).ConfigureAwait(false);
            remaining -= slice;

            if (NativeMethods.IsKeyPressed(NativeMethods.VK_ESCAPE))
                return TypeStopReason.EscapePressed;

            if (NativeMethods.GetForegroundWindow() != targetHwnd)
                return TypeStopReason.FocusLost;
        }

        return null;
    }

    private static int CountLines(string normalizedText)
    {
        int lines = 1;
        foreach (char c in normalizedText)
        {
            if (c == '\n')
                lines++;
        }
        return lines;
    }

    private static TypingNewlineMode? ShowTypingConfirmDialog(
        string targetTitle,
        int lineCount,
        int charCount,
        bool isMultiLine,
        TypingNewlineMode defaultMode)
    {
        TypingNewlineMode? selected = null;

        using var form = new Form
        {
            Text = isMultiLine ? "SmartClip — Confirm Multi-Line Typing" : "SmartClip — Confirm Long Typing",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen,
            TopMost = true,
            Font = new Font("Segoe UI", 9.5f),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };

        var root = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(18, 16, 18, 16),
            MinimumSize = new Size(460, 0)
        };

        string headerText = isMultiLine
            ? $"You are about to type {lineCount:N0} lines ({charCount:N0} characters) into:"
            : $"You are about to type {charCount:N0} characters into:";

        root.Controls.Add(new Label
        {
            Text = headerText,
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 6)
        });

        root.Controls.Add(new Label
        {
            Text = $"\"{targetTitle}\"",
            AutoSize = true,
            MaximumSize = new Size(430, 0),
            ForeColor = Color.FromArgb(0, 103, 192),
            Margin = new Padding(0, 0, 0, 10)
        });

        if (isMultiLine)
        {
            root.Controls.Add(new Label
            {
                Text = "Warning: In terminals, RDP, or command prompts, Enter executes each line as a command.\nChoose how to handle newlines (press Esc or switch windows anytime to stop):",
                AutoSize = true,
                MaximumSize = new Size(430, 0),
                ForeColor = Color.FromArgb(140, 60, 0),
                Margin = new Padding(0, 0, 0, 14)
            });
        }
        else
        {
            root.Controls.Add(new Label
            {
                Text = "Press Esc or switch windows anytime to stop immediately.",
                AutoSize = true,
                MaximumSize = new Size(430, 0),
                ForeColor = Color.FromArgb(90, 90, 90),
                Margin = new Padding(0, 0, 0, 14)
            });
        }

        var btnPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0)
        };

        Button MakeBtn(string text, TypingNewlineMode? mode)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(88, 32),
                Padding = new Padding(8, 2, 8, 2),
                Margin = new Padding(0, 0, 8, 6)
            };
            b.Click += (_, _) =>
            {
                selected = mode;
                form.DialogResult = mode is not null ? DialogResult.OK : DialogResult.Cancel;
                form.Close();
            };
            return b;
        }

        if (isMultiLine)
        {
            var btnEnter = MakeBtn("Enter", TypingNewlineMode.Enter);
            var btnShiftEnter = MakeBtn("Shift + Enter", TypingNewlineMode.ShiftEnter);
            var btnNoNewlines = MakeBtn("No Newlines", TypingNewlineMode.Ignore);
            var btnCancel = MakeBtn("Cancel", null);

            btnPanel.Controls.AddRange([btnEnter, btnShiftEnter, btnNoNewlines, btnCancel]);
            form.CancelButton = btnCancel;
            form.Shown += (_, _) => btnCancel.Focus();
        }
        else
        {
            var btnContinue = MakeBtn("Type Text", defaultMode);
            var btnCancel = MakeBtn("Cancel", null);
            btnPanel.Controls.AddRange([btnContinue, btnCancel]);
            form.CancelButton = btnCancel;
            form.Shown += (_, _) => btnCancel.Focus();
        }

        root.Controls.Add(btnPanel);
        form.Controls.Add(root);

        return form.ShowDialog() == DialogResult.OK ? selected : null;
    }

    private static string TruncateForDialog(string value) =>
        value.Length <= 120 ? value : value[..120] + "…";
}
