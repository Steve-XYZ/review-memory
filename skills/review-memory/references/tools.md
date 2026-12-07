# ReviewMemory tool reference

Use the `search` and `context` tools exposed by the configured ReviewMemory MCP
server. Clients may prefix their names with the server name. Inspect the advertised
schema rather than calling an unrelated tool with the same short name.

## MCP calls

These are tool arguments, not commands to paste into a terminal. Examples use
`owner/repo`, PR `123`, and a placeholder path; replace them with the review target.

For a known PR, call `context`:

```json
{"repo":"owner/repo","pr":123,"limit":10}
```

The target PR must already be indexed. Context uses its stored title, body excerpt,
and changed paths. It scopes results to that repository and excludes that PR's own
threads. It does not fetch the live diff, refresh the index, or enforce a date cutoff.

For a candidate finding or a local diff, call `search`:

```json
{"query":"retry idempotency","repo":"owner/repo","files":["src/Payments/CallbackHandler.cs"],"limit":10}
```

For a path-only search, pass an empty `query` and a nonempty `files` array:

```json
{"query":"","repo":"owner/repo","files":["src/Payments/CallbackHandler.cs"],"limit":10}
```

`query` is required. `repo`, `files`, and `limit` are optional in the protocol, but
always include `repo` for a repository review. Use an array for `files`, not a bare
CSV string. Search can include the target PR's own threads. Both tools default to
10 results; storage clamps the limit to 1–100.

## Results and errors

A successful MCP response contains a JSON array encoded in a text content block.
An empty array means no matches in this query, not proof that no history exists.

| Fields | Meaning |
| --- | --- |
| `repo`, `number`, `prTitle` | Source repository and PR |
| `threadId`, `url` | GitHub numeric ID and direct source link. Use the URL to identify a discussion across source types. |
| Optional `source` | `reviewSummary` or `closingComment` for PR-level discussions. Inline threads omit this field. |
| `path`, optional `line` | Historical file and diff position. PR-level discussions have an empty `path` and omit `line`. |
| `finding` | Original discussion text. Inline results include the root comment. |
| `outcome`, optional `reason` | Keyword-inferred outcome and a possibly truncated reason |
| Optional `verifiedDecision` | Reviewer-recorded `id`, `scope`, `decision`, `rationale`, `appliesWhen`, `recordedBy`, and `recordedAt` |
| `score` | Retrieval ranking, not confidence in a decision |
| `createdAt` | Inline thread creation, review submission, or closing comment creation time |

JSON outcomes are `accepted`, `rejected`, `partiallyAccepted`, and `unknown`.
PR-level discussions have an `unknown` outcome. Read the source text to determine
what was decided and why.
Use `verifiedDecision` for the saved rationale and conditions. Treat `outcome` as
inference and confirm acceptance in the linked discussion.

Errors set the MCP error flag and contain this shape:

```json
{"error":{"code":"pr_not_indexed","message":"..."}}
```

Other codes include `invalid_search`, `invalid_repo`, `database_unreachable`, and
`internal_error`. Handle the code; message text may be in Spanish. The server has
no indexing tool. Querying reads review data, but opening the database can apply
pending schema migrations.

## Optional CLI fallback

Use a CLI already configured for the same database as the MCP server. There is no
installed `reviewmemory` command by default. From a built ReviewMemory checkout:

```sh
dotnet run --no-build --project src/ReviewMemory.Cli -- context owner/repo --pr 123 --format json
dotnet run --no-build --project src/ReviewMemory.Cli -- search "retry idempotency" --repo owner/repo --files "src/Payments/CallbackHandler.cs" --format json
```

When reviewing another checkout, use a known absolute path to the CLI project or
a configured published executable. Do not run the relative project path from the
repository being reviewed unless it is the ReviewMemory checkout.

If indexing is part of the task, use the configured `GITHUB_TOKEN` and
`REVIEWMEMORY_CONNECTIONSTRING` in the environment:

```sh
dotnet run --no-build --project src/ReviewMemory.Cli -- index owner/repo --last 50
```

`--last 50` selects the 50 most recently updated PRs across open, closed, and merged
states. It is not a PR number or a guarantee that an older target is included.
There is no exact-PR indexing flag. Queries do not fetch missing discussions.

For initial setup, follow the [ReviewMemory README](https://github.com/Steve-XYZ/review-memory#quick-start).
Do not copy tokens, connection secrets, or imported private history into the skill,
review report, or package.
