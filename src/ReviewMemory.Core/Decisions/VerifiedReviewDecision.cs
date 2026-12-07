namespace ReviewMemory.Core.Decisions;

public sealed record VerifiedReviewDecision(long Id, string Scope, string Decision, string Rationale,
    string AppliesWhen, string RecordedBy, DateTimeOffset RecordedAt);

public sealed record ReviewDiscussionReference(string Repo, int Number, PullRequestDiscussionSource? Source, long Id)
{
    public string Url => $"https://github.com/{Repo}/pull/{Number}{FragmentPrefix(Source)}{Id}";

    public static ReviewDiscussionReference? Parse(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Host != "github.com" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            uri.AbsolutePath.Trim('/').Split('/') is not [var owner, var name, "pull", var pr] ||
            !int.TryParse(pr, out var number) || number <= 0)
        {
            return null;
        }

        var source = uri.Fragment switch
        {
            var fragment when fragment.StartsWith("#pullrequestreview-", StringComparison.Ordinal) => PullRequestDiscussionSource.ReviewSummary,
            var fragment when fragment.StartsWith("#issuecomment-", StringComparison.Ordinal) => PullRequestDiscussionSource.ClosingComment,
            _ => (PullRequestDiscussionSource?)null,
        };
        var prefix = FragmentPrefix(source);
        return uri.Fragment.StartsWith(prefix, StringComparison.Ordinal) &&
               long.TryParse(uri.Fragment.AsSpan(prefix.Length), out var id) && id > 0
            ? new ReviewDiscussionReference($"{owner}/{name}", number, source, id)
            : null;
    }

    private static string FragmentPrefix(PullRequestDiscussionSource? source) => source switch
    {
        PullRequestDiscussionSource.ReviewSummary => "#pullrequestreview-",
        PullRequestDiscussionSource.ClosingComment => "#issuecomment-",
        _ => "#discussion_r",
    };
}
