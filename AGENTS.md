# FinX — Codex Guidance

Security and data integrity take precedence over architectural preferences, which take precedence over implementation convenience. If instructions conflict, identify the conflict rather than silently choosing one.

## Non-Negotiable Constraints

- Never expose arbitrary SQL or database credentials to the browser.
- Enforce authorization, integrity and concurrency on the server even if the client validates too.
- Preserve transaction provenance through the source statement and financial institution.
- Reject malformed, unknown, ambiguous, or duplicate PDF imports safely; avoid partial database commits.
- Use synthetic or redacted test data only. Never commit real statements, account numbers, secrets or transaction exports.

## Architectural Principles

- Use C# and Blazor WebAssembly for interactive UI, PDF shredders, and financial business logic.
- Azure Functions are a **thin, authenticated CRUD and batch-persistence API**.
- Keep institution-specific statement parsers behind a shared shredder interface.
- Treat choices explicitly marked provisional as subject to revision.

## Development Practices

- Read `docs/architecture.md` and the active milestone specification before changing code.
- Keep changes incremental and focused on the active milestone. Update specs when design decisions evolve.
- Whenever a change materially advances a milestone or changes the project's build or execution instructions, update the README Status section as part of the same commit.
- Ensure that status statements reflect verified implementation, not planned work.

## Current Milestone

Current milestone: `docs/milestone-01-hello-world.md`. Avoid adding categories, reporting, budgets or projections yet.
