using System.Net;
using System.Text;
using Octokit;
using Octokit.Internal;
using ReviewMemory.Core.Decisions;
using Xunit;

namespace ReviewMemory.GitHub.Tests;

public sealed class PublicPullRequestHistoryTests
{
    [Fact]
    public async Task Finds_and_ranks_earlier_public_review_discussions_across_pages()
    {
        var history = History(request =>
        {
            var uri = request.RequestUri!;
            var path = uri.AbsolutePath;
            var secondPage = uri.Query.TrimStart('?').Split('&').Contains("page=2");
            if (path == "/search/issues")
            {
                var query = Uri.UnescapeDataString(uri.Query);
                Assert.Contains("repo:acme/app", query);
                Assert.Contains("merged:<2026-12-07T14:50:46Z", query);
                Assert.Contains("notes", query);
                Assert.Contains("per_page=4", query);
            }

            return path switch
            {
                "/repos/acme/app/pulls/50" => Json("""
                    {"number":50,"title":"feat(notes): redesign note tools","created_at":"2026-12-07T14:50:46Z",
                     "base":{"repo":{"full_name":"acme/app","private":false}}}
                    """),
                "/search/issues" => Json("""
                    {"items":[
                      {"number":50,"html_url":"https://github.com/acme/app/pull/50","created_at":"2026-12-07T14:50:46Z"},
                      {"number":23,"html_url":"https://github.com/other/app/pull/23","created_at":"2026-12-03T14:50:46Z"},
                      {"number":42,"title":"feat(notes): add note tools","html_url":"https://github.com/acme/app/pull/42","created_at":"2026-12-04T14:50:46Z"}
                    ]}
                    """),
                "/repos/acme/app/pulls/50/files" when secondPage => Json("""[{"filename":"notes.cs"}]"""),
                "/repos/acme/app/pulls/50/files" => Json("""[{"filename":"readme.md"}]""", nextPageFor: path),
                "/repos/acme/app/pulls/42/comments" when secondPage => Json("""
                    [
                      {"id":81,"in_reply_to_id":80,"body":"Fixed.","created_at":"2026-12-05T12:00:00Z"},
                      {"id":82,"in_reply_to_id":80,"body":"Not an issue.","created_at":"2026-12-08T10:00:00Z"}
                    ]
                    """),
                "/repos/acme/app/pulls/42/comments" => Json("""
                    [{"id":80,"path":"notes.cs","position":3,"body":"Keep the original note title.","created_at":"2026-12-05T10:00:00Z"}]
                    """, nextPageFor: path),
                "/repos/acme/app/pulls/42/reviews" when secondPage => Json("""
                    [
                      {"id":90,"state":"COMMENTED","body":"Consider the title length.","submitted_at":"2026-12-05T11:00:00Z"},
                      {"id":92,"state":"COMMENTED","body":"Later review","submitted_at":"2026-12-08T10:00:00Z"}
                    ]
                    """),
                "/repos/acme/app/pulls/42/reviews" => Json("""[{"id":91,"state":"PENDING","body":"Draft review"}]""", nextPageFor: path),
                _ => throw new InvalidOperationException($"Unexpected GitHub request {path}"),
            };
        });

        var result = Assert.IsType<PublicPullRequestContext>(await history.FindAsync("acme", "app", 50, default));

        Assert.Equal("acme/app", result.Repository);
        Assert.Equal(50, result.Number);
        Assert.Equal(1, result.EarlierPullRequests);
        Assert.Collection(result.Discussions,
            thread =>
            {
                Assert.Equal("https://github.com/acme/app/pull/42#discussion_r80", thread.Url);
                Assert.Equal(DecisionOutcome.Accepted, thread.Outcome);
            },
            summary => Assert.Equal("https://github.com/acme/app/pull/42#pullrequestreview-90", summary.Url));
    }

    [Fact]
    public async Task Stops_when_the_target_is_not_public()
    {
        var history = History(request =>
        {
            Assert.Equal("/repos/acme/app/pulls/50", request.RequestUri!.AbsolutePath);
            return Json("""{"number":50,"base":{"repo":{"full_name":"acme/app","private":true}}}""");
        });

        Assert.Null(await history.FindAsync("acme", "app", 50, default));
    }

    private static PublicPullRequestHistory History(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new Connection(new ProductHeaderValue("tests"), new Uri("https://api.github.com"),
            new InMemoryCredentialStore(Credentials.Anonymous), new HttpClientAdapter(() => new GitHubHandler(respond)),
            new SimpleJsonSerializer()));

    private static HttpResponseMessage Json(string body, string? nextPageFor = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (nextPageFor is not null)
        {
            response.Headers.TryAddWithoutValidation("Link", $"<https://api.github.com{nextPageFor}?per_page=100&page=2>; rel=\"next\"");
        }

        return response;
    }

    private sealed class GitHubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Headers.Authorization);
            return Task.FromResult(respond(request));
        }
    }
}
