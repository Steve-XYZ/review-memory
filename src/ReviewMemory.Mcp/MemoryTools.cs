using Microsoft.Extensions.AI;
using ModelContextProtocol.Server;

namespace ReviewMemory.Mcp;

/// <summary>
/// Registers queries over indexed review data. Populate the index with the CLI.
/// </summary>
public static class MemoryTools
{
    public static McpServerPrimitiveCollection<McpServerTool> CreateCollection(MemoryService service) =>
    [
        McpServerTool.Create(service.SearchAsync, new McpServerToolCreateOptions
        {
            Name = "search",
            Title = "Search review history",
            Description = """
                Search indexed review discussions by text and/or paths. query is required;
                use an empty string for path-only search. files is an optional array of
                repository-relative paths. repo is optional in the schema, but include
                owner/name when reviewing one repository. limit defaults to 10.
                Returns the same JSON array as the CLI search command with --format json:
                threadId, repo, number, prTitle, path, line, finding, outcome, reason, score,
                createdAt, url, and source for PR review summaries or closing comments.
                An active verifiedDecision may include a saved decision and its scope and conditions.
                Results can include the target PR's own discussions and
                discussions on other files in PRs that touched the supplied paths.
                """,
            ReadOnly = true,
            Idempotent = true,
            Destructive = false,
        }),
        McpServerTool.Create(service.ContextAsync, new McpServerToolCreateOptions
        {
            Name = "context",
            Title = "Find review context for a PR",
            Description = """
                Retrieve relevant indexed discussions from the same repository, excluding
                the target PR's own discussions. repo (owner/name) and pr (number) are required;
                limit defaults to 10. The target PR must already be indexed with the CLI.
                Uses stored PR data; does not fetch the live diff or apply a date cutoff.
                Returns the same JSON array as the CLI context command with --format json.
                An active verifiedDecision may include a saved decision for a changed file or its directory.
                """,
            ReadOnly = true,
            Idempotent = true,
            Destructive = false,
        }),
    ];
}
