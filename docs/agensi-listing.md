# Agensi listing — ReviewMemory standalone

Status: proposed free listing, not yet submitted or approved.

Name: ReviewMemory — History-aware code review
Category: Code Quality & Review
Price: Free
Summary: Give code reviewers and coding agents relevant context from earlier GitHub PR discussions, without a custom server or database.

Description:
ReviewMemory guides your agent through an independent code review, searches authorized GitHub history for related decisions, and checks the original rationale against the current change. It helps surface recurring defects and avoid reopening discussions whose conclusions still apply.

What it does:
- Reviews the current PR or local diff before consulting history.
- Finds related PR reviews and discussion threads in the same repository.
- Checks historical decisions against current code and links the original evidence.
- Discloses any finding omitted because of an applicable prior decision.
- Completes a normal review when historical access is unavailable.

Requires: an agent that can read the current diff and code; an existing authorized GitHub connection or authenticated GitHub CLI for automatic history retrieval.
Needs access to: GitHub (read-only).
Limitations: Early access. Search can miss relevant precedent. History is evidence, not a correctness guarantee. The standalone edition does not build a persistent index or automatically learn from reviews. No external paid tools, extra account, server, database or API key required by the skill itself.
Data handling: Reads authorized repository code and PR discussions using the agent's existing tools. Results enter the agent's context; provider data policies apply. Does not post reviews or modify code without a separate request.
Support: Report feedback through the marketplace.
Example input: Review OWNER/REPO PR #123 for correctness, using previous review discussions where applicable.
Example output (illustrative, not a real review): High — retrying a callback may create duplicate records. Earlier PR #101 discussed the same invariant; check the current transaction and regression tests. Memory status: one applicable precedent, no suppressed findings.

Package: out/skills/review-memory-standalone.zip
License: Apache-2.0. No donation/checkout links in the listing. No payment or external tools.
