using System.Diagnostics;
using System.Text.Json;
using Npgsql;
using Octokit;
using ReviewMemory.Core;
using ReviewMemory.Core.Decisions;
using ReviewMemory.GitHub;
using ReviewMemory.Storage;

namespace ReviewMemory.Cli;

internal static class RetrievalBenchmark
{
    private const int Limit = 5;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static async Task RunAsync(FileInfo file, NpgsqlDataSource dataSource, string? token, bool prepare,
        TextWriter output, TextWriter progress, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenRead();
        var manifest = await JsonSerializer.DeserializeAsync<Manifest>(stream, JsonOptions, cancellationToken);
        if (manifest?.Repository is not { } repo || repo.Split('/') is not [var owner, var name] ||
            string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(name) || manifest.Cases is not { Length: > 0 } cases ||
            cases.Any(item => item is null || item.Pr <= 0 || item.Expected is null) ||
            cases.Select(item => item.Pr).Distinct().Count() != cases.Length)
        {
            throw new InvalidDataException("Supply a repository and distinct positive PR numbers, each with an expected array.");
        }

        var labels = new Dictionary<int, ReviewDiscussionReference[]>();
        foreach (var item in cases)
        {
            var references = item.Expected.Select(ReviewDiscussionReference.Parse).ToArray();
            if (references.Any(reference => reference is null || reference.Number == item.Pr ||
                    !reference.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException($"PR #{item.Pr} has an invalid expected discussion URL.");
            }

            var canonical = references.Select(reference => reference! with { Repo = repo }).Distinct().ToArray();
            if (canonical.Length != references.Length)
            {
                throw new InvalidDataException($"PR #{item.Pr} has duplicate expected discussion URLs.");
            }

            labels.Add(item.Pr, canonical);
        }

        var expected = labels.Values.SelectMany(references => references).Distinct().ToArray();
        var required = cases.Select(item => item.Pr).Concat(expected.Select(source => source.Number)).Distinct().ToArray();
        var preparationPrs = manifest.Corpus ?? required;
        if (preparationPrs.Any(pr => pr <= 0) || preparationPrs.Distinct().Count() != preparationPrs.Length ||
            required.Except(preparationPrs).Any())
        {
            throw new InvalidDataException("The corpus must contain distinct positive PR numbers, including every target and labelled source PR.");
        }

        var search = new SearchRepository(dataSource);
        var decisions = new VerifiedDecisionRepository(dataSource);
        if (prepare)
        {
            await DbMigrations.ApplyAsync(dataSource, cancellationToken);
            var source = new GitHubPullRequestSource(token, message => progress.WriteLine(message));
            var index = new IndexRepository(dataSource);
            foreach (var pr in preparationPrs)
            {
                if (await search.GetPullRequestAsync(repo, pr, cancellationToken) is not null &&
                    await FindMissingSourceAsync(decisions, expected.Where(item => item.Number == pr), cancellationToken) is null)
                {
                    continue;
                }

                await progress.WriteLineAsync($"Indexing {repo}#{pr}");
                var pullRequest = await source.GetPublicPullRequestAsync(owner, name, pr, cancellationToken)
                    ?? throw new InvalidDataException($"Could not read public pull request {repo}#{pr}.");
                await index.UpsertAsync(pullRequest, cancellationToken);
            }
        }

        foreach (var pr in preparationPrs)
        {
            if (await search.GetPullRequestAsync(repo, pr, cancellationToken) is null)
            {
                throw new InvalidDataException($"The benchmark index is missing {repo}#{pr}. Run the same benchmark with --prepare.");
            }
        }

        if (await FindMissingSourceAsync(decisions, expected, cancellationToken) is { } missing)
        {
            throw new InvalidDataException($"Labelled discussion is missing from the index. Check {missing.Url} and run with --prepare.");
        }

        if (prepare)
        {
            await progress.WriteLineAsync($"Prepared {preparationPrs.Length} public PRs for {repo}.");
            return;
        }

        var client = new GitHubClient(new ProductHeaderValue("review-memory-benchmark"));
        if (!string.IsNullOrWhiteSpace(token))
        {
            client.Credentials = new Credentials(token);
        }

        var history = new PublicPullRequestHistory(client);
        var results = new List<CaseResult>();
        foreach (var item in cases)
        {
            await progress.WriteLineAsync($"Evaluating {repo}#{item.Pr} ({results.Count + 1}/{cases.Length})");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            var timer = Stopwatch.StartNew();
            PublicPullRequestContext? live;
            try
            {
                live = await history.FindAsync(owner, name, item.Pr, timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"GitHub lookup timed out for {repo}#{item.Pr}.");
            }

            if (live is null || !live.Repository.Equals(repo, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Could not read public pull request {repo}#{item.Pr}.");
            }

            var expectedLinks = labels[item.Pr].Select(reference => reference.Url).ToArray();
            var liveResult = Score(expectedLinks, live.Discussions.Select(hit => hit.Url), timer.ElapsedMilliseconds);
            timer.Restart();
            var indexed = await search.ContextForPullRequestAsync(repo, item.Pr,
                new SearchQuery("", Limit: Limit) { Before = live.OpenedAt, CandidatePullRequests = preparationPrs }, cancellationToken);
            var indexResult = Score(expectedLinks, indexed.Select(hit => hit.Url), timer.ElapsedMilliseconds);
            results.Add(new CaseResult(item.Pr, live.OpenedAt, expectedLinks, item.Note, liveResult, indexResult));
        }

        await output.WriteLineAsync(JsonSerializer.Serialize(new
        {
            repository = repo,
            methodology = "Live uses current GitHub PR data. Indexed uses the last indexed target snapshot " +
                "and excludes verified decisions. Edits since indexing can affect the score comparison.",
            limit = Limit,
            indexedCorpusSize = preparationPrs.Length,
            cases = results.Count,
            labelledPositiveCases = results.Count(result => result.Expected.Length > 0),
            live = Summarize(results, result => result.Live),
            indexed = Summarize(results, result => result.Indexed),
            results,
        }, JsonOptions));
    }

    private static async Task<ReviewDiscussionReference?> FindMissingSourceAsync(VerifiedDecisionRepository decisions,
        IEnumerable<ReviewDiscussionReference> expected, CancellationToken cancellationToken)
    {
        foreach (var item in expected)
        {
            if (!await decisions.IsSourceIndexedAsync(item, cancellationToken))
            {
                return item;
            }
        }

        return null;
    }

    private static Ranking Score(string[] expected, IEnumerable<string> results, long milliseconds)
    {
        var links = results.Take(Limit).ToArray();
        return new Ranking(links, links.Intersect(expected, StringComparer.OrdinalIgnoreCase).ToArray(), milliseconds);
    }

    private static Summary Summarize(List<CaseResult> cases, Func<CaseResult, Ranking> select)
    {
        var positives = cases.Where(result => result.Expected.Length > 0).ToArray();
        return new Summary(positives.Count(result => select(result).Matches.Length > 0),
            positives.Sum(result => select(result).Matches.Length), positives.Sum(result => result.Expected.Length),
            cases.Count(result => result.Expected.Length == 0 && select(result).Links.Length > 0),
            cases.Average(result => select(result).Milliseconds));
    }

    private sealed record Manifest(string Repository, PilotCase[] Cases, int[]? Corpus = null);
    private sealed record PilotCase(int Pr, string[] Expected, string? Note = null);
    private sealed record Ranking(string[] Links, string[] Matches, long Milliseconds);
    private sealed record CaseResult(int Pr, DateTimeOffset HistoryBefore, string[] Expected, string? Note, Ranking Live, Ranking Indexed);
    private sealed record Summary(int PositiveCasesWithMatch, int ExpectedLinksFound, int ExpectedLinksTotal,
        int UnlabelledCasesWithSuggestions, double MeanMilliseconds);
}
