using Workspace.Vault;

namespace Workspace.Tests;

public class CaptureModesTests
{
    private const string Session = "---\ntype: session\n---\n# Auth review\n\n- first point\n";

    [Fact]
    public void Multi_line_notes_format_each_line_and_skip_blanks()
    {
        var lines = NoteText.FormatCaptureLines("decided WPF\r\n\r\n[ ] send minutes\n## Risks");

        Assert.Equal(["- decided WPF", "- [ ] send minutes", "## Risks"], lines);
        Assert.Equal(Session + "- decided WPF\n- [ ] send minutes\n## Risks\n", NoteText.AppendLines(Session, lines));
    }

    [Fact]
    public void Summary_on_older_note_gets_notes_heading_before_existing_bullets()
    {
        var result = NoteText.InsertIntoSection(Session, "## Summary", "We agreed to ship Friday.\nRisks are low.", "## Notes");

        Assert.Equal(
            "---\ntype: session\n---\n# Auth review\n\n## Summary\nWe agreed to ship Friday.\nRisks are low.\n\n## Notes\n- first point\n",
            result);
    }

    [Fact]
    public void Second_summary_becomes_new_paragraph_and_notes_stay_separate()
    {
        var once = NoteText.InsertIntoSection(Session, "## Summary", "Para one.", "## Notes");
        var twice = NoteText.InsertIntoSection(once, "## Summary", "Para two.", "## Notes");
        var withNote = NoteText.AppendLines(twice, ["- later point"]);

        Assert.Equal(
            "---\ntype: session\n---\n# Auth review\n\n## Summary\nPara one.\n\nPara two.\n\n## Notes\n- first point\n- later point\n",
            withNote);
    }

    [Fact]
    public void Summary_on_new_session_template_sits_above_notes_heading()
    {
        var fresh = SessionNaming.SessionTemplate("Orion", new DateTime(2026, 11, 16, 14, 30, 0), "Auth review");
        var withNotes = NoteText.AppendLines(fresh, ["- point"]);

        var result = NoteText.InsertIntoSection(withNotes, "## Summary", "Short summary.", "## Notes");

        Assert.EndsWith("# Auth review\n\n## Summary\nShort summary.\n\n## Notes\n- point\n", result);
    }

    [Fact]
    public void Summary_section_ends_at_next_h2_not_h3()
    {
        const string doc = "# T\n\n## Summary\nA\n### detail\nB\n\n## Notes\n- x\n";

        var result = NoteText.InsertIntoSection(doc, "## Summary", "C");

        Assert.Equal("# T\n\n## Summary\nA\n### detail\nB\n\nC\n\n## Notes\n- x\n", result);
    }

    [Fact]
    public void Summary_on_note_without_title_goes_after_frontmatter()
    {
        var result = NoteText.InsertIntoSection("---\na: 1\n---\n- x", "## Summary", "S");

        Assert.Equal("---\na: 1\n---\n\n## Summary\nS\n\n- x\n", result);
    }

    [Fact]
    public void Summary_on_empty_note()
    {
        Assert.Equal("## Summary\nS\n", NoteText.InsertIntoSection("", "## Summary", "S"));
    }

    [Theory]
    [InlineData("  \n line one  \r\n\r\nline two \n\n", " line one\n\nline two")]
    [InlineData("    pasted\n      indented\n    text", "pasted\n  indented\ntext")]
    [InlineData("   ", null)]
    public void NormalizeBlock_trims_edges_and_line_ends(string input, string? expected) =>
        Assert.Equal(expected, NoteText.NormalizeBlock(input));
}
