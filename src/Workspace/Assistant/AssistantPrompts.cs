namespace Workspace.Assistant;

/// <summary>
/// assistant.prompt: the requests sent to the assistant Claude Code tab (started in the vault's Workspace folder,
/// so paths here are relative to it). Each prompt is one line with no double quotes, so it can be passed as the
/// first message on claude's command line or typed into the running session.
/// </summary>
public static class AssistantPrompts
{
    public const string Role = "assistant";
    public const string DefaultName = "Assistant";

    public const string BriefingsFolder = "Briefings";

    /// <summary>The days the briefing runs on by default (Monday to Saturday).</summary>
    public static List<DayOfWeek> DefaultBriefingDays() =>
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday];

    /// <summary>Workspace-relative path of yesterday's briefing: Briefings/yyyy-MM-dd.md, named for the day it covers.</summary>
    public static string BriefingPath(DateTime today) => $"{BriefingsFolder}/{today.Date.AddDays(-1):yyyy-MM-dd}.md";

    /// <summary>
    /// The daily brief on yesterday's discussions: reads the saved briefing when it exists, otherwise writes it.
    /// </summary>
    public static string Briefing(DateTime today, bool exists) => exists ? ReadBriefing(today) : WriteBriefing(today);

    /// <summary>Yesterday's briefing was already written: show it, edit nothing.</summary>
    public static string ReadBriefing(DateTime today)
    {
        var day = today.Date.AddDays(-1);
        return Clean(
            $"Yesterday's briefing for {day:dddd yyyy-MM-dd} already exists. Read {Quote(BriefingPath(today))} and show it " +
            "to me here: the key decisions, blockers and my action items, grouped by project. Do not edit any file.");
    }

    /// <summary>Summarizes yesterday's sessions (or the last day that has sessions) into Briefings/yyyy-MM-dd.md.</summary>
    public static string WriteBriefing(DateTime today)
    {
        var day = today.Date.AddDays(-1);
        return Clean(
            $"Write the daily briefing for yesterday, {day:dddd yyyy-MM-dd}, to {Quote(BriefingPath(today))} using the " +
            "briefing format in CLAUDE.md. Session notes are in Projects/*/Sessions/ and the file names start with the " +
            $"date ({day:yyyy-MM-dd} HHmm Title.md). If no session has that date, use the most recent earlier date that has " +
            "sessions and say which date you used. Group by project. For each session give the key decisions, open questions " +
            "or blockers, and my own action items. End with the changes you would suggest to Priorities.md. Do not edit any " +
            "other file. Then show me the briefing here.");
    }

    /// <summary>Writes the note's ## Summary section (decisions + action items).</summary>
    public static string SummarizeNote(string relativePath) => Clean(
        $"Summarize the session note {Quote(relativePath)}. Write the result under its ## Summary heading: create the heading " +
        "on its own line right after the # title line if it is missing, and replace what is under it if it exists. Include " +
        "the key decisions, open questions, and my action items as - [ ] lines. Do not change the frontmatter, the title or " +
        "any other section.");

    /// <summary>Updates Priorities.md from the note's action items.</summary>
    public static string UpdatePriorities(string relativePath)
    {
        var stem = Path.GetFileNameWithoutExtension(relativePath);
        return Clean(
            $"Update Priorities.md from the session note {Quote(relativePath)}. Only use action items that are mine. Under " +
            $"## Active, add each new one as a - [ ] task ending with ([[{stem}]]), next to related items; update an existing " +
            "item or add a plain - status line under it instead of adding a duplicate. Do not reorder, archive or tick " +
            "anything unless the note says it is done. Then list what you changed.");
    }

    /// <summary>
    /// The terminal command line: the assistant command, plus the first message as one quoted argument when given.
    /// </summary>
    public static string CommandLine(string command, string? prompt)
    {
        var cmd = string.IsNullOrWhiteSpace(command) ? "claude" : command.Trim();
        return string.IsNullOrWhiteSpace(prompt) ? cmd : $"{cmd} \"{Clean(prompt)}\"";
    }

    /// <summary>Single line, no double quotes (they would end the command-line argument).</summary>
    internal static string Clean(string text) =>
        string.Join(' ', text.Replace('"', '\'').Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string Quote(string relativePath) => $"`{relativePath.Replace('\\', '/')}`";
}
