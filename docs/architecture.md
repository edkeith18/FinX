# FinX Architecture

**Status:** Milestone 1 design — December 13, 2026

## Goals

Build a personal financial management and analysis app that imports financial institution PDF statements, centrally stores data, and eventually provides Excel-like editing and custom financial analysis. Support Mac, Windows and iPhone browsers without a home server or expensive always-on app host. Store project specifications alongside source code in GitHub.

## Deployment boundary

FinX is a single-user application. Independent deployments share the codebase and each has its own Azure SQL database. Financial tables use the dedicated `Finance` schema. The connectivity experiment remains in `dbo.HelloWorld`. There are no tenant, portfolio, user or membership tables. The API must still authenticate requests and authorize access within the deployment. SQL stores statement metadata and transactions only. Original PDFs stay out of SQL.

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

`FinX.Console`, `FinX.Web` and `FinX.Functions` reference `FinX.Engine`. Engine is a C# library for statement detection, shredding, normalization, and financial rules. Keep it compatible with WebAssembly and independent of both entry points. Console runs and validates statement shredders against local PDFs without a database connection. The browser uses Azure Functions for persistence.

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
6. Server validates the authorized account association, computes the statement content hash and checks for duplicates within that account, and atomically saves statement and transactions in Azure SQL.
7. GET stored transactions with institution attribution and render a grid.

## Financial database schema

The [initial deployment](sql/financial-schema.sql) creates the `Finance` schema if absent and defines this provenance chain. Every child has one required parent. No foreign key cascades deletes.

```mermaid
erDiagram
    "Finance.FinancialInstitution" ||--o{ "Finance.Account" : has
    "Finance.Account" ||--o{ "Finance.Statement" : receives
    "Finance.Statement" ||--o{ "Finance.FinancialTransaction" : contains
    "Finance.FinancialInstitution" {
        int Id PK
        nvarchar Name UK
    }
    "Finance.Account" {
        int Id PK
        int FinancialInstitutionId FK
        nvarchar Name
    }
    "Finance.Statement" {
        int Id PK
        int AccountId FK, UK
        nvarchar AccountIdentifier
        date EndingDate
        decimal PreviousBalance
        decimal EndingBalance
        nvarchar FileName
        binary StatementHash UK
        datetime2 ImportedAt
    }
    "Finance.FinancialTransaction" {
        int Id PK
        int StatementId FK
        int StatementTransactionNumber
        date SaleDate
        date PostDate
        nvarchar Description
        decimal Amount
    }
```

Each table has an `Id int IDENTITY(1,1)` primary key. All columns are required except the two marked `NULL`.

| Table | Other columns | Rules |
|---|---|---|
| `Finance.FinancialInstitution` | `Name nvarchar(100)` | Unique name |
| `Finance.Account` | `FinancialInstitutionId int`, `Name nvarchar(100)` | Institution FK. User-defined name. |
| `Finance.Statement` | `AccountId int`, `AccountIdentifier nvarchar(100) NULL`, `EndingDate date`, `PreviousBalance decimal(19,4)`, `EndingBalance decimal(19,4)`, `FileName nvarchar(255)`, `StatementHash binary(32)`, `ImportedAt datetime2(3)` | Account FK. Unique pair `(AccountId, StatementHash)`. Import time defaults to `SYSUTCDATETIME()`. |
| `Finance.FinancialTransaction` | `StatementId int`, `StatementTransactionNumber int`, `SaleDate date NULL`, `PostDate date`, `Description nvarchar(1000)`, `Amount decimal(19,4)` | Statement FK. Ordinal must be at least 1 and unique within its statement. Purchases are positive, payments and credits negative. |

`Finance.Account.Id` is the internal database key used by `Finance.Statement.AccountId`. An account represents a logical financial account that can survive identifier changes such as a card replacement. Each statement preserves the primary identifier from its source document in `Finance.Statement.AccountIdentifier`. Store truncated or masked values as printed, including leading zeros and separators. Store NULL for missing or ambiguous evidence. The identifier is neither a primary key nor unique, even within an institution.

Future batch persistence must validate the account and input lengths and assign `StatementTransactionNumber` from the original extracted sequence starting at 1 for each statement. Read in ordinal order. Identical-looking rows remain distinct. The database enforces positivity and uniqueness. The importer must ensure there are no gaps. Save the statement and all its transactions in one transaction and roll back the whole import on any failure.

The institution FK index on Account and the leading AccountId in the composite unique statement index support parent joins. A separate AccountId index would duplicate that access path. The nonunique statement index on `(AccountIdentifier, AccountId)` supports historical lookups. Join to `Finance.Account` to restrict matches by `FinancialInstitutionId`. The unique index on `(StatementId, StatementTransactionNumber)` also supports the transaction join.

## Statement hash contract

`FinX.Engine.StatementHasher.Compute` returns the 32 raw bytes of SHA-256 over the following concatenated fields, in order. The Console displays those bytes as 64 uppercase hexadecimal characters.

1. FinancialInstitution, PrimaryAccount.Identifier, EndingDate, PreviousBalance, EndingBalance, transaction count.
2. For each transaction in extraction order, append SaleDate, PostDate, Description, Amount. Include every occurrence of repeated rows. Zero rows contribute only the statement fields, including the count.

