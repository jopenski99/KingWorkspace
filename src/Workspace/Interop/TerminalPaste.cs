using System.Text.RegularExpressions;

namespace Workspace.Interop;

/// <summary>
/// Pure helpers for terminal clipboard handling. The Windows Terminal control leaves copy/paste to its host app
/// (in Windows Terminal it's the app's keybinding), so without this Ctrl+V reaches cmd / Claude Code as a raw key.
/// </summary>
public static partial class TerminalPaste
{
    public const string BracketedOn = "\u001b[?2004h";
    public const string BracketedOff = "\u001b[?2004l";
    private const string PasteStart = "\u001b[200~";
    private const string PasteEnd = "\u001b[201~";

    // win32-input-mode key record: ESC [ Vk ; Sc ; Uc ; Kd ; Cs ; Rc _   (Kd = 1 for key down)
    [GeneratedRegex(@"^\u001b\[(?<vk>\d+);\d+;\d+;1;(?<cs>\d+);\d+_$")]
    private static partial Regex Win32KeyDown();

    private const int VkV = 0x56;
    private const int VkInsert = 0x2D;
    private const int AltMask = 0x0003;   // RIGHT_ALT | LEFT_ALT
    private const int CtrlMask = 0x000C;  // RIGHT_CTRL | LEFT_CTRL
    private const int ShiftMask = 0x0010;

    /// <summary>
    /// What to send to the program for a paste: line endings become CR (what Enter sends, as Windows Terminal does),
    /// wrapped in bracketed-paste markers when the program asked for them so multi-line text isn't run line by line.
    /// </summary>
    public static string Payload(string clipboardText, bool bracketed)
    {
        var text = clipboardText.Replace("\r\n", "\r").Replace('\n', '\r');
        if (!bracketed) return text;
        text = text.Replace(PasteEnd, ""); // a pasted end marker must not end the paste early
        return PasteStart + text + PasteEnd;
    }

    /// <summary>
    /// Watches program output for bracketed-paste mode switches. Returns the new state, or null when the chunk
    /// doesn't change it. The last switch in the chunk wins.
    /// </summary>
    public static bool? BracketedModeChange(ReadOnlySpan<char> output)
    {
        var on = output.LastIndexOf(BracketedOn.AsSpan());
        var off = output.LastIndexOf(BracketedOff.AsSpan());
        if (on < 0 && off < 0) return null;
        return on > off;
    }

    /// <summary>
    /// True when the input the terminal is about to send is a paste keystroke: Ctrl+V (also Ctrl+Shift+V) or
    /// Shift+Insert, either as a plain control character or as a win32-input-mode key-down record.
    /// </summary>
    public static bool IsPasteKey(string input)
    {
        if (input == "\u0016") return true; // Ctrl+V as a control character
        var m = Win32KeyDown().Match(input);
        if (!m.Success) return false;
        var vk = int.Parse(m.Groups["vk"].Value);
        var state = int.Parse(m.Groups["cs"].Value);
        var ctrl = (state & CtrlMask) != 0;
        var alt = (state & AltMask) != 0;
        var shift = (state & ShiftMask) != 0;
        return (vk == VkV && ctrl && !alt) || (vk == VkInsert && shift && !ctrl && !alt);
    }
}
