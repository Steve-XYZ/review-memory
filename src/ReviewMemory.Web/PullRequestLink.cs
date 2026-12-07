using System.Globalization;
using System.Text.RegularExpressions;

namespace ReviewMemory.Web;

internal sealed partial record PullRequestLink(string Repository, int Number)
{
    [GeneratedRegex(@"\Ahttps://github\.com/(?<repo>[a-z0-9-]+/[a-z0-9_.-]+)/pull/(?<number>[0-9]+)(?:/(?:files|changes|commits|checks))?/?(?:[?#].*)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GitHubPullRequest();

    public static PullRequestLink? Parse(string url)
    {
        var match = GitHubPullRequest().Match(url);
        if (!match.Success ||
            !int.TryParse(match.Groups["number"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
            number <= 0)
        {
            return null;
        }

        var repo = match.Groups["repo"].Value;
        return repo.EndsWith("/.", StringComparison.Ordinal) || repo.EndsWith("/..", StringComparison.Ordinal)
            ? null
            : new PullRequestLink(repo, number);
    }
}
