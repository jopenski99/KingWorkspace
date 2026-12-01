using Workspace.Assistant;

namespace Workspace.Tests;

public class AssistantPromptsTests
{
    [Fact]
    public void Briefing_path_is_named_for_yesterday()
    {
        Assert.Equal("Briefings/2026-11-20.md", AssistantPrompts.BriefingPath(new DateTime(2026, 11, 21, 9, 30, 0)));
        Assert.Equal("Briefings/2026-11-30.md", AssistantPrompts.BriefingPath(new DateTime(2026, 12, 1)));
    }

    [Fact]
    public void Missing_briefing_is_written_to_the_briefing_file()
    {
        var prompt = AssistantPrompts.Briefing(new DateTime(2026, 11, 24), exists: false); // Tuesday
        Assert.Contains("Monday 2026-11-23", prompt);
        Assert.Contains("Write the daily briefing", prompt);
        Assert.Contains("`Briefings/2026-11-23.md`", prompt);
        Assert.Contains("Do not edit any other file", prompt);
    }

    [Fact]
    public void Existing_briefing_is_read_back_without_edits()
    {
        var prompt = AssistantPrompts.Briefing(new DateTime(2026, 11, 24), exists: true);
        Assert.Contains("Read `Briefings/2026-11-23.md`", prompt);
        Assert.Contains("Do not edit any file", prompt);
        Assert.DoesNotContain("Write the daily briefing", prompt);
    }

    [Fact]
    public void Default_briefing_days_are_monday_to_saturday()
    {
        var days = AssistantPrompts.DefaultBriefingDays();
        Assert.Equal(6, days.Count);
        Assert.DoesNotContain(DayOfWeek.Sunday, days);
    }

    [Fact]
    public void Note_prompts_use_forward_slash_vault_relative_paths()
    {
        var path = @"Projects\Orion\Sessions\2026-11-19 1408 Orion DSU.md";
        Assert.Contains("`Projects/Orion/Sessions/2026-11-19 1408 Orion DSU.md`", AssistantPrompts.SummarizeNote(path));
        Assert.Contains("`Projects/Orion/Sessions/2026-11-19 1408 Orion DSU.md`", AssistantPrompts.UpdatePriorities(path));
    }

    [Fact]
    public void Priority_tasks_link_back_to_the_note_by_its_file_stem()
    {
        var prompt = AssistantPrompts.UpdatePriorities(@"Projects\Orion\Sessions\2026-11-19 1408 Orion DSU.md");
        Assert.Contains("([[2026-11-19 1408 Orion DSU]])", prompt);
    }

    [Fact]
    public void All_prompts_are_one_line_without_double_quotes()
    {
        var prompts = new[]
        {
            AssistantPrompts.ReadBriefing(DateTime.Today),
            AssistantPrompts.WriteBriefing(DateTime.Today),
            AssistantPrompts.SummarizeNote("Projects/A/Sessions/2026-01-01 0900 Say \"hi\".md"),
            AssistantPrompts.UpdatePriorities("Projects/A/Sessions/2026-01-01 0900 Deepak's call.md"),
        };
        foreach (var p in prompts)
        {
            Assert.DoesNotContain('"', p);
            Assert.DoesNotContain('\n', p);
            Assert.DoesNotContain('\r', p);
        }
    }

    [Fact]
    public void Command_line_quotes_the_first_message_as_one_argument()
    {
        Assert.Equal("claude \"say 'hi' now\"", AssistantPrompts.CommandLine("claude", "say \"hi\"\r\nnow"));
    }

    [Fact]
    public void Command_line_without_a_message_is_just_the_command()
    {
        Assert.Equal("claude --permission-mode acceptEdits", AssistantPrompts.CommandLine(" claude --permission-mode acceptEdits ", null));
        Assert.Equal("claude", AssistantPrompts.CommandLine("", "  "));
    }
}
