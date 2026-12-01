using System.Windows;
using System.Windows.Input;
using EasyWindowsTerminalControl;
using Workspace.Interop;

namespace Workspace.Views;

/// <summary>
/// Copy/paste for a terminal panel, like Windows Terminal: Ctrl+V / Ctrl+Shift+V / Shift+Insert paste text,
/// Ctrl+C copies when text is selected (otherwise it still interrupts), Ctrl+Shift+C always copies.
/// Two routes, so it works however the keystroke arrives: WPF key events on the control, and, as a fallback, the
/// keystroke the terminal is about to send to the program (swapped for the clipboard text).
/// </summary>
internal sealed class TerminalClipboard
{
    private readonly EasyTerminalControl _control;
    private volatile bool _bracketed; // written from the terminal's output thread
    private bool _hooked;

    private TerminalClipboard(EasyTerminalControl control)
    {
        _control = control;
        control.PreviewKeyDown += OnPreviewKeyDown;
        control.Loaded += (_, _) => StartHooking();
    }

    /// <summary>The control creates its pseudo-console as it starts, so retry briefly until it exists.</summary>
    private void StartHooking()
    {
        var attempts = 0;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            HookPty();
            if (_hooked || ++attempts > 40) timer.Stop();
        };
        timer.Start();
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EasyTerminalControl, TerminalClipboard> Attached = new();

    public static void Attach(EasyTerminalControl control) => Attached.AddOrUpdate(control, new TerminalClipboard(control));

    /// <summary>
    /// Types <paramref name="text"/> into the running program as one paste, then presses Enter a moment later
    /// (sent together, Claude Code would take the Enter as part of the paste). False when nothing is running.
    /// </summary>
    public static bool TrySubmit(EasyTerminalControl control, string text)
    {
        if (!Attached.TryGetValue(control, out var clip)) return false;
        clip.HookPty();
        try
        {
            if (control.ConPTYTerm is not { } term || term.Process is not { HasExited: false }) return false;
            term.WriteToTerm(TerminalPaste.Payload(text, clip._bracketed).AsSpan());
            var enter = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            enter.Tick += (_, _) =>
            {
                enter.Stop();
                try { term.WriteToTerm("\r".AsSpan()); }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or IOException) { }
            };
            enter.Start();
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or ObjectDisposedException or IOException)
        {
            return false; // process ended between the check and the write
        }
    }

    private void HookPty()
    {
        if (_hooked || _control.ConPTYTerm is not { } term) return;
        _hooked = true;
        term.InterceptOutputToUITerminal += (ref Span<char> output) =>
        {
            if (TerminalPaste.BracketedModeChange(output) is { } mode) _bracketed = mode;
        };
        term.InterceptInputToTermApp += (ref Span<char> input) =>
        {
            if (!TerminalPaste.IsPasteKey(input.ToString())) return;
            var payload = ClipboardPayload();
            if (payload is not null) input = payload.ToCharArray();
        };
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        HookPty();
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        var ctrl = mods.HasFlag(ModifierKeys.Control) && !mods.HasFlag(ModifierKeys.Alt);
        var shift = mods.HasFlag(ModifierKeys.Shift);

        if ((ctrl && key == Key.V) || (shift && !ctrl && key == Key.Insert))
        {
            if (Paste()) e.Handled = true; // no text (e.g. an image): let the program handle the key itself
        }
        else if (ctrl && key == Key.C && (shift || HasSelection()))
        {
            Copy();
            e.Handled = true;
        }
    }

    private bool Paste()
    {
        var payload = ClipboardPayload();
        if (payload is null || _control.ConPTYTerm is not { } term) return false;
        term.WriteToTerm(payload.AsSpan());
        return true;
    }

    private string? ClipboardPayload()
    {
        try
        {
            if (!Clipboard.ContainsText()) return null;
            var text = Clipboard.GetText();
            return text.Length == 0 ? null : TerminalPaste.Payload(text, _bracketed);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ThreadStateException)
        {
            return null; // clipboard busy in another app, or called off the UI thread
        }
    }

    private string? SelectedText()
    {
        try { return _control.Terminal?.GetSelectedText(); }
        catch (InvalidOperationException) { return null; }
    }

    private bool HasSelection() => !string.IsNullOrEmpty(SelectedText());

    private void Copy()
    {
        var text = SelectedText();
        if (string.IsNullOrEmpty(text)) return;
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.COMException) { /* clipboard busy */ }
    }
}
