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
- Keep changes incremental and focused on the active milestone.
- Update specifications when architectural decisions or requirements change.
- Build and run relevant tests before declaring work complete. Explicitly report anything that could not be verified.
- Keep `README.md` concise. It should describe FinX, its major components, current status, and basic build/run instructions.
- Update the README Status section only when a meaningful capability has been implemented or its verification status changes. Clearly distinguish implemented, verified, and planned functionality.
- Include relevant README updates in the same commit as the corresponding code changes.
- Place detailed setup instructions, troubleshooting notes, and temporary experiment documentation in appropriate files under `docs/`, not in the README.
- Update docs/architecture.md only when an architectural decision or principle changes, not merely to describe implementation progress or temporary experiments.
- When completing work associated with an active milestone, update its acceptance criteria to reflect verified progress. Never mark an item complete without sufficient verification.

## Current Milestone

Current milestone: `docs/milestone-01-hello-world.md`. Avoid adding categories, reporting, budgets or projections yet.
