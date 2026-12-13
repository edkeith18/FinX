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

`FinX.Console` and `FinX.Web` both reference `FinX.Engine`. Engine is a C# library for statement detection, shredding, normalization, and financial rules. Keep it compatible with WebAssembly and independent of both entry points. Console runs and validates statement shredders against local PDFs without a database connection. The browser uses Azure Functions for persistence.

## Responsibilities

| Layer | Responsibilities |
|---|---|
| Blazor WebAssembly (runs in browser) | Responsive presentation, transaction grid, financial calculations and categorization rules (later), PDF selection and institution-specific shredders where feasible |
| Azure Static Web Apps | Deliver compiled WebAssembly application |
| Azure Functions | Authenticate and authorize, purpose-built GET/POST/PUT/DELETE and batch persistence, validation, transactional integrity, concurrency checks |
| Azure SQL | Canonical institutions, accounts, statements, transactions and constraints |
| GitHub | Code, Markdown specs, Codex instructions, synthetic tests |

The browser **does not connect directly to Azure SQL** and must never contain SQL credentials. Financial logic should ordinarily run locally in WebAssembly. Server-side checks still enforce security and data integrity. Avoid generic arbitrary-SQL endpoints.

## Import data flow

1. Select PDF in browser.
2. Use PdfPig in Engine to read positioned text from a PDF stream. Select exactly one institution-specific shredder by content. The first supported format is Costco Visa.
3. The selected shredder extracts statement metadata, including primary account identification, and transactions.
4. Convert to normalized transaction candidates; validate extraction and reconcile statement count/totals where feasible.
5. Send an authenticated **batch import** to Azure Functions.
6. Server validates the authorized account association, detects identical-source duplicates via SHA-256 file hash, and atomically saves statement and transactions in Azure SQL.
7. GET stored transactions with institution attribution and render a grid.

## Initial entities (provisional)

| Table | Fields |
|---|---|
| FinancialInstitution | Id, Name |
| Account | Id, FinancialInstitutionId |
| Statement | Id, AccountId, FileName, ImportedAt, FileHash |
| Transaction | Id, StatementId, TransactionDate, Description, Amount (`decimal(19,4)`) |

Transaction → Statement → Account → FinancialInstitution preserves provenance. One institution may have multiple accounts. Each stored statement must reference one authorized account by its unique internal ID. File hashing detects identical PDFs, not logically equivalent statements with different bytes.

## Primary account identification

Every shredder must attempt to extract the printed primary account identifier. Only the institution-specific shredder interprets labels, masking and layout. It must exclude supplemental identifiers such as authorized-user cards. Shared code consumes `Statement.PrimaryAccount` uniformly.

- `Present` carries the printed identifier as text, preserving leading zeros, masks and separators without reconstructing hidden digits.
- `Missing` carries no identifier when no usable primary value was found.
- `Ambiguous` carries no identifier when the evidence conflicts or cannot be resolved safely.

Even a present identifier can match multiple accounts within one institution. Never use a suffix as a unique key or choose a default account. Future persistence must require an unambiguous, server-authorized account association. Keep printed identifiers out of logs.

## API examples

- `GET /api/transactions` — retrieve transactions and institution attribution (filtering/pagination later).
- `POST /api/statements/import` — atomic batch import.
- Later: narrowly scoped CRUD endpoints for supported records.

## Security and operations

Use HTTPS, authentication and server-enforced record access; least-privilege database access and managed credentials; no secrets in the browser or repository. Never commit actual financial documents. Avoid sensitive payloads in logs. Evaluate Azure free-tier constraints, billing alerts, backup and restore before production use.

## Deferred choices

Authentication approach; browser validation of PdfPig; source PDF retention; Azure provisioning and exact tiers; account matching workflow and currency modeling; reconciliation rules; categories and reporting.
