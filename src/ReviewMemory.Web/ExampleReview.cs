using ReviewMemory.Core.Decisions;
using ReviewMemory.Core.Reporting;

namespace ReviewMemory.Web;

internal static class ExampleReview
{
    public const string Repository = "Steve-XYZ/review-memory";
    public const int Number = 14;
    public const string Title = "Add English review workflow and installable ZIP";

    private const int HistoricalPullRequest = 11;
    private const string HistoricalTitle = "Add the guided review skill";
    private static readonly DateTimeOffset ReviewDate = new(2026, 8, 24, 22, 51, 51, TimeSpan.Zero);

    public static IReadOnlyList<SearchHit> Discussions { get; } =
    [
        new(3848110974, Repository, HistoricalPullRequest, HistoricalTitle, "skills/review-memory/SKILL.md", 40,
            "Explain how to handle a partially accepted finding. The skill also relies on a confidence field the tools do not return.",
            DecisionOutcome.PartiallyAccepted, null, .66, ReviewDate)
        {
            VerifiedDecision = new VerifiedReviewDecision(0, "skills/review-memory",
                "Check which part of a partially accepted finding was addressed.",
                "One accepted part of a discussion can leave a separate concern open.",
                "The original discussion identifies which part of a finding the change addressed.", "", ReviewDate),
        },
        new(3848110976, Repository, HistoricalPullRequest, HistoricalTitle, "skills/review-memory/SKILL.md", null,
            "If the PR is missing from the index, continue the review when the CLI is unavailable or indexing fails.",
            DecisionOutcome.Accepted, null, .66, ReviewDate),
        new(3848110971, Repository, HistoricalPullRequest, HistoricalTitle, "README.md", null,
            "Show OpenCode users which directory the skill belongs in and give them a copy command they can run.",
            DecisionOutcome.Unknown, null, .66, ReviewDate),
    ];
}
