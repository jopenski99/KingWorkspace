using Workspace.Vault;

namespace Workspace.Tests;

public class PriorityMarkdownTests
{
    private const string Sample = """
        ---
        type: priorities
        ---
        # Priorities

        Some intro text.

        ## Active
        - [ ] Review auth PR
        - Ship Orion 3.6
        - [x] Book dentist
        Free text the user typed in Obsidian

        ## Archive
        - [x] Old thing (done 2026-11-01)
        """;

    [Fact]
    public void Parse_reads_kinds_done_state_and_sections()
    {
        var doc = PriorityMarkdown.Parse(Sample);

        Assert.Contains("Some intro text.", doc.Preamble);
        Assert.Equal(
            [
                new PriorityEntry(PriorityKind.Task, "Review auth PR"),
                new PriorityEntry(PriorityKind.Focus, "Ship Orion 3.6"),
                new PriorityEntry(PriorityKind.Task, "Book dentist", true),
                new PriorityEntry(PriorityKind.Raw, "Free text the user typed in Obsidian"),
            ],
            doc.Active);
        Assert.Equal(["- [x] Old thing (done 2026-11-01)"], doc.Archive);
    }

    [Fact]
    public void Serialize_then_parse_round_trips()
    {
        var first = PriorityMarkdown.Parse(Sample);
        var second = PriorityMarkdown.Parse(PriorityMarkdown.Serialize(first));

        Assert.Equal(first.Preamble, second.Preamble);
        Assert.Equal(first.Active, second.Active);
        Assert.Equal(first.Archive, second.Archive);
    }

    [Fact]
    public void Empty_document_gets_default_preamble_and_both_headings()
    {
        var text = PriorityMarkdown.Serialize(new PriorityDocument());

        Assert.StartsWith("---\ntype: priorities", text);
        Assert.Contains("\n## Active\n", text);
        Assert.Contains("\n## Archive\n", text);
    }

    [Fact]
    public void File_without_active_heading_keeps_everything_as_preamble()
    {
        var doc = PriorityMarkdown.Parse("# My list\n- something");

        Assert.Empty(doc.Active);
        Assert.Equal("# My list\n- something", doc.Preamble);
    }

    [Theory]
    [InlineData(PriorityKind.Task, true, "- [x] A (done 2026-11-16)")]
    [InlineData(PriorityKind.Task, false, "- [ ] A (dropped 2026-11-16)")]
    [InlineData(PriorityKind.Focus, false, "- A (archived 2026-11-16)")]
    public void FormatArchived_marks_outcome_and_date(PriorityKind kind, bool done, string expected) =>
        Assert.Equal(expected, PriorityMarkdown.FormatArchived(new PriorityEntry(kind, "A", done), new DateOnly(2026, 11, 16)));
}
