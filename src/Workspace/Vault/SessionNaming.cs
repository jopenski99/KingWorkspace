using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Workspace.Vault;

/// <summary>
/// Session files are named "yyyy-MM-dd HHmm Title.md" so they sort chronologically by name
/// and listing them never needs to open a file.
/// </summary>
public static partial class SessionNaming
{
    public const string DefaultTitle = "Session";
    public const string NotesHeading = "## Notes";
    private const int MaxTitleLength = 80;
    private static readonly char[] ObsidianUnsafe = ['#', '^', '[', ']', '|'];

    [GeneratedRegex(@"^(?<d>\d{4}-\d{2}-\d{2}) (?<t>\d{4})(?: (?<title>.*))?$")]
    private static partial Regex StemPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    public static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name) sb.Append(invalid.Contains(c) || ObsidianUnsafe.Contains(c) ? ' ' : c);

        var result = Whitespace().Replace(sb.ToString(), " ").Trim().Trim('.').Trim();
        if (result.Length > MaxTitleLength) result = result[..MaxTitleLength].TrimEnd();
        return result;
    }

    public static string FileStem(DateTime start, string title)
    {
        var clean = Sanitize(title);
        return $"{start:yyyy-MM-dd HHmm} {(clean.Length == 0 ? DefaultTitle : clean)}";
    }

    public static (DateTime? Start, string Title) ParseStem(string stem)
    {
        var m = StemPattern().Match(stem);
        if (!m.Success) return (null, stem);

        var ok = DateTime.TryParseExact($"{m.Groups["d"].Value} {m.Groups["t"].Value}", "yyyy-MM-dd HHmm",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var start);
        var title = m.Groups["title"].Success && m.Groups["title"].Value.Length > 0 ? m.Groups["title"].Value : DefaultTitle;
        return (ok ? start : null, title);
    }

    public static string SessionTemplate(string project, DateTime start, string title) =>
        $"""
        ---
        type: session
        project: "[[{project}]]"
        date: {start:yyyy-MM-dd}
        time: "{start:HH:mm}"
        tags:
          - session
        ---
        # {title}

        {NotesHeading}

        """.Replace("\r\n", "\n");

    public static string ProjectTemplate(string project) =>
        $"""
        ---
        type: project
        tags:
          - project
        ---
        # {project}

        Discussion sessions for {project}. New sessions are linked here by Workspace.

        ## Sessions

        """.Replace("\r\n", "\n");
}