Each field begins with a signed 32-bit little-endian **byte count** followed by exactly that many UTF-8 bytes without a BOM. Null is length -1 with no payload. Empty text is length 0. There are no other bytes, separators, names or header. Missing and ambiguous identifiers both contribute null. The account evidence status is excluded.

Use invariant culture. Dates use `yyyy-MM-dd`. Counts are unsigned base-10 text without padding. Decimal text uses fixed-point notation with a leading minus only for negatives, at least one integer digit, no grouping or redundant leading zeros, and up to 28 fractional digits without rounding. Strip trailing fractional zeros and omit the decimal point for integers. Zero is `0`. Preserve strings exactly, including whitespace, Unicode sequences, leading zeros and masks. Reject invalid UTF-16 instead of substituting characters.

Exclude suggested and user-defined account names, PDF bytes and metadata, file name, import timestamp and database IDs. PDFs that shred to identical fields yield identical hashes. Changes to this contract or extracted text can affect historical matches. Keep the fixed synthetic test vector and plan for compatibility before changing the format.

## M1 statement import

The Function-key protected `POST /api/statements/import` accepts the shared request for this single-user deployment. The server validates required fields, SQL limits, exact monetary scale and balance reconciliation before opening SQL. It computes the statement hash with Engine. The request cannot choose database IDs or supply a digest.

M1 requires a present primary identifier even for a new institution. Create a missing institution and create an account with the suggested name only if the institution has no accounts. Otherwise match the exact printed identifier across historical statements in that institution. Reuse exactly one distinct account and preserve its name. Reject zero or multiple matches. Reject both exact duplicates and different content with the same account and ending date. The interactive options below are deferred.

A serializable SQL transaction takes an update lock on the institution lookup, including the key range for a missing name. This serializes competing imports before account creation and duplicate checks. The unique account/hash key also guards duplicate inserts. The server sends ordered rows in one parameter and uses `OPENJSON` array indexes plus one for statement ordinals. All writes share the transaction. Commit only after checking the inserted row count. See [M1 operation and verification](milestone-01-hello-world.md#m1-statement-import-api).

## Future duplicate detection

After validating input and authorizing the account, the persistence API must recompute the hash with the shared Engine implementation independently of any client digest. Apply these rules in order and enforce them under concurrency. The composite unique constraint protects against racing duplicate inserts.

| Within the resolved account | Import behavior |
|---|---|
| Same StatementHash | Reject the duplicate. |
| Same EndingDate with a different StatementHash | Flag a potential duplicate and require user intervention. A correction or reissue may share the date. |
| Neither | Proceed with import. |

## Institution and account names

Every shredder supplies a canonical `Statement.FinancialInstitution` and a meaningful default `Statement.SuggestedAccountName`. A positively identified format can establish the institution without a separate PDF lookup. For Costco Visa, the institution is `Citibank` and the suggestion is `Costco Visa`.

Create the institution on first encounter. Future interactive account creation will let the user accept or customize the suggestion. A suggestion must never overwrite a user-defined name.

## Future account resolution

For a present identifier, look up all historical statements with that identifier within the recognized institution. Count distinct account IDs so repeated statements for one account produce one match. The server must validate and authorize the association before saving.

| Distinct matching accounts within the institution | Action |
|---|---|
| Zero | Offer to create an account or associate the statement with an existing account. |
| One | Automatically associate the statement with that account. |
| Multiple | Require explicit user selection. |
| Missing or ambiguous identifier | Skip lookup and require explicit account selection or creation. |

## Primary account identification

Every shredder must attempt to extract the printed primary account identifier. Only the institution-specific shredder interprets labels, masking and layout. It must exclude supplemental identifiers such as authorized-user cards. Shared code consumes `Statement.PrimaryAccount` uniformly.

- `Present` carries the printed identifier as text, preserving leading zeros, masks and separators without reconstructing hidden digits.
- `Missing` carries no identifier when no usable primary value was found.
- `Ambiguous` carries no identifier when the evidence conflicts or cannot be resolved safely.

Even a present identifier can match multiple accounts within one institution. Never use a suffix as a unique key or choose a default account. Future persistence must require an unambiguous, server-authorized account association. Keep printed identifiers out of logs.

## Shared import contracts

`FinX.Engine.Contracts` defines the System.Text.Json request and response for statement imports. The request carries the Engine statement and source file name. The response carries the statement ID, account ID and transaction count. The required primary account object carries an explicit status and nullable identifier. Deserialization uses the existing account identification factories to enforce valid combinations.

## API examples

- `GET /api/transactions` — retrieve transactions and institution attribution (filtering/pagination later).
- `POST /api/statements/import` — atomic batch import.
- Later: narrowly scoped CRUD endpoints for supported records.

## Security and operations

Use HTTPS, authentication and server-enforced record access; least-privilege database access and managed credentials; no secrets in the browser or repository. Never commit actual financial documents. Avoid sensitive payloads in logs. Evaluate Azure free-tier constraints, billing alerts, backup and restore before production use.

## Deferred choices

Authentication approach; browser validation of PdfPig; source PDF retention outside SQL; Azure provisioning and exact tiers; currency modeling; reconciliation rules; categories and reporting.
