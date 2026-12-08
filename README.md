# ReviewMemory

ReviewMemory retrieves past GitHub pull request review discussions so people and
coding agents can consult repository history during code review.

It indexes pull requests, changed files, inline review threads, submitted review
summaries, and closing comments in PostgreSQL.
Use the CLI or the stdio MCP server to search that history and find context for an
indexed PR. Results include the original text, its source link and ranking score,
plus a file location and inferred outcome where applicable. The browser preview
shows related discussions for a GitHub PR URL.

**Status: early prototype.** The implementation has automated tests, but its value
in day-to-day reviews has not been validated. This README describes the current
implementation. The specifications and some runtime messages still contain
Spanish text.

## Start with the standalone skill

The [standalone skill](skills/review-memory-standalone/SKILL.md) uses the agent’s existing authorized GitHub tools or CLI to consult relevant review history. It needs no custom server or database. It does not persist or index decisions. Use it to try the workflow before setting up the indexed edition below.

Build both skill ZIPs with `python3 scripts/package_skill.py`. See the [installation guide](docs/review-skill.md) and [product roadmap](docs/product-roadmap.md).

## What it does

- Indexes recently updated GitHub PRs and their review discussions.
- Searches indexed discussions by text and changed file paths.
- Retrieves context from other indexed PRs in the same repository.
- Ranks results using PostgreSQL full-text search, file overlap, and recency.
- Exposes the same result format through the CLI and MCP tools.

ReviewMemory reads GitHub data and stores an index in your database. It does not
post reviews, approve PRs, or modify the repositories it indexes. Historical
discussions provide evidence to inspect; they do not establish that the current
code is correct.

## Try the browser preview

From the repository root with the .NET 10 SDK:

```sh
dotnet run --project src/ReviewMemory.Web -- --urls http://localhost:5187
```

