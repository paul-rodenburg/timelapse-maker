using System.Text.RegularExpressions;

namespace TimelapseMaker.Core;

/// <summary>The notes of one version, from versions.md.</summary>
public sealed partial record ReleaseNotes(string Version, string Markdown)
{
    /// <summary>Leaves out a patch number of zero, as in the headings of versions.md.</summary>
    public static string DisplayVersion(string number) =>
        System.Version.TryParse(number, out var version) && version.Build == 0 && version.Revision <= 0
            ? version.ToString(2) : number;

    /// <summary>Reads the notes of the installed version and all earlier ones, in the order of the file.</summary>
    public static IEnumerable<ReleaseNotes> ReadHistory(string history, string current)
    {
        var headings = HeadingRegex().Matches(history);
        var installed = Three(current);
        for (int i = 0; i < headings.Count; i++)
        {
            var heading = headings[i];
            string number = heading.Groups[1].Value;
            if (Three(number) > installed) continue;
            int start = heading.Index + heading.Length;
            int end = i + 1 < headings.Count ? headings[i + 1].Index : history.Length;
            yield return new(DisplayVersion(number), history[start..end].Trim());
        }

        static Version Three(string number)
        {
            var v = System.Version.Parse(number);
            return new(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    [GeneratedRegex(@"^##[ \t]+(\d+\.\d+(?:\.\d+)?)[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex HeadingRegex();
}
