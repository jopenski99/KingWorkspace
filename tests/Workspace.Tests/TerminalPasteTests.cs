using Workspace.Interop;

namespace Workspace.Tests;

public class TerminalPasteTests
{
    [Fact]
    public void Plain_paste_turns_line_endings_into_enter()
    {
        Assert.Equal("dir\rcd ..\r", TerminalPaste.Payload("dir\r\ncd ..\n", bracketed: false));
    }

    [Fact]
    public void Bracketed_paste_wraps_text_so_multi_line_is_one_paste()
    {
        Assert.Equal("\u001b[200~line one\rline two\u001b[201~", TerminalPaste.Payload("line one\r\nline two", bracketed: true));
    }

    [Fact]
    public void A_pasted_end_marker_cannot_close_the_paste_early()
    {
        var payload = TerminalPaste.Payload("a\u001b[201~rm -rf x", bracketed: true);
        Assert.Equal(1, CountOf(payload, "\u001b[201~"));
        Assert.EndsWith("\u001b[201~", payload);
    }

    [Theory]
    [InlineData("hello", null)]
    [InlineData("\u001b[?2004h", true)]
    [InlineData("x\u001b[?2004lY", false)]
    [InlineData("\u001b[?2004l...\u001b[?2004h", true)]   // last switch wins
    [InlineData("\u001b[?2004h...\u001b[?2004l", false)]
    public void Tracks_bracketed_mode_from_program_output(string output, bool? expected) =>
        Assert.Equal(expected, TerminalPaste.BracketedModeChange(output));

    [Theory]
    [InlineData("\u0016", true)]                           // Ctrl+V as a control character
    [InlineData("\u001b[86;47;22;1;8;1_", true)]           // win32-input-mode: V down, left Ctrl
    [InlineData("\u001b[86;47;22;1;24;1_", true)]          // Ctrl+Shift+V
    [InlineData("\u001b[86;47;22;0;8;1_", false)]          // V key-up
    [InlineData("\u001b[86;47;118;1;0;1_", false)]         // plain v
    [InlineData("\u001b[86;47;0;1;10;1_", false)]          // AltGr (Ctrl+Alt)+V
    [InlineData("\u001b[45;82;0;1;16;1_", true)]           // Shift+Insert
    [InlineData("\u001b[45;82;0;1;0;1_", false)]           // Insert alone
    [InlineData("v", false)]
    public void Recognises_paste_keystrokes(string input, bool expected) =>
        Assert.Equal(expected, TerminalPaste.IsPasteKey(input));

    private static int CountOf(string s, string part)
    {
        var count = 0;
        for (var i = s.IndexOf(part, StringComparison.Ordinal); i >= 0; i = s.IndexOf(part, i + part.Length, StringComparison.Ordinal)) count++;
        return count;
    }
}
