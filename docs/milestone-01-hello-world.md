# Milestone 1 — FinX Hello World

**Status:** In progress. The deployed Hello World HTTP API has verified read and write access to Azure SQL. The original financial schema was verified in Azure SQL. The revised schema with statement-level identifiers and account-scoped content hashes awaits deployment and verification. Local Costco Visa extraction and reconciliation are verified. The M1 import Function is implemented locally and awaits SQL integration and deployment verification. Browser import and the transaction grid remain planned.

## Goal

Upload a financial institution PDF, automatically recognize its source, shred its transactions, save them in Azure SQL, and show all transactions with the institution they came from. Validate the end-to-end architecture without adding financial analysis.

## User story

1. Select a PDF financial statement in Blazor WebAssembly.
2. Detect the financial institution/statement format based on PDF content, not the filename.
3. Invoke the matching **shredder** to extract transactions.
4. Persist statement and transactions through Azure Functions to Azure SQL.
5. Display stored transactions with date, institution, description and amount.

Implement **one institution and one known PDF layout** first. A second layout can later validate extensibility.

## Financial database schema

Each single-user deployment has a separate Azure SQL database. The [schema diagram and column definitions](architecture.md#financial-database-schema) describe the four tables in the `Finance` schema. Each `FinancialTransaction` belongs to a `Statement`, which references an `Account` under a `FinancialInstitution`. Only the internal account ID identifies the account uniquely. Each statement records its own optional primary identifier so a logical account can retain its history across card replacements. Identifiers may be masked, truncated or shared. Missing or ambiguous evidence yields NULL.

Future interactive imports will follow the [account naming rules](architecture.md#institution-and-account-names) and [historical matching rules](architecture.md#future-account-resolution). They must save the statement and all rows atomically. The API must independently compute [StatementHash](architecture.md#statement-hash-contract) from shredded content and apply the [duplicate checks](architecture.md#future-duplicate-detection) within the authorized account. Do not store the PDF in SQL. Assign `StatementTransactionNumber` from the extracted order starting at 1 for each statement, including repeated identical rows.

[financial-schema.sql](sql/financial-schema.sql) · [verify-financial-schema.sql](sql/verify-financial-schema.sql)

## M1 statement import API

`POST /api/statements/import` uses Function-level authorization and the shared `ImportStatementRequest`. Send a base file name and the complete statement including nullable fields. HTTP 200 returns `ImportStatementResponse` with the statement ID, resolved account ID and inserted transaction count. The [M1 rules](architecture.md#m1-statement-import) defer interactive account selection and statement replacement.

Function-generated errors contain `code` and `message`. Host authentication failures occur before invocation.

| HTTP | Codes |
|---|---|
| 400 | `invalid_request`, `invalid_statement`, `identifier_required`, `balance_mismatch` |
| 409 | `unknown_account`, `ambiguous_account`, `duplicate_statement`, `ending_date_conflict`, `import_conflict` |
| 500 | `import_failed` |

Use the same managed identity, encrypted connection and `FinXSqlServer` and `FinXSqlDatabase` settings as Hello World. The import requires the revised schema and database compatibility level 130 or higher for [OPENJSON](https://learn.microsoft.com/en-us/sql/t-sql/functions/openjson-transact-sql). The database principal needs SELECT and INSERT on `Finance.FinancialInstitution`, `Finance.Account` and `Finance.Statement`, plus INSERT on `Finance.FinancialTransaction`. The batch uses no bulk-copy privileges, DDL, UPDATE or DELETE. Keep Function keys out of browser code.

Pending integration checks in an isolated synthetic database include concurrent first imports, exact duplicate and same-date races, historical matches across institutions, unknown and ambiguous accounts, and rollback after a forced transaction-row insertion failure. Verify stored ordinals, repeated descriptions, signed amounts, nullable sale dates and returned IDs.

## Local statement extraction

`StatementReader.Read(Stream)` opens the PDF with PdfPig and requires exactly one matching `IStatementShredder`. Each shredder implements `CanHandle(PdfDocument)` and `Shred(PdfDocument)`. The returned statement includes the canonical financial institution and suggested account name for the recognized format, primary account identification, ending date, previous and ending balances, and ordered transactions with nullable sale date, post date, description and signed decimal amount.

Every shredder must attempt primary account extraction. `Statement.PrimaryAccount` carries the printed identifier when present and a null identifier for missing or ambiguous results. Costco Visa compares the statement account labels in page headers and the payment slip. Repeated identical values agree. Cardholder numbers never serve as a fallback.

The first supported Costco Visa layout has a billing period and balances on page 1 and a complete Account Summary on page 3. Purchases and payments must reconcile separately and together. Nonzero credits, advances, fees or interest are unsupported. Two-digit billing years use 2000–2099. Posting dates fall within the billing period. Sale dates can precede the period by up to one month.

The local reference check confirmed 11 rows, including a payment with no sale date and two identical-looking purchases with supplemental lines. The Console displays statement metadata including the 64-character hexadecimal StatementHash, all transactions in statement order and signed totals. Treat this output as sensitive. Synthetic tests construct PDFs in memory and cover year rollover, repeated rows, invalid data and unsupported layouts. The import API checks for duplicates within the resolved account.

## Acceptance criteria

- [x] **Console SQL connectivity experiment:** The retired Console experiment verified Azure SQL inserts and reads by ID using Microsoft Entra authentication. Two inserted records were independently confirmed in Azure SQL Query Editor and retrieved by ID after restarting the console, verifying persistence.
- [x] **Azure Function-to-SQL read experiment:** The deployed, authenticated GET endpoint retrieves Hello World records by ID.
- [x] **Azure Function-to-SQL write experiment:** The authenticated POST inserted a Hello World record in Azure SQL and returned HTTP 201 with the SQL-generated ID and UTC creation time. GET retrieved the new record by ID, confirming persistence.
- [ ] Deploy the revised four-table schema and verify changed, shared and NULL statement identifiers in Azure SQL. Confirm repeated historical matches return one distinct account.
- [ ] Confirm that rerunning the deployment leaves the existing schema and data intact.
- [ ] The browser accepts a PDF selection.
- [x] A recognized Costco Visa PDF selects the correct institution-specific shredder.
- [x] Synthetic tests verify that Costco Visa returns `Citibank` as `FinancialInstitution` and `Costco Visa` as `SuggestedAccountName`.
- [x] The Costco Visa shredder returns the primary statement identifier independently of supplemental cards. Synthetic tests verify masked, missing and conflicting identifiers.
- [x] The first supported test statement yields the expected complete set of dates, descriptions and amounts.
- [x] Shared import request and response round-trip through System.Text.Json with all three account states, ordered transactions and unchanged statement hashes.
- [x] Local tests verify the import trigger configuration, input checks, conflict codes, computed hash and ordered SQL parameter payload.
- [ ] A single authenticated batch API call writes the statement and transactions atomically.
- [ ] A GET API returns stored records with their originating institution.
- [ ] The transaction grid displays date, institution, description and amount.
- [x] Engine computes SHA-256 over normalized statement contents. Synthetic tests verify the fixed digest, culture independence, decimal precision, nullable fields, order and multiplicity.
- [ ] Verify in SQL that duplicate hashes fail within an account, different hashes succeed within it and identical hashes succeed across accounts.
- [ ] Reject matching content within the same account even when PDF metadata differs. Reject a matching ending date with different content in M1. Defer interactive review.
- [ ] Unsupported, ambiguous or malformed statements produce useful errors and no partial imports.
- [x] Local extraction validates purchase and payment totals, reconciles the ending balance and reports the extracted record count.
- [x] Synthetic tests cover successful Console upload requests and duplicate responses through the Engine HTTP client with a simulated server, and unsupported PDFs through StatementReader. Live SQL verification remains pending.

## Completed infrastructure experiments

### Direct console-to-SQL connectivity — Verified November 29, 2026

`FinX.Console` connected directly to Azure SQL using Microsoft Entra authentication, inserted two `HelloWorld` records, and retrieved them after restarting the console, verifying persistence and direct SQL reads/writes. The experiment is complete. The Console now uses the import Function for persistence.

### Azure Function-to-SQL read connectivity — Verified December 2, 2026

Deployed a .NET 10 isolated-worker Function to `finx-api-central-c16772b9` (Central US, Flex Consumption). The Function exposes `GET /api/hello-world?id=<int>` with Function-level authorization, uses its system-assigned managed identity to read `dbo.HelloWorld` in the `FinX` database, and reads server/database settings from `FinXSqlServer` and `FinXSqlDatabase`.

Verified the deployed endpoint retrieves existing records with IDs 1 and 2, returns HTTP 400 for an invalid ID and HTTP 404 for a missing row, and rejects missing or invalid Function keys with HTTP 401. This establishes the authenticated HTTP-to-Function-to-SQL **read** path.

### Deployed HTTP read and write verification

Both functions were deployed successfully through the VS Code Azure Functions extension, including its right-click deployment option. Tests with `curl` confirmed function-key authentication and the following sequence against the live Azure SQL database.

1. `ReadHelloWorld` (`GET /api/hello-world?id=<int>`) retrieved an existing record.
2. `CreateHelloWorld` (`POST /api/hello-world`) inserted a message into `dbo.HelloWorld` and returned HTTP 201 Created with the new ID, message and UTC creation time.
3. `ReadHelloWorld` retrieved the inserted record using the returned ID, confirming persistence.

### Original financial database schema — Verified December 12, 2026

Deployed and verified `FinancialInstitution`, `Account`, `Statement` and `FinancialTransaction` in the `Finance` schema in Azure SQL. This verification predates the revised schema and batch import Function.

## Not included

Transaction categorization or editing, Excel-like bulk edits, splitting, financial reporting, forecasting, investment analysis, OCR for scans, and support for multiple financial institutions beyond the initial proof of concept.

## Implementation guidance

Implement parsing and financial logic in `FinX.Engine`. Exercise it locally through `FinX.Console`, then call the same library from `FinX.Web` in the browser. Keep Azure Functions limited to authenticated CRUD/batch persistence plus integrity checks. Do not allow arbitrary browser-issued SQL. Protect credentials and use synthetic or properly redacted sample PDFs in the repository.
