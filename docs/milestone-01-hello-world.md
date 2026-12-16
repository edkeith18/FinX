# Milestone 1 — FinX Hello World

**In progress · December 15, 2026**

On December 14, a Costco Visa statement was uploaded through the deployed import Function using `FinX.Console`. The resulting data was verified in Azure SQL. This confirms the live write path for a successful import.

**Next step** — Follow the [Azure Static Web Apps setup guide](azure-static-web-apps.md) to configure the Free site and GitHub secret, run the first deployment and verify the public HTTPS site on the target devices. Browser authentication, saving and retrieval remain separate work.

## Goal

Upload a financial institution PDF, automatically recognize its source, shred its transactions, save them in Azure SQL, and show all transactions with the institution they came from. Validate the end-to-end architecture without adding financial analysis.

## End-to-end user story

1. Select a PDF financial statement in Blazor WebAssembly.
2. Detect the financial institution/statement format from PDF content.
3. Invoke the matching **shredder** to extract transactions.
4. Review the extracted statement and transactions in memory.
5. Persist statement and transactions through Azure Functions to Azure SQL.
6. Display stored transactions with date, institution, description and amount.

Implement **one institution and one known PDF layout** first. A second layout can later validate extensibility.

## Browser preview

Use the existing `FinX.Web` project and [shared Engine workflow](architecture.md#local-extraction-and-preview). Keep the preview independent of Azure Functions and SQL. Use the same synthetic statement in the Console and browser to compare results.

| Display | Contents |
|---|---|
| Statement | Institution, suggested account name, primary identifier or evidence status, ending date and statement hash |
| Reconciliation | Previous balance, total positive amounts, total negative amounts, net amount, ending balance, transaction count and reconciliation result |
| Transactions | Sale date when present, post date, description and signed amount in statement order. Show the institution in the preview header. |

Use `StatementReader.Read(Stream)` for extraction. A reconciliation failure raises an error during extraction. Clear any prior results when a new file is selected and display a useful error if it fails. Never send financial data to a server during preview.

## Financial database schema

Each single-user deployment has a separate Azure SQL database. The [schema diagram and column definitions](architecture.md#financial-database-schema) describe the four tables in the `Finance` schema. Each `FinancialTransaction` belongs to a `Statement`, which references an `Account` under a `FinancialInstitution`. Only the internal account ID identifies the account uniquely. Each statement records its own optional primary identifier so a logical account can retain its history across card replacements. Identifiers may be masked, truncated or shared. The schema permits NULL. Engine reports missing or ambiguous evidence without an identifier, and the M1 import Function rejects either status with HTTP 400 and `identifier_required`.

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

### Extraction and reporting

- [x] A recognized Costco Visa PDF selects the correct institution-specific shredder.
- [x] Synthetic tests verify that Costco Visa returns `Citibank` as `FinancialInstitution` and `Costco Visa` as `SuggestedAccountName`.
- [x] The Costco Visa shredder returns the primary statement identifier independently of supplemental cards. Synthetic tests verify masked, missing and conflicting identifiers.
- [x] The first supported test statement yields the expected complete set of dates, descriptions and amounts.
- [x] Local extraction validates purchase and payment totals, reconciles the ending balance and reports the extracted record count.
- [x] Engine computes SHA-256 over normalized statement contents. Synthetic tests verify the fixed digest, culture independence, decimal precision, nullable fields, order and multiplicity.

### Console and import API

- [x] Shared import request and response round-trip through System.Text.Json with all three account states, ordered transactions and unchanged statement hashes.
- [x] Local tests verify the import trigger configuration, input checks, conflict codes, computed hash and ordered SQL parameter payload.
- [x] Synthetic tests verify the Engine upload client against simulated success and duplicate responses. Reader tests cover unsupported PDFs.
- [x] The deployed import Function accepted an authenticated Console upload and the resulting data was verified in Azure SQL on December 14, 2026.

### Browser preview and deployment

Local verification used headless Edge on Windows at 1280 × 850 and 375 × 812. Keyboard file selection and file drops produced the same three synthetic rows, including a payment without a sale date and two identical purchases. The preview matched the Console report and SHA-256 digest. No network requests occurred during processing, and reload cleared the preview. Multiple files, non-PDF input, a broken PDF, an unknown layout and inconsistent totals all allowed recovery. The browser limits input to one PDF up to 20 MiB.

- [x] Select a PDF in the browser and show progress during processing.
- [x] Run PdfPig and the existing Engine shredder in WebAssembly. Match the Console metadata, hash, totals and reconciliation result.
- [x] Display the in-memory transaction grid with correct dates, signs, order and repeated rows.
- [x] Select another file without reloading. Invalid input clears stale results and produces a useful error.
- [x] Verify that preview sends no PDF, extracted data or credentials over the network and retains no financial data after reload.
- [x] Publish the trimmed Release build of FinX.Web and verify its static files independently of the development server. Local Edge checks passed for synthetic PDF selection, drops, reconciliation, the ledger, reload and zero requests during processing.
- [ ] Deploy the preview to Azure Static Web Apps.
- [ ] Verify the deployed preview on Windows.
- [ ] Verify the deployed preview on macOS.
- [ ] Verify the deployed preview on iPhone.

### Browser persistence and retrieval

- [ ] Authenticate the user and restrict API access to the authorized identity. Keep Function keys out of the browser.
- [ ] Save the reviewed statement through one authenticated batch request from the browser.
- [ ] A GET API returns stored records with their originating institution.
- [ ] Reload the application and display stored transactions with date, institution, description and amount without selecting the PDF again.

### Database integrity

Use an isolated database and synthetic data for failure and concurrency tests.

- [ ] Verify the revised schema with changed, shared and NULL identifiers. Repeated historical matches for one account must resolve to one distinct account.
- [ ] Confirm that rerunning the deployment leaves the existing schema and data intact.
- [ ] Force a transaction-row insertion failure and confirm that the entire import rolls back.
- [ ] Test concurrent first imports, duplicate imports and same-date conflicts.
- [ ] Within one account, reject duplicate hashes and accept different hashes with different ending dates. Allow identical hashes across different accounts at the schema level.
- [ ] Reject matching content within the same account even when PDF metadata differs. Reject a matching ending date with different content in M1. Defer interactive review.
- [ ] Unsupported, ambiguous or malformed statements produce useful errors and no partial imports.

### Infrastructure experiments

- [x] **Console SQL connectivity experiment:** The retired Console experiment verified Azure SQL inserts and reads by ID using Microsoft Entra authentication. Two inserted records were independently confirmed in Azure SQL Query Editor and retrieved by ID after restarting the console, verifying persistence.
- [x] **Azure Function-to-SQL read experiment:** The deployed, authenticated GET endpoint retrieves Hello World records by ID.
- [x] **Azure Function-to-SQL write experiment:** The authenticated POST inserted a Hello World record in Azure SQL and returned HTTP 201 with the SQL-generated ID and UTC creation time. GET retrieved the new record by ID, confirming persistence.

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

### Live statement import — Verified December 14, 2026

The Console uploaded a Costco Visa statement through `POST /api/statements/import`. The imported data was confirmed in Azure SQL. The separate database integrity checks above remain open.

## Not included

Transaction categorization or editing, Excel-like bulk edits, splitting, financial reporting, forecasting, investment analysis, OCR for scans, and support for multiple financial institutions beyond the initial proof of concept.

## Implementation guidance

Implement parsing and financial logic in `FinX.Engine`. Exercise it locally through `FinX.Console`, then call the same library from `FinX.Web` in the browser. Keep Azure Functions limited to authenticated CRUD/batch persistence plus integrity checks. Do not allow arbitrary browser-issued SQL. Protect credentials and use synthetic or properly redacted sample PDFs in the repository.
