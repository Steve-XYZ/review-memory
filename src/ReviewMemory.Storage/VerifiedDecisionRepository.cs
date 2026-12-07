using Npgsql;
using ReviewMemory.Core;
using ReviewMemory.Core.Decisions;

namespace ReviewMemory.Storage;

public sealed record SavedReviewDecision(VerifiedReviewDecision Decision, string SourceUrl,
    DateTimeOffset? SupersededAt, string? SupersededReason);

public sealed class VerifiedDecisionRepository(NpgsqlDataSource dataSource)
{
    private const string MatchingSources = """
        SELECT pr_repo AS repo FROM review_threads
        WHERE @source = 'ReviewThread' AND id = @source_id AND pr_number = @pr_number
        UNION ALL
        SELECT pr_repo FROM pr_discussions
        WHERE source = @source AND id = @source_id AND pr_number = @pr_number
        """;

    public async Task<bool> IsSourceIndexedAsync(ReviewDiscussionReference source, CancellationToken cancellationToken = default)
    {
        const string sql = $$"""
            SELECT EXISTS (SELECT 1 FROM ({{MatchingSources}}) AS sources WHERE repo = @repo)
            """;
        await using var command = dataSource.CreateCommand(sql);
        AddSourceParameters(command, source);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    public async Task<long?> SaveAsync(ReviewDiscussionReference source, string scope, string decision,
        string rationale, string appliesWhen, string recordedBy, CancellationToken cancellationToken = default)
    {
        const string sql = $$"""
            WITH sources AS ({{MatchingSources}})
            INSERT INTO verified_review_decisions
                (repo, pr_number, source, source_id, scope, decision, rationale, applies_when, recorded_by)
            SELECT repo, @pr_number, @source, @source_id, @scope, @decision, @rationale, @applies_when, @recorded_by
            FROM sources WHERE lower(repo) = lower(@repo)
            ORDER BY repo = @repo DESC, repo LIMIT 1
            RETURNING id
            """;
        await using var command = dataSource.CreateCommand(sql);
        AddSourceParameters(command, source);
        command.Parameters.AddWithValue("scope", scope);
        command.Parameters.AddWithValue("decision", decision);
        command.Parameters.AddWithValue("rationale", rationale);
        command.Parameters.AddWithValue("applies_when", appliesWhen);
        command.Parameters.AddWithValue("recorded_by", recordedBy);
        return (long?)await command.ExecuteScalarAsync(cancellationToken);
    }

    private static void AddSourceParameters(NpgsqlCommand command, ReviewDiscussionReference source)
    {
        command.Parameters.AddWithValue("repo", source.Repo);
        command.Parameters.AddWithValue("pr_number", source.Number);
        command.Parameters.AddWithValue("source", source.Source?.ToString() ?? "ReviewThread");
        command.Parameters.AddWithValue("source_id", source.Id);
    }

    public async Task<bool> SupersedeAsync(string repo, long id, string reason, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE verified_review_decisions SET superseded_at = now(), superseded_reason = @reason
            WHERE id = @id AND lower(repo) = lower(@repo) AND superseded_at IS NULL
            """;
        await using var command = dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("repo", repo);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("reason", reason);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task<IReadOnlyList<SavedReviewDecision>> ListAsync(string repo, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT id, scope, decision, rationale, applies_when, recorded_by, recorded_at,
                   repo, pr_number, source, source_id, superseded_at, superseded_reason
            FROM verified_review_decisions WHERE lower(repo) = lower(@repo)
            ORDER BY superseded_at NULLS FIRST, id DESC
            """;
        await using var command = dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("repo", repo);
        var decisions = new List<SavedReviewDecision>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var source = Enum.TryParse<PullRequestDiscussionSource>(reader.GetString(9), out var kind)
                ? kind : (PullRequestDiscussionSource?)null;
            var link = new ReviewDiscussionReference(reader.GetString(7), reader.GetInt32(8), source, reader.GetInt64(10));
            decisions.Add(new SavedReviewDecision(ReadDecision(reader, 0), link.Url,
                reader.IsDBNull(11) ? null : reader.GetFieldValue<DateTimeOffset>(11),
                reader.IsDBNull(12) ? null : reader.GetString(12)));
        }

        return decisions;
    }

    internal static VerifiedReviewDecision ReadDecision(NpgsqlDataReader reader, int offset) => new(
        reader.GetInt64(offset), reader.GetString(offset + 1), reader.GetString(offset + 2), reader.GetString(offset + 3),
        reader.GetString(offset + 4), reader.GetString(offset + 5), reader.GetFieldValue<DateTimeOffset>(offset + 6));
}
