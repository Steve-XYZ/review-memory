using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Octokit;
using ReviewMemory.Core;
using ReviewMemory.Core.Reporting;
using ReviewMemory.GitHub;

namespace ReviewMemory.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IndexModel(PublicPullRequestHistory history, ILogger<IndexModel> logger, RepositoryIndex? index = null) : PageModel
{
    public string Input { get; private set; } = "";
    public string? Repository { get; private set; }
    public int Number { get; private set; }
    public string? PullRequestTitle { get; private set; }
    public string? ErrorMessage { get; private set; }
    public bool InvalidLink { get; private set; }
    public bool IsExample { get; private set; }
    public int? EarlierPullRequests { get; private set; }
    public string? TitleSearchTerm { get; private set; }
    public IReadOnlyList<SearchHit> Discussions { get; private set; } = [];
    public string PullRequestUrl => $"https://github.com/{Repository}/pull/{Number}";

    public async Task OnGetAsync([FromQuery(Name = "pr")] string? pullRequest, CancellationToken cancellationToken)
    {
        if (!Request.Query.ContainsKey("pr"))
        {
            ShowExample();
            return;
        }

        Input = pullRequest?.Trim() ?? "";
        var link = PullRequestLink.Parse(Input);
        if (link is null)
        {
            InvalidLink = true;
            ErrorMessage = "Enter a GitHub pull request URL, such as https://github.com/owner/repo/pull/123.";
            return;
        }

        if (index is not null && link.Repository.Equals(index.Repository, StringComparison.OrdinalIgnoreCase) &&
            await TryReadIndexAsync(index, link.Number, cancellationToken))
        {
            return;
        }

        if (link.Repository.Equals(ExampleReview.Repository, StringComparison.OrdinalIgnoreCase) &&
            link.Number == ExampleReview.Number)
        {
            ShowExample();
            return;
        }

        await ReadGitHubAsync(link, cancellationToken);
    }

    private void ShowExample()
    {
        IsExample = true;
        Repository = ExampleReview.Repository;
        Number = ExampleReview.Number;
        PullRequestTitle = ExampleReview.Title;
        Discussions = ExampleReview.Discussions;
    }

    private async Task<bool> TryReadIndexAsync(RepositoryIndex index, int number, CancellationToken cancellationToken)
    {
        try
        {
            var pullRequest = await index.Search.GetPullRequestAsync(index.Repository, number, cancellationToken);
            if (pullRequest is null)
            {
                return false;
            }

            Discussions = await index.Search.ContextForPullRequestAsync(
                index.Repository, number, new SearchQuery("", Limit: 5) { IncludeVerifiedDecisions = index.ShowVerifiedDecisions },
                cancellationToken);
            Repository = pullRequest.Repo;
            Number = pullRequest.Number;
            PullRequestTitle = pullRequest.Title;
            return true;
        }
        catch (NpgsqlException exception)
        {
            logger.LogWarning(exception, "Could not read the review index for {Repository}", index.Repository);
            return false;
        }
    }

    private async Task ReadGitHubAsync(PullRequestLink link, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        var separator = link.Repository.IndexOf('/');
        try
        {
            var result = await history.FindAsync(link.Repository[..separator], link.Repository[(separator + 1)..],
                link.Number, timeout.Token);
            if (result is null)
            {
                ErrorMessage = $"GitHub could not find public PR #{link.Number} in {link.Repository}. Check the link and repository visibility.";
                return;
            }

            Repository = result.Repository;
            Number = result.Number;
            PullRequestTitle = result.Title;
            EarlierPullRequests = result.EarlierPullRequests;
            TitleSearchTerm = result.TitleSearchTerm;
            Discussions = result.Discussions;
        }
        catch (ApiException exception) when (exception is RateLimitExceededException or AbuseException ||
                                             exception.StatusCode == HttpStatusCode.TooManyRequests)
        {
            ErrorMessage = "GitHub’s public request limit was reached. Try again later or view the saved example.";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            ErrorMessage = "GitHub took too long to return review history. Try again.";
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            logger.LogWarning(exception, "Could not retrieve public review history for {Repository}", link.Repository);
            ErrorMessage = "Could not retrieve review history from GitHub. Try again in a moment.";
        }
    }
}
