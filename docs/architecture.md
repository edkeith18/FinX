# FinX Architecture

**Status:** Provisional — November 27, 2026

## Goals

Build a personal financial management and analysis app that imports financial institution PDF statements, centrally stores data, and eventually provides Excel-like editing and custom financial analysis. Support Mac, Windows and iPhone browsers without a home server or expensive always-on app host. Store project specifications alongside source code in GitHub.

## Stack

```mermaid
flowchart TD
  A["Mac / Windows / iPhone\nBlazor WebAssembly (C#)"]
  S["Azure Static Web Apps\nstatic hosting"]
  F["Azure Functions\nauthenticated CRUD + batch API"]
  Q[("Azure SQL Database")]
  S -->|"Serves Blazor application files to browser"| A
  A <-- "HTTPS / JSON" --> F
  F <-- "authorized parameterized queries" --> Q
```

## Project structure

`FinX.Console` and `FinX.Web` both reference `FinX.Engine`. Engine is a C# library for statement detection, shredding, normalization, and financial rules. Keep it compatible with WebAssembly and independent of both entry points. Console exercises Engine with local files during development. For the explicitly scoped database connectivity experiment, Console connects directly to Azure SQL. This is a temporary development exception; the future Blazor browser workflow calls Azure Functions for persistence and never connects directly to SQL.

## Responsibilities

| Layer | Responsibilities |
|---|---|
| Blazor WebAssembly (runs in browser) | Responsive presentation, transaction grid, financial calculations and categorization rules (later), PDF selection and institution-specific shredders where feasible |
| Azure Static Web Apps | Deliver compiled WebAssembly application |
| Azure Functions | Authenticate and authorize, purpose-built GET/POST/PUT/DELETE and batch persistence, validation, transactional integrity, concurrency checks |
| Azure SQL | Canonical institutions, statements, transactions and constraints |
| GitHub | Code, Markdown specs, Codex instructions, synthetic tests |

The browser **does not connect directly to Azure SQL** and must never contain SQL credentials. Financial logic should ordinarily run locally in WebAssembly. Server-side checks still enforce security and data integrity. Avoid generic arbitrary-SQL endpoints.

## Import data flow

1. Select PDF in browser.
2. Extract text/layout, identify institution and statement variant.
3. Dispatch to a matching institution-specific **shredder**.
4. Convert to normalized transaction candidates; validate extraction and reconcile statement count/totals where feasible.
5. Send an authenticated **batch import** to Azure Functions.
6. Server validates, detects identical-source duplicates via SHA-256 file hash, and atomically saves statement and transactions in Azure SQL.
7. GET stored transactions with institution attribution and render a grid.

## Initial entities (provisional)

| Table | Fields |
|---|---|
| FinancialInstitution | Id, Name |
| Statement | Id, FinancialInstitutionId, FileName, ImportedAt, FileHash |
| Transaction | Id, StatementId, TransactionDate, Description, Amount (`decimal(19,4)`) |

Institution provenance: Transaction → Statement → FinancialInstitution. File hashing detects identical PDFs, not logically equivalent statements with different bytes. Account identification and currency handling may need to be added as statement formats demand.

## API examples

- `GET /api/transactions` — retrieve transactions and institution attribution (filtering/pagination later).
- `POST /api/statements/import` — atomic batch import.
- Later: narrowly scoped CRUD endpoints for supported records.

## Security and operations

Use HTTPS, authentication and server-enforced record access; least-privilege database access and managed credentials; no secrets in the browser or repository. Never commit actual financial documents. Avoid sensitive payloads in logs. Evaluate Azure free-tier constraints, billing alerts, backup and restore before production use.

## Deferred choices

Authentication approach; PDF library; first institution; detailed shredder contract; source PDF retention; Azure provisioning and exact tiers; account/currency modeling; reconciliation rules; categories and reporting.
