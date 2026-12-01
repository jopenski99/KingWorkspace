using System.Text.RegularExpressions;

namespace Workspace.Vault;

/// <summary>Small pure helpers for note lines and Obsidian wikilinks.</summary>
public static partial class NoteText
{
    [GeneratedRegex(@"\[\[(?<target>[^\]|#]+)(?:#[^\]|]*)?(?:\|(?<alias>[^\]]+))?\]\]")]
    private static partial Regex WikiLink();

    [GeneratedRegex(@"^\s*(?:#+\s+|>\s*)?(?:[-*+]\s+)?(?:\[[ xX]\]\s*)?")]
    private static partial Regex LineMarkers();

    /// <summary>
    /// Formats one quick-capture input as a Markdown line.
    /// "[] x" or "[ ] x" becomes an action item; lines already in Markdown form are kept; anything else becomes a bullet.
    /// </summary>
    public static string? FormatCapture(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var t = input.Trim();

        string? actionRest = t.StartsWith("[ ]") ? t[3..] : t.StartsWith("[]") ? t[2..] : null;
        if (actionRest is not null)
        {
            actionRest = actionRest.Trim();
            return actionRest.Length == 0 ? null : $"- [ ] {actionRest}";
        }

        if (t.StartsWith("- ") || t.StartsWith("* ") || t.StartsWith("> ") || t.StartsWith('#')) return t;
        return $"- {t}";
    }

    /// <summary>Formats each non-empty line of a (possibly multi-line) capture. Empty result means nothing to write.</summary>
    public static IReadOnlyList<string> FormatCaptureLines(string? input) =>
        (input ?? "").Replace("\r\n", "\n").Split('\n')
            .Select(FormatCapture)
            .OfType<string>()
            .ToList();

    /// <summary>Normalizes free text (a summary paragraph) for insertion: LF endings, no trailing spaces, no blank edges.</summary>
    public static string? NormalizeBlock(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var lines = input.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd()).ToList();
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);

        // Remove shared indentation from pasted text; 4+ leading spaces would otherwise become a Markdown code block.
        var indent = lines.Where(l => l.Length > 0).Min(l => l.Length - l.TrimStart().Length);
        return string.Join("\n", lines.Select(l => l.Length >= indent ? l[indent..] : l));
    }

    public static string AppendLines(string text, IEnumerable<string> lines)
    {
        var body = string.Join("\n", lines);
        if (body.Length == 0) return text;
        var sep = text.Length > 0 && !text.EndsWith('\n') ? "\n" : "";
        return text + sep + body + "\n";
    }

    /// <summary>
    /// Adds <paramref name="block"/> to the end of the section under <paramref name="heading"/> (e.g. "## Summary").
    /// If the section doesn't exist it is created right after the note's H1 title (after frontmatter if there is no title).
    /// The section ends at the next H1/H2 heading. When the section is created in front of content that has no heading
    /// of its own, <paramref name="followingHeading"/> is inserted before that content so it stays out of the new section.
    /// </summary>
    public static string InsertIntoSection(string text, string heading, string block, string? followingHeading = null)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1); // trailing newline
        var blockLines = block.Split('\n');

        var h = lines.FindIndex(l => string.Equals(l.Trim(), heading, StringComparison.OrdinalIgnoreCase));
        if (h >= 0)
        {
            var end = lines.FindIndex(h + 1, l => SectionBreak().IsMatch(l));
            if (end < 0) end = lines.Count;
            var at = end;
            while (at - 1 > h && lines[at - 1].Trim().Length == 0) at--;

            var insert = new List<string>();
            if (at - 1 > h) insert.Add("");          // paragraph break after existing content
            insert.AddRange(blockLines);
            if (at < lines.Count && lines[at].Trim().Length > 0) insert.Add("");
            lines.InsertRange(at, insert);
            return string.Join("\n", lines) + "\n";
        }

        var p = AfterTitle(lines);
        var before = lines.Take(p).ToList();
        while (before.Count > 0 && before[^1].Trim().Length == 0) before.RemoveAt(before.Count - 1);
        var after = lines.Skip(p).SkipWhile(l => l.Trim().Length == 0).ToList();

        var result = new List<string>(before);
        if (result.Count > 0) result.Add("");
        result.Add(heading);
        result.AddRange(blockLines);
        if (after.Count > 0)
        {
            result.Add("");
            if (followingHeading is not null && !SectionBreak().IsMatch(after[0])) result.Add(followingHeading);
            result.AddRange(after);
        }
        return string.Join("\n", result) + "\n";
    }

    [GeneratedRegex(@"^#{1,2}\s")]
    private static partial Regex SectionBreak();

    /// <summary>Index just after the first H1 (skipping frontmatter); after the frontmatter if there is no H1.</summary>
    private static int AfterTitle(List<string> lines)
    {
        var start = 0;
        if (lines.Count > 0 && lines[0].Trim() == "---")
        {
            var close = lines.FindIndex(1, l => l.Trim() == "---");
            start = close < 0 ? 0 : close + 1;
        }
        var h1 = lines.FindIndex(start, l => l.StartsWith("# "));
        return h1 < 0 ? start : h1 + 1;
    }

    /// <summary>
    /// Removes list lines that consist only of a link to <paramref name="stem"/> (e.g. "- [[2026-11-16 1430 Auth]]"),
    /// as written by the project index. Lines with other text around the link are left alone.
    /// </summary>
    public static string RemoveLinkLines(string text, string stem)
    {
        var target = $"[[{stem}]]";
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var kept = lines.Where(l =>
        {
            var t = l.Trim();
            if (t.StartsWith("- ") || t.StartsWith("* ")) t = t[2..].Trim();
            return !string.Equals(t, target, StringComparison.Ordinal);
        });
        return string.Join("\n", kept);
    }

    /// <summary>Strips list, checkbox, heading and quote markers so a note line can become a priority task.</summary>
    public static string? ToTaskText(string line)
    {
        var t = LineMarkers().Replace(line, "").Trim();
        return t.Length == 0 ? null : t;
    }

    /// <summary>The logical (not visually wrapped) line that contains <paramref name="caret"/>.</summary>
    public static string LineAt(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        var start = caret == 0 ? -1 : text.LastIndexOf('\n', caret - 1);
        start = start < 0 ? 0 : start + 1;
        var end = text.IndexOf('\n', caret);
        if (end < 0) end = text.Length;
        return text[start..end].TrimEnd('\r');
    }

    /// <summary>Replaces <c>[[target|alias]]</c> with alias (or target) for display.</summary>
    public static string DisplayLinks(string text) =>
        WikiLink().Replace(text, m => m.Groups["alias"].Success ? m.Groups["alias"].Value : m.Groups["target"].Value);

    public static string? FirstLinkTarget(string text)
    {
        var m = WikiLink().Match(text);
        return m.Success ? m.Groups["target"].Value.Trim() : null;
    }
}
