# FinX — Codex Guidance

Read `docs/architecture.md` and the active milestone specification before changing code.

- Use C# and Blazor WebAssembly for interactive UI, PDF shredders, and financial business logic.
- Azure Functions are a **thin, authenticated CRUD and batch-persistence API**. Never expose arbitrary SQL or database credentials to the browser.
- Enforce authorization, integrity and concurrency on the server even if the client validates too.
- Keep institution-specific statement parsers behind a shared shredder interface.
- Preserve transaction provenance through the source statement and financial institution.
- Reject malformed, unknown, ambiguous, or duplicate PDF imports safely; avoid partial database commits.
- Use synthetic or redacted test data only. Never commit real statements, account numbers, secrets or transaction exports.
- Keep changes incremental and focused on the active milestone. Update specs when design decisions evolve.
- Treat choices explicitly marked provisional as subject to revision.

Current milestone: `docs/milestone-01-hello-world.md`. Avoid adding categories, reporting, budgets or projections yet.
