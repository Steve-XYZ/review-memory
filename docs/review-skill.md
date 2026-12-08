# Use the ReviewMemory review skill

The skill tells a coding agent how to review a change, consult earlier review
discussions, and explain which precedents affected its findings. It is an early
prototype. Its usefulness in day-to-day reviews still needs real-world validation.

The package contains instructions, a tool reference, and optional Codex display
metadata. It does not contain the CLI, MCP server, database, or indexed history.

## Start without a server

Copy `skills/review-memory-standalone` into your agent’s skill directory (the same parent directories listed below), or load the standalone ZIP. Ask for a review of a real PR using the `review-memory-standalone` skill. It requires the current diff/code and uses only existing authorized GitHub access or supplied review discussions. It does not require a separate database, MCP server, account, or token. It cannot query stored verified decisions or provide a persistent index. If history is unavailable, it completes a normal review and reports the limitation.

## Prepare the server and index (indexed edition)

Follow the [README quick start](../README.md#quick-start) to build ReviewMemory,
start PostgreSQL, and index a repository you can access. Then configure the MCP
server in your agent using the [MCP setup](../README.md#use-with-an-mcp-client).
The CLI and MCP server must use the same database.

Use a PR with inline review discussions for your first check. `--last 50` selects
the 50 most recently updated PRs; increase the selection if your target is older.
From the ReviewMemory checkout, verify that the target is indexed:

```sh
dotnet run --no-build --project src/ReviewMemory.Cli -- context owner/repo --pr 123 --limit 5 --format json
```

Replace `owner/repo` and `123` with your target. A JSON array confirms the query
worked. `[]` is a valid response but provides no evidence that useful precedent was
found. Inspect a returned source link when results are present.

The agent needs access to the current diff and surrounding code as well as memory.
Indexing requires GitHub access; querying an existing index does not require a
GitHub token in the MCP configuration. Data returned to the agent is processed
according to that agent's provider and settings.

## Install the skill

Copy the entire `skills/review-memory` folder from this checkout, or extract the
`review-memory` folder from the package ZIP. Keep `SKILL.md`, `references/`, and
`agents/` together. Install it in the repository you want to review, which may be
different from the ReviewMemory source checkout.

| Client | Project skill directory | Invoke in the agent prompt |
| --- | --- | --- |
| Claude Code | `.claude/skills/review-memory/` | `/review-memory` |
| OpenCode V2 | `.opencode/skills/review-memory/` | `@review-memory` |
| Codex CLI | `.agents/skills/review-memory/` | `$review-memory` |

For example, from the ReviewMemory checkout, install a new Claude Code copy:

```sh
mkdir -p /path/to/target-repo/.claude/skills
cp -R skills/review-memory /path/to/target-repo/.claude/skills/review-memory
```

Use the corresponding parent directory from the table for another client. The
destination must not already contain a `review-memory` folder for this copy
command; when upgrading, replace the previous folder instead of nesting a new
copy inside it. Confirm that the final path ends in `review-memory/SKILL.md`.

For a personal installation, the supported parent directories are
`~/.claude/skills`, `~/.config/opencode/skills`, and `~/.agents/skills`, respectively.
OpenCode also discovers Claude and Codex skill directories, so avoid duplicate
copies of the same skill.

These instructions cover local CLI clients. A ZIP upload to a marketplace does not
configure a local MCP server or install the skill into every agent automatically.
See the official [Claude Code](https://code.claude.com/docs/en/skills),
[OpenCode](https://opencode.ai/docs/skills), and
[Codex](https://learn.chatgpt.com/docs/build-skills#where-codex-loads-local-skills)
documentation if discovery differs in your client.

## Run a first review

In Claude Code, start with:

```text
/review-memory Review owner/repo PR #123 against its description and current diff.
Use prior discussions where they apply. Report findings here.
```

Use `@review-memory` in OpenCode V2 or `$review-memory` in Codex CLI for the same
request. For a local diff with no PR:

```text
Use review-memory to review the current diff against main in owner/repo.
The change makes callbacks retryable. Report findings here.
```

Check that the agent:

- Reads the current change before consulting memory.
- Uses `context` for a known PR, or repository-scoped `search` for a local diff.
- Checks the source discussion before suppressing a finding because it was rejected.
- Reports useful source links, or says that no applicable precedent was found.
- Completes an ordinary review with a limitation note if memory is unavailable.

The skill does not publish a GitHub review or change code by itself. Those actions
depend on your request and the agent's available tools.

## Troubleshooting

| Symptom | Next step |
| --- | --- |
| Skill is missing | Check the directory and exact `SKILL.md` filename, then the client's skill list. In Claude Code, `/reload-skills` refreshes discovery. |
| Skill loads but no ReviewMemory tools appear | Configure and start the MCP server. Installing the skill alone does not add it. |
| `pr_not_indexed` | Index the repository into the server's database and ensure the selected recent-PR set contains the target. |
| `database_unreachable` | Check that PostgreSQL is running and that the MCP connection uses the correct host and port. Local Compose uses port `5433`. |
| Search returns no useful history | Check repository scope, indexed coverage, and changed paths. An empty result does not establish that no previous discussion exists. |
| An old rejection conflicts with a current defect | Check the original rationale and current code. The inferred label must not hide a defect when the rationale no longer applies. |

## Build a distributable ZIP

Run from the ReviewMemory checkout with Python 3.10 or newer:

```sh
python3 scripts/package_skill.py
```

This creates two archives: `out/skills/review-memory.zip` (indexed edition) and `out/skills/review-memory-standalone.zip` (standalone edition). Each includes a single skill folder with `SKILL.md`, `LICENSE`, and `NOTICE`. The indexed edition also contains `references/tools.md` and `agents/openai.yaml`. The allowlists exclude application code, configuration, tokens, and indexed history.

CI builds both ZIPs and uploads `review-memory-skill` and `review-memory-standalone-skill` artifacts. Download the appropriate artifact from the workflow run and extract the inner ZIP. GitHub's artifact download is a wrapper around the package.
You can always rebuild the package from the corresponding source commit.

The ZIP follows [Agensi's documented single-skill layout](https://www.agensi.io/docs/packaging):
exactly one `SKILL.md`, with supporting text files. This does not establish
marketplace approval or compatibility with a buyer's configured agent. Only the standalone edition is intended for Agensi: it does not depend on a custom MCP server. See [the prepared listing](agensi-listing.md).