Open [localhost:5187](http://localhost:5187) to see a saved example from this
project’s public PR history. Paste a public GitHub PR URL to look up related
discussions without setting up a GitHub token or a database. Live lookups check
up to four earlier merged PRs with a related title for inline review comments
and review summaries. GitHub's unauthenticated API rate limit applies.

To prefer an existing CLI index for one public repository, start the web app with
these settings. Use the exact `owner/repo` spelling in the index.

```sh
REVIEWMEMORY_WEB_REPOSITORY='owner/repo' \
REVIEWMEMORY_CONNECTIONSTRING='Host=localhost;Port=5433;Database=reviewmemory;Username=reviewmemory;Password=reviewmemory' \
  dotnet run --project src/ReviewMemory.Web -- --urls http://localhost:5187
```

The preview returns up to five discussions. The database path only reads the
existing index. It falls back to a live lookup when the requested PR is absent
or the database is unavailable. Use an index of public review history because
this preview has no authentication.

## Quick start

Requirements:

- .NET 10 SDK.
- Docker with Docker Compose, or an existing PostgreSQL 17 database.
- Access to the GitHub repository you want to index. Set `GITHUB_TOKEN` in your
  environment before the indexing example, including for public repositories.
  Indexing makes several API requests per PR and can exhaust unauthenticated
  limits. Use a token with read access to the selected repository.

Run these commands from a terminal:

```sh
git clone https://github.com/Steve-XYZ/review-memory.git
cd review-memory
docker compose up -d --wait db
dotnet build
```

Replace `owner/repo` and `123` below with a repository you can access and a PR
number in that repository:

```sh
# Index the 50 most recently updated PRs, including open, closed, and merged PRs.
dotnet run --no-build --project src/ReviewMemory.Cli -- index owner/repo --last 50

# Search the indexed review history.
dotnet run --no-build --project src/ReviewMemory.Cli -- search "retry idempotency" --repo owner/repo

# Get context for an indexed PR, excluding that PR's own discussions.
dotnet run --no-build --project src/ReviewMemory.Cli -- context owner/repo --pr 123 --limit 5 --format json
```

The target PR must be included in the index before `context` can use it. Increase
`--last` and index again if the target was outside the selected set. Re-run
`index` to refresh the history; queries do not fetch new discussions from GitHub.

To search by file paths without a text query:

```sh
dotnet run --no-build --project src/ReviewMemory.Cli -- search "" --repo owner/repo --files "src/Payments/CallbackHandler.cs"
```

`--files` accepts comma-separated paths. Keep `--repo` explicit when searching one
project: omitting it searches across the repositories in the database.

## Evaluate retrieval

The public pilot compares the same live retrieval the browser uses with indexed
context. It reports labelled source links recovered in the top five, the number
of PRs with a match, and lookup latency for both paths. Empty `expected` arrays
mark unlabelled cases. Suggestions in those cases need a reviewer's judgment.

Use a disposable PostgreSQL index and set `GITHUB_TOKEN` for the public GitHub
requests. `--prepare` loads missing PRs from the fixed corpus in the manifest
and checks that every labelled source discussion was indexed.

```sh
dotnet run --project src/ReviewMemory.Cli -- benchmark benchmarks/apache-maka.json --prepare
dotnet run --project src/ReviewMemory.Cli -- benchmark benchmarks/apache-maka.json
```

Each case uses the target's opening time as its history cutoff. The indexed run
conservatively excludes source PRs updated on or after that cutoff and restricts
retrieval to the manifest's corpus. It excludes verified decisions. A manifest
without a corpus uses its target and labelled source PRs. The report scores
source URLs and omits inferred outcomes.

The live run fetches current target data from GitHub. Indexed context uses the
target's title, body, and files from its last indexing. Since `--prepare` can
reuse existing index entries, edits since indexing can affect the score
comparison. An index rebuild and changes on GitHub can change the results, and
the pilot labels can be extended as reviewers verify more links.

## Record a verified decision

After reading the original discussion and confirming its rationale, save the
decision with a repository-relative scope and the condition that makes it apply.
The source discussion must already be in the index.

```sh
dotnet run --project src/ReviewMemory.Cli -- decision save \
  --source 'https://github.com/Steve-XYZ/review-memory/pull/11#discussion_r3848110974' \
  --scope skills/review-memory \
  --decision 'Check which part of a partially accepted finding was addressed.' \
  --applies-when 'The source identifies which part of the finding was addressed.' \
  --rationale 'The remaining concern can still apply to the current diff.' \
  --by 'Reviewer name'
dotnet run --project src/ReviewMemory.Cli -- decision list Steve-XYZ/review-memory
```

To supersede a decision, replace `DECISION_ID` with the number printed by
`decision save` or the ID of the intended decision in `decision list`.

```sh
dotnet run --project src/ReviewMemory.Cli -- decision supersede Steve-XYZ/review-memory DECISION_ID \
  --reason 'The review workflow now evaluates each clause separately.'
```

Indexed `context` prioritizes active decisions whose file or directory scope
matches the target PR. The result keeps the original source link and includes
`verifiedDecision` separately from the inferred `outcome`. A scope match gives
the reviewer a candidate decision. Check its conditions against the current code.
Each discussion can have one active decision. Superseding it keeps the earlier
record in `decision list` and makes it possible to save a replacement.

For a trusted local browser session, set `REVIEWMEMORY_WEB_SHOW_VERIFIED_DECISIONS=true`
alongside the repository and database settings above. Enable this only when all
viewers may read the saved notes, since the preview has no authentication.

## Configuration

| Variable | Purpose |
| --- | --- |
| `GITHUB_TOKEN` | GitHub authentication for indexing; also enables the GraphQL lookup of thread resolution state. |
| `REVIEWMEMORY_CONNECTIONSTRING` | Runtime PostgreSQL connection. Defaults to the local Compose database on port `5433`. |
| `REVIEWMEMORY_TEST_CONNECTIONSTRING` | Separate database connection for integration tests. See [AGENTS.md](AGENTS.md#verification). |

The local runtime connection defaults to:

```text
Host=localhost;Port=5433;Database=reviewmemory;Username=reviewmemory;Password=reviewmemory
```

The bundled database credentials are for local development. CLI options
`--token` and `--connection-string` override the corresponding environment
variables. Schema migrations are applied when the CLI or MCP service opens the
database.

## Use with an MCP client

The stdio MCP server exposes two tools over indexed review data:

| Tool | Parameters | Equivalent CLI operation |
| --- | --- | --- |
| `search` | `query`; optional `repo`, `files`, `limit` | `search --format json` |
| `context` | `repo`, `pr`; optional `limit` | `context --format json` |

Both tools return the same result JSON as the corresponding CLI command.
Failures return structured tool errors. Use the CLI's `index` command to populate
or refresh the data; the MCP server has no indexing tool.

For local development, start the server with:

```sh
dotnet run --project src/ReviewMemory.Mcp
```

For client configuration, publish a self-contained executable:

```sh
dotnet publish src/ReviewMemory.Mcp -c Release -r linux-x64 --self-contained true -o out/mcp
```

Replace `linux-x64` with the runtime identifier for your machine, such as
`osx-arm64` or `win-x64`. The published executable does not need a separately
installed .NET runtime. On Windows, use `ReviewMemory.Mcp.exe` in the paths below.
The database must still be available.

### Claude Code

Add the server to the reviewed project's `.mcp.json`, using an absolute path to
the published executable:

```json
{
  "mcpServers": {
    "reviewmemory": {
      "type": "stdio",
      "command": "/absolute/path/to/review-memory/out/mcp/ReviewMemory.Mcp",
      "env": {
        "REVIEWMEMORY_CONNECTIONSTRING": "Host=localhost;Port=5433;Database=reviewmemory;Username=reviewmemory;Password=reviewmemory"
      }
    }
  }
}
```

### OpenCode V2

Add the local server to `opencode.jsonc` under `mcp.servers`, as described in the
[OpenCode MCP configuration](https://opencode.ai/docs/mcp-servers/):

```json
{
  "mcp": {
    "servers": {
      "reviewmemory": {
        "type": "local",
        "command": ["/absolute/path/to/review-memory/out/mcp/ReviewMemory.Mcp"],
        "environment": {
          "REVIEWMEMORY_CONNECTIONSTRING": "Host=localhost;Port=5433;Database=reviewmemory;Username=reviewmemory;Password=reviewmemory"
        }
      }
    }
  }
}
```

### Codex CLI

Add the server to `~/.codex/config.toml`, using the published executable:

```toml
[mcp_servers.reviewmemory]
command = "/absolute/path/to/review-memory/out/mcp/ReviewMemory.Mcp"
env_vars = ["REVIEWMEMORY_CONNECTIONSTRING"]
```

This forwards an existing `REVIEWMEMORY_CONNECTIONSTRING` from the environment
that launches Codex. Use the same database connection as the indexing CLI. Check
the active connection with `/mcp` in Codex. See the
[Codex MCP documentation](https://learn.chatgpt.com/docs/extend/mcp?surface=cli)
for other configuration options.

## Use the review skill

The [review-memory skill](skills/review-memory/SKILL.md) guides an agent through an
independent review, a search of prior discussions, and a check of each applicable
precedent against the current code. It reports findings suppressed because of
verified prior decisions and continues with a limitation note when memory is
unavailable.

Follow the [installation and first-review guide](docs/review-skill.md) for Claude
Code, OpenCode V2, or Codex CLI. The skill is a separate instruction package; the
ReviewMemory server and populated database are still required for memory queries.

To build the distributable ZIP with Python 3.10 or newer:

```sh
python3 scripts/package_skill.py
```

This builds `out/skills/review-memory.zip` and `out/skills/review-memory-standalone.zip`. CI attaches each to its own artifact. Both contain the applicable license and attribution notice. See the guide for package contents and download steps.

## Current limitations

- Closing comments are selected from PR conversation comments by the person who
  closed the PR within five minutes before or after the close event. Regular
  conversation comments outside that window are excluded.
- Retrieval uses full-text search, file overlap, and recency. Embeddings and
  post-review learning are not implemented.
- Inline thread outcomes (`accepted`, `rejected`, `partiallyAccepted`, `unknown`
  in JSON) come from keyword rules and can be wrong. PR-level discussions retain
  the original text with an `unknown` outcome. Check the original discussion and
  current code before relying on either. GitHub's thread `resolved` state is a
  separate signal.
- `context` excludes the target PR's own discussions, but it does not apply a
  historical date cutoff. Evaluating an old PR requires controlling which later
  discussions are included in the index.
- Results sent to a coding agent become part of that agent's context. A local
  database does not mean the selected agent processes those results locally.

## Development

The solution uses .NET 10, System.CommandLine, Octokit, Npgsql,
ModelContextProtocol, and xUnit.

```sh
dotnet build
dotnet test --no-build
```

Database-backed tests return early if `REVIEWMEMORY_TEST_CONNECTIONSTRING` is
unset. Follow the [verification instructions in AGENTS.md](AGENTS.md#verification)
to run them against a dedicated disposable database.

- [AGENTS.md](AGENTS.md): repository map, commands, and guidance for coding agents.
- [Specification index](docs/specs/README.md): product intent, architecture,
  retrieval, CLI contracts, decision inference, and roadmap.
- [CI workflow](.github/workflows/ci.yml): build and test configuration.

## License

[Apache-2.0](LICENSE). See [NOTICE](NOTICE) for project attribution. Third-party components retain their own licenses.
