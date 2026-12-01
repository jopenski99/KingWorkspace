using Workspace.Vault;

namespace Workspace.Tests;

public class NoteTextTests
{
    [Theory]
    [InlineData("decided to use WPF", "- decided to use WPF")]
    [InlineData("  [ ] send minutes ", "- [ ] send minutes")]
    [InlineData("[] send minutes", "- [ ] send minutes")]
    [InlineData("- already a bullet", "- already a bullet")]
    [InlineData("## Decisions", "## Decisions")]
    [InlineData("> quote", "> quote")]
    public void FormatCapture_formats_lines(string input, string expected) =>
        Assert.Equal(expected, NoteText.FormatCapture(input));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("[ ]")]
    public void FormatCapture_ignores_empty_input(string input) => Assert.Null(NoteText.FormatCapture(input));

    [Theory]
    [InlineData("- [ ] send minutes", "send minutes")]
    [InlineData("  * [x] done thing", "done thing")]
    [InlineData("## Heading", "Heading")]
    [InlineData("plain", "plain")]
    public void ToTaskText_strips_markers(string line, string expected) =>
        Assert.Equal(expected, NoteText.ToTaskText(line));

    [Theory]
    [InlineData(0, "first")]
    [InlineData(5, "first")]
    [InlineData(6, "second")]
    [InlineData(12, "second")]
    [InlineData(13, "")]
    public void LineAt_returns_logical_line(int caret, string expected) =>
        Assert.Equal(expected, NoteText.LineAt("first\nsecond\n", caret));

    [Fact]
    public void RemoveLinkLines_drops_only_bare_link_bullets()
    {
        const string index = "# Orion\n\n## Sessions\n- [[A]]\n- [[B]]\n* [[A]]\nsee [[A]] here\n- [[A]] extra\n";

        Assert.Equal("# Orion\n\n## Sessions\n- [[B]]\nsee [[A]] here\n- [[A]] extra\n", NoteText.RemoveLinkLines(index, "A"));
        Assert.Equal(index, NoteText.RemoveLinkLines(index, "Missing"));
    }

    [Theory]
    [InlineData(@"C:\v\Workspace\Projects\Orion\Sessions\x.md", true)]
    [InlineData(@"C:\v\Workspace\Projects\Orion\Sessions\x.md.tmp", false)]
    [InlineData(@"C:\v\Workspace\Projects\Deleted Folder", true)]
    public void Watcher_relevance(string path, bool expected) =>
        Assert.Equal(expected, Workspace.Vault.VaultWatcher.IsRelevant(path));

    [Fact]
    public void LineAt_handles_crlf() => Assert.Equal("a", NoteText.LineAt("a\r\nb", 1));

    [Fact]
    public void Wikilinks_display_alias_or_target()
    {
        Assert.Equal("Fix login (Auth review)", NoteText.DisplayLinks("Fix login ([[2026-11-16 1430 Auth review|Auth review]])"));
        Assert.Equal("see Orion", NoteText.DisplayLinks("see [[Orion#Sessions]]"));
        Assert.Equal("2026-11-16 1430 Auth review", NoteText.FirstLinkTarget("x ([[2026-11-16 1430 Auth review]])"));
        Assert.Null(NoteText.FirstLinkTarget("no link"));
    }
}
