using System.Text;
using System.Text.RegularExpressions;

namespace Workspace.Vault;

public enum PriorityKind
{
    /// <summary>Checkable item: <c>- [ ] text</c>.</summary>
    Task,
    /// <summary>Stays visible until archived, no checkbox: <c>- text</c>.</summary>
    Focus,
    /// <summary>Any other line found in the Active section. Hidden in the UI, preserved on save.</summary>
    Raw,
}

public sealed record PriorityEntry(PriorityKind Kind, string Text, bool Done = false);

public sealed class PriorityDocument
{
    public string Preamble { get; set; } = "";
    public List<PriorityEntry> Active { get; } = new();
    public List<string> Archive { get; } = new();
}

/// <summary>
/// Priorities.md format:
/// <code>
/// (frontmatter / title / anything — kept verbatim)
/// ## Active
/// - [ ] a task
/// - a focus item
/// ## Archive
/// - [x] old task (done 2026-11-16)
/// </code>
/// </summary>
public static partial class PriorityMarkdown
{
    public const string ActiveHeading = "## Active";
    public const string ArchiveHeading = "## Archive";

    public const string DefaultPreamble =
        "---\ntype: priorities\n---\n# Priorities\n\n" +
        "Managed by Workspace. `- [ ]` lines are tasks, plain `- ` lines are focus items. Order is manual.";

    [GeneratedRegex(@"^\s*[-*+]\s+\[(?<mark>[ xX])\]\s?(?<text>.*)$")]
    private static partial Regex TaskLine();

    [GeneratedRegex(@"^\s*[-*+]\s+(?<text>.*)$")]
    private static partial Regex BulletLine();

    public static PriorityDocument Parse(string markdown)
    {
        var doc = new PriorityDocument();
        var preamble = new List<string>();
        var section = 0; // 0 = preamble, 1 = active, 2 = archive

        foreach (var line in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var trimmed = line.TrimEnd();
            if (section < 2 && IsHeading(trimmed, ArchiveHeading)) { section = 2; continue; }
            if (section == 0 && IsHeading(trimmed, ActiveHeading)) { section = 1; continue; }

            switch (section)
            {
                case 0: preamble.Add(line); break;
                case 1: if (trimmed.Length > 0) doc.Active.Add(ParseEntry(trimmed)); break;
                default: doc.Archive.Add(trimmed); break;
            }
        }

        doc.Preamble = string.Join("\n", preamble).Trim();
        TrimBlankEdges(doc.Archive);
        return doc;
    }

    public static string Serialize(PriorityDocument doc)
    {
        var sb = new StringBuilder();
        sb.Append(string.IsNullOrWhiteSpace(doc.Preamble) ? DefaultPreamble : doc.Preamble.Trim());
        sb.Append("\n\n").Append(ActiveHeading).Append('\n');
        foreach (var entry in doc.Active) sb.Append(Format(entry)).Append('\n');
        sb.Append('\n').Append(ArchiveHeading).Append('\n');
        foreach (var line in doc.Archive) sb.Append(line).Append('\n');
        return sb.ToString();
    }

    public static string Format(PriorityEntry entry) => entry.Kind switch
    {
        PriorityKind.Task => $"- [{(entry.Done ? 'x' : ' ')}] {entry.Text}",
        PriorityKind.Focus => $"- {entry.Text}",
        _ => entry.Text,
    };

    public static string FormatArchived(PriorityEntry entry, DateOnly on) => entry.Kind switch
    {
        PriorityKind.Task when entry.Done => $"- [x] {entry.Text} (done {on:yyyy-MM-dd})",
        PriorityKind.Task => $"- [ ] {entry.Text} (dropped {on:yyyy-MM-dd})",
        PriorityKind.Focus => $"- {entry.Text} (archived {on:yyyy-MM-dd})",
        _ => entry.Text,
    };

    private static PriorityEntry ParseEntry(string line)
    {
        var task = TaskLine().Match(line);
        if (task.Success)
            return new PriorityEntry(PriorityKind.Task, task.Groups["text"].Value.Trim(), task.Groups["mark"].Value != " ");

        var bullet = BulletLine().Match(line);
        if (bullet.Success)
            return new PriorityEntry(PriorityKind.Focus, bullet.Groups["text"].Value.Trim());

        return new PriorityEntry(PriorityKind.Raw, line);
    }

    private static bool IsHeading(string line, string heading) =>
        string.Equals(line.Trim(), heading, StringComparison.OrdinalIgnoreCase);

    private static void TrimBlankEdges(List<string> lines)
    {
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
    }
}
