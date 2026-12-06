using System.Net;
using System.Text;
using Octokit;
using Octokit.Internal;
using ReviewMemory.Core;
using ReviewMemory.GitHub;

namespace ReviewMemory.GitHub.Tests;

public sealed class GitHubPullRequestSourceTests
{
    [Fact]
    public void Sobrescribe_resolved_cruzando_por_el_id_del_comentario_raiz()
    {
        var threads = new List<ReviewThreadData> { Thread(111), Thread(222) };
        var resolvedByRootCommentId = new Dictionary<long, bool> { [111] = true };

        var enriched = GitHubPullRequestSource.WithResolved(threads, resolvedByRootCommentId);

        Assert.Equal(2, enriched.Count);
        Assert.True(enriched[0].Resolved);
        Assert.False(enriched[1].Resolved);
    }

    [Fact]
    public void Sin_mapa_deja_los_hilos_intactos()
    {
        var threads = new List<ReviewThreadData> { Thread(111, resolved: true) };

        var same = GitHubPullRequestSource.WithResolved(threads, new Dictionary<long, bool>());

        Assert.Same(threads, same);
    }

    [Fact]
    public async Task Fallo_de_GraphQL_degrada_a_vacio_y_avisa_una_sola_vez()
    {
        var reasons = new List<string>();
        var source = NewSource(
            "token",
            reason => reasons.Add(reason),
            new GitHubGraphQLClient(new HttpClient(new ThrowingHandler()), "token"));

        var first = await source.ResolvedStatesOrEmptyAsync("acme", "app", 1);
        var second = await source.ResolvedStatesOrEmptyAsync("acme", "app", 2);

        Assert.Empty(first);
        Assert.Empty(second);
        Assert.Single(reasons);
    }

    [Fact]
    public async Task Sin_token_degrada_con_motivo_explicito()
    {
        var reasons = new List<string>();
        var source = NewSource(null, reasons.Add, graphQl: null);

        var resolved = await source.ResolvedStatesOrEmptyAsync("acme", "app", 1);

        Assert.Empty(resolved);
        var reason = Assert.Single(reasons);
        Assert.Contains("token", reason);
    }

    [Fact]
    public async Task Index_reads_submitted_review_text_and_comments_from_the_closer()
    {
        var connection = new Connection(new ProductHeaderValue("tests"), new Uri("https://api.github.com"),
            new InMemoryCredentialStore(Credentials.Anonymous), new HttpClientAdapter(() => new DiscussionHandler()),
            new SimpleJsonSerializer());
        var source = new GitHubPullRequestSource(null, null, null, new GitHubClient(connection));

        var results = new List<PullRequestData>();
        await foreach (var pr in source.GetRecentPullRequestsAsync("acme", "app", 2))
        {
            results.Add(pr);
        }

        Assert.Collection(results,
            closed => Assert.Collection(closed.Discussions,
                summary => Assert.Equal(new PullRequestDiscussionData(41, PullRequestDiscussionSource.ReviewSummary,
                    "End moves the highlight", DateTimeOffset.Parse("2026-12-04T02:20:15Z")), summary),
                comment => Assert.Equal(new PullRequestDiscussionData(51, PullRequestDiscussionSource.ClosingComment,
                    "Closing until selection and focus have separate styles", DateTimeOffset.Parse("2026-12-04T02:22:01Z")), comment)),
            open => Assert.Empty(open.Discussions));
    }

    private static GitHubPullRequestSource NewSource(
        string? token, Action<string> degraded, GitHubGraphQLClient? graphQl) =>
        new(token, degraded, graphQl);

    private static ReviewThreadData Thread(long id, bool resolved = false) => new(
        Id: id,
        Path: "src/A.cs",
        Line: 10,
        Resolved: resolved,
        Finding: new ReviewCommentData(id, "reviewer", "finding", DateTimeOffset.UtcNow),
        Replies: []);

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("conexión rechazada");
    }

    private sealed class DiscussionHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = request.RequestUri!.AbsolutePath switch
            {
                "/repos/acme/app/pulls" => """
                    [
                      {"number":1,"closed_at":"2026-12-04T02:21:28Z","state":"closed"},
                      {"number":2,"state":"open"}
                    ]
                    """,
                "/repos/acme/app/pulls/1/reviews" => """
                    [
                      {"id":41,"state":"APPROVED","body":"End moves the highlight","submitted_at":"2026-12-04T02:20:15Z"},
                      {"id":42,"state":"COMMENTED","body":"  ","submitted_at":"2026-12-04T02:20:16Z"},
                      {"id":43,"state":"PENDING","body":"Draft review"}
                    ]
                    """,
                "/repos/acme/app/issues/1/events" => """
                    [
                      {"event":"closed","actor":{"login":"original-closer"},"created_at":"2026-12-04T02:00:00Z"},
                      {"event":"closed","actor":{"login":"maintainer"},"created_at":"2026-12-04T02:21:28Z"}
                    ]
                    """,
                "/repos/acme/app/issues/1/comments" => """
                    [
                      {"id":51,"user":{"login":"maintainer"},"body":"Closing until selection and focus have separate styles","created_at":"2026-12-04T02:22:01Z"},
                      {"id":52,"user":{"login":"maintainer"},"body":"Later conversation","created_at":"2026-12-04T02:27:01Z"},
                      {"id":53,"user":{"login":"another-user"},"body":"Ordinary conversation","created_at":"2026-12-04T02:21:28Z"}
                    ]
                    """,
                "/repos/acme/app/pulls/1/files" or "/repos/acme/app/pulls/1/comments" or
                    "/repos/acme/app/pulls/2/files" or "/repos/acme/app/pulls/2/comments" or
                    "/repos/acme/app/pulls/2/reviews" => "[]",
                _ => throw new InvalidOperationException($"Unexpected GitHub request {request.RequestUri}"),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        }
    }
}
