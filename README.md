# FinX

My Financial Swiss Army Knife

FinX is a personal financial data import, management and analysis application. The long-term aim is to replace repetitive manual entry into an Excel financial-planning workbook with PDF imports, normalized transaction storage and custom financial calculations.

## Architecture (provisional)

- **Client:** Blazor WebAssembly running in Mac, Windows and iPhone browsers, with financial logic on the client.
- **Hosting:** Azure Static Web Apps.
- **API:** Azure Functions restricted to authenticated CRUD and batch persistence plus security and integrity checks.
- **Database:** Azure SQL Database.
- **PDF processing:** Institution-specific statement **shredders**, selected by detecting statement format.
- **Development:** GitHub version control, ChatGPT planning and Codex implementation.

See [Architecture](docs/architecture.md) and [Milestone 1 — FinX Hello World](docs/milestone-01-hello-world.md). Coding guidance is in [AGENTS.md](AGENTS.md).

## Status

Milestone 1 specified; implementation not yet started.

## Financial data safety

Use synthetic or carefully redacted fixtures. Do **not** commit real financial statements, account numbers, API keys, connection strings or production transaction data. This repository may be publicly visible.
