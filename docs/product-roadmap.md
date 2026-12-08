# Product roadmap: verified engineering memory

Date: 2026-12-07. Proposed milestones, not shipped capabilities.

## Product thesis

Make repository-specific engineering knowledge portable across coding agents, human reviewers and CI. Reduce repeated mistakes without hiding real defects. Avoid competing as another generic review bot or agent memory service.

## Launch (0.1)

- Free standalone skill with direct authorized GitHub retrieval and graceful fallback.
- Preserve the indexed CLI/MCP edition. Package both with their license and attribution.
- Simplify setup; test release binaries and local storage options before adding SQLite as a default.
- Publish honest demo and documented limitations, collect feedback from opt-in public pilots.

## Verified learning (0.2)

- Ingest incrementally with pagination, stable source IDs and synchronization checkpoints.
- Extract candidate lessons from review outcomes and fixes; distinguish raw evidence, inference and approved decision. Never promote a bot assertion automatically.
- Add approval, provenance (source URL, commit, author, timestamp), applicability predicates, supersession, contradiction and stale-decision detection.
- Compare lexical/path ranking against hybrid semantic retrieval on held-out cases before adding infrastructure.

## Preventive engineering (0.3)

- Retrieve relevant approved constraints before implementation and at review time.
- Propose regression tests, architecture checks and static rules; require maintainer approval to enforce.
- Export decisions in a versioned portable format; preserve source and scope. Keep private memory local unless explicitly authorized.
- Test permission failures, poisoned review text, stale decisions and cross-repository leakage.

## Team-ready (1.0)

Repository-level ACLs, reliable synchronization, audit history, optional multi-repository memory and deletion/export. Only pursue hosted services after repeated adoption of the free product. Keep the core OSS; optional sponsorship is separate.

## Evaluation gate

Use chronological public PR tasks and synthetic regressions with held-out labels and strict as-of cutoffs. Compare (A) no memory, (B) repository instructions, (C) standalone GitHub history, (D) indexed ReviewMemory, and (E) verified decisions plus checks. Hold model, harness, task, tool permissions and token budget fixed; randomize order and repeat. Measure defect recall/precision, repeated defects, harmful suppressions, retrieval recall@5, latency, tokens, setup time and reviewer acceptance. Include outdated and conflicting precedent. Publish manifests, prompts, scoring, raw outcomes and negative results; do not treat retrieval recall as proof of better reviews. Initial targets are 30% fewer repeated defects, 25% fewer irrelevant findings without lower true-defect recall, 100% provenance for verified decisions, and under five-minute installation. These are hypotheses, not results.
