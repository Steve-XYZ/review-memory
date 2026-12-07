using System.Globalization;
using System.Text.RegularExpressions;
using Octokit;
using ReviewMemory.Core;
using ReviewMemory.Core.Decisions;
using ReviewMemory.Core.Ranking;
using ReviewMemory.Core.Reporting;

namespace ReviewMemory.GitHub;

public sealed record PublicPullRequestContext(
    string Repository, int Number, string Title, DateTimeOffset OpenedAt, string? TitleSearchTerm,
    int EarlierPullRequests, IReadOnlyList<SearchHit> Discussions);

public sealed partial class PublicPullRequestHistory
{
    private const int PullRequestLimit = 4;
    private const int DiscussionLimit = 5;
    private const string JsonMediaType = "application/vnd.github+json";
    private readonly IConnection _connection;

    public PublicPullRequestHistory() : this(new GitHubClient(new ProductHeaderValue("review-memory")))
    {
    }

    public PublicPullRequestHistory(GitHubClient client) : this(client.Connection)
    {
    }

    internal PublicPullRequestHistory(IConnection connection) => _connection = connection;

    public async Task<PublicPullRequestContext?> FindAsync(
        string owner, string name, int number, CancellationToken cancellationToken)
    {
        var target = await GetTargetAsync(owner, name, number, cancellationToken);
        if (target?.Base?.Repository is not { Private: false, FullName: not null } repository)
        {
            return null;
        }

        var topic = FindTopic(target.Title);
        if (topic is null)
        {
            return new PublicPullRequestContext(repository.FullName, target.Number, target.Title, target.CreatedAt, null, 0, []);
        }

        var cutoff = target.CreatedAt;
        var date = cutoff.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var candidates = await GetAsync<SearchIssuesResult>("search/issues", new Dictionary<string, string>
        {
            ["q"] = $"repo:{repository.FullName} is:pr is:merged merged:<{date} {topic} in:title",
            ["sort"] = "created",
            ["order"] = "desc",
            ["per_page"] = PullRequestLimit.ToString(CultureInfo.InvariantCulture),
        }, cancellationToken);
        var earlier = candidates.Items
            .Where(item => item.Number != target.Number && item.CreatedAt < cutoff &&
                string.Equals(item.HtmlUrl, $"https://github.com/{repository.FullName}/pull/{item.Number}",
                    StringComparison.OrdinalIgnoreCase))
            .Take(PullRequestLimit)
            .ToArray();
        if (earlier.Length == 0)
        {
            return new PublicPullRequestContext(repository.FullName, target.Number, target.Title, cutoff, topic, 0, []);
        }

        var files = await GetPagesAsync<PullRequestFile>(
            $"repos/{repository.FullName}/pulls/{target.Number}/files", cancellationToken);
        var paths = files.Select(file => file.FileName).ToHashSet(StringComparer.Ordinal);
        var titleTerms = TitleTerms(target.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hits = new List<SearchHit>();
        foreach (var candidate in earlier)
        {
            var discussions = await GetDiscussionsAsync(repository.FullName, candidate, cutoff, paths, titleTerms, cancellationToken);
            hits.AddRange(discussions);
        }

        return new PublicPullRequestContext(repository.FullName, target.Number, target.Title, cutoff, topic, earlier.Length,
            hits.OrderByDescending(hit => hit.Score).ThenByDescending(hit => hit.CreatedAt).Take(DiscussionLimit).ToArray());
    }

    private async Task<PullRequest?> GetTargetAsync(string owner, string name, int number, CancellationToken cancellationToken)
    {
        try
        {
            return await GetAsync<PullRequest>(
                $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/pulls/{number}", [], cancellationToken);
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    private async Task<IReadOnlyList<SearchHit>> GetDiscussionsAsync(string repo, Issue candidate, DateTimeOffset cutoff,
        HashSet<string> paths, HashSet<string> titleTerms, CancellationToken cancellationToken)
    {
        var route = $"repos/{repo}/pulls/{candidate.Number}";
        var comments = await GetPagesAsync<PullRequestReviewComment>($"{route}/comments", cancellationToken);
        var reviews = await GetPagesAsync<PullRequestReview>($"{route}/reviews", cancellationToken);
        var titleMatch = TitleTerms(candidate.Title).Count(titleTerms.Contains) / (double)Math.Max(titleTerms.Count, 1);
        var found = new List<SearchHit>();

        foreach (var thread in GitHubPullRequestSource.BuildThreads(comments.Where(comment => comment.CreatedAt < cutoff).ToArray()))
        {
            var finding = thread.Finding;
            if (string.IsNullOrWhiteSpace(finding.Body))
            {
                continue;
            }

            var decision = DecisionInferrer.Infer(thread);
            var sameFile = paths.Contains(thread.Path);
            found.Add(new SearchHit(thread.Id, repo, candidate.Number, candidate.Title, thread.Path, thread.Line,
                finding.Body, decision.Outcome, decision.Reason, Score(titleMatch, sameFile, cutoff, finding.CreatedAt), finding.CreatedAt)
            {
                MatchedPath = sameFile ? thread.Path : null,
            });
        }

        foreach (var review in GitHubPullRequestSource.ReviewSummaries(reviews).Where(review => review.CreatedAt < cutoff))
        {
            found.Add(new SearchHit(review.Id, repo, candidate.Number, candidate.Title, "", null, review.Body,
                DecisionOutcome.Unknown, null, Score(titleMatch, false, cutoff, review.CreatedAt), review.CreatedAt, review.Source));
        }

        return found;
    }

    private async Task<T> GetAsync<T>(string path, Dictionary<string, string> parameters, CancellationToken cancellationToken) =>
        (await _connection.Get<T>(new Uri(path, UriKind.Relative), parameters, JsonMediaType, cancellationToken)).Body;

    private async Task<IReadOnlyList<T>> GetPagesAsync<T>(string path, CancellationToken cancellationToken)
    {
        var endpoint = new Uri(path, UriKind.Relative);
        var parameters = new Dictionary<string, string> { ["per_page"] = "100" };
        var items = new List<T>();

        for (var page = 1; ; page++)
        {
            parameters["page"] = page.ToString(CultureInfo.InvariantCulture);
            var response = await _connection.Get<T[]>(endpoint, parameters, JsonMediaType, cancellationToken);
            items.AddRange(response.Body);
            if (response.HttpResponse.ApiInfo?.Links.ContainsKey("next") != true)
            {
                return items;
            }
        }
    }

    private static double Score(double titleMatch, bool sameFile, DateTimeOffset cutoff, DateTimeOffset created) =>
        Scoring.Combine(new SearchHitComponents(titleMatch, sameFile ? 1 : 0,
            Math.Exp(-(cutoff - created).TotalDays / RankingWeights.RecencyHalfLifeDays)));

    private static string? FindTopic(string title)
    {
        var scope = ConventionalScope().Match(title);
        return scope.Success ? scope.Groups[1].Value : TitleTerms(title).MaxBy(term => term.Length);
    }

    private static IEnumerable<string> TitleTerms(string title) =>
        Words().Matches(title).Select(match => match.Value).Distinct(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"^[a-z]+\(([\p{L}\p{Nd}]{3,})[,)]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ConventionalScope();

    [GeneratedRegex(@"\p{L}[\p{L}\p{Nd}]{2,}")]
    private static partial Regex Words();
}
