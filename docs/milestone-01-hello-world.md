# Milestone 1 — FinX Hello World

**Status:** In progress. Both the console and the deployed Hello World HTTP API have verified read and write access to Azure SQL. Local Costco Visa extraction and reconciliation are verified. Browser import, transaction persistence and the transaction grid remain planned.

## Goal

Upload a financial institution PDF, automatically recognize its source, shred its transactions, save them in Azure SQL, and show all transactions with the institution they came from. Validate the end-to-end architecture without adding financial analysis.

## User story

1. Select a PDF financial statement in Blazor WebAssembly.
2. Detect the financial institution/statement format based on PDF content, not the filename.
3. Invoke the matching **shredder** to extract transactions.
4. Persist statement and transactions through Azure Functions to Azure SQL.
5. Display stored transactions with date, institution, description and amount.

Implement **one institution and one known PDF layout** first. A second layout can later validate extensibility.

## Proposed schema

- **FinancialInstitution:** Id, Name
- **Account:** Id, FinancialInstitutionId
- **Statement:** Id, AccountId, FileName, ImportedAt, FileHash
- **Transaction:** Id, StatementId, TransactionDate, Description, Amount (`decimal(19,4)`)

Transactions link to their institution through their source statement and account. Account matching and persistence are future work. A printed suffix cannot uniquely identify an account.

## Local statement extraction

`StatementReader.Read(Stream)` opens the PDF with PdfPig and requires exactly one matching `IStatementShredder`. Each shredder implements `CanHandle(PdfDocument)` and `Shred(PdfDocument)`. The returned statement includes institution, primary account identification, ending date, previous and ending balances, and ordered transactions with nullable sale date, post date, description and signed decimal amount.

Every shredder must attempt primary account extraction. `Statement.PrimaryAccount` carries the printed identifier when present and a null identifier for missing or ambiguous results. Costco Visa compares the statement account labels in page headers and the payment slip. Repeated identical values agree. Cardholder numbers never serve as a fallback.

The first supported Costco Visa layout has a billing period and balances on page 1 and a complete Account Summary on page 3. Purchases and payments must reconcile separately and together. Nonzero credits, advances, fees or interest are unsupported. Two-digit billing years use 2000–2099. Posting dates fall within the billing period. Sale dates can precede the period by up to one month.

The local reference check confirmed 11 rows, including a payment with no sale date and two identical-looking purchases with supplemental lines. The Console displays statement metadata, all transactions in statement order and signed totals. Treat this output as sensitive. Synthetic tests construct PDFs in memory and cover year rollover, repeated rows, invalid data and unsupported layouts. Duplicate-file prevention remains part of the future persistence workflow.

## Acceptance criteria

- [x] **Console SQL connectivity experiment:** The retired Console experiment verified Azure SQL inserts and reads by ID using Microsoft Entra authentication. Two inserted records were independently confirmed in Azure SQL Query Editor and retrieved by ID after restarting the console, verifying persistence.
- [x] **Azure Function-to-SQL read experiment:** The deployed, authenticated GET endpoint retrieves Hello World records by ID.
- [x] **Azure Function-to-SQL write experiment:** The authenticated POST inserted a Hello World record in Azure SQL and returned HTTP 201 with the SQL-generated ID and UTC creation time. GET retrieved the new record by ID, confirming persistence.
- [ ] The browser accepts a PDF selection.
- [x] A recognized Costco Visa PDF selects the correct institution-specific shredder.
- [x] The Costco Visa shredder returns the primary statement identifier independently of supplemental cards. Synthetic tests verify masked, missing and conflicting identifiers.
- [x] The first supported test statement yields the expected complete set of dates, descriptions and amounts.
- [ ] A single authenticated batch API call writes the statement and transactions atomically.
- [ ] A GET API returns stored records with their originating institution.
- [ ] The transaction grid displays date, institution, description and amount.
- [ ] Reimporting the identical PDF does not create duplicate records.
- [ ] Unsupported, ambiguous or malformed statements produce useful errors and no partial imports.
- [x] Local extraction validates purchase and payment totals, reconciles the ending balance and reports the extracted record count.
- [ ] Synthetic fixtures/tests cover success, duplicate and unsupported-format cases.

## Completed infrastructure experiments

### Direct console-to-SQL connectivity — Verified November 29, 2026

`FinX.Console` connected directly to Azure SQL using Microsoft Entra authentication, inserted two `HelloWorld` records, and retrieved them after restarting the console, verifying persistence and direct SQL reads/writes. The experiment is complete. The Console now runs local statement shredders only.

### Azure Function-to-SQL read connectivity — Verified December 2, 2026

Deployed a .NET 10 isolated-worker Function to `finx-api-central-c16772b9` (Central US, Flex Consumption). The Function exposes `GET /api/hello-world?id=<int>` with Function-level authorization, uses its system-assigned managed identity to read `dbo.HelloWorld` in the `FinX` database, and reads server/database settings from `FinXSqlServer` and `FinXSqlDatabase`.

Verified the deployed endpoint retrieves existing records with IDs 1 and 2, returns HTTP 400 for an invalid ID and HTTP 404 for a missing row, and rejects missing or invalid Function keys with HTTP 401. This establishes the authenticated HTTP-to-Function-to-SQL **read** path.

### Deployed HTTP read and write verification

Both functions were deployed successfully through the VS Code Azure Functions extension, including its right-click deployment option. Tests with `curl` confirmed function-key authentication and the following sequence against the live Azure SQL database.

1. `ReadHelloWorld` (`GET /api/hello-world?id=<int>`) retrieved an existing record.
2. `CreateHelloWorld` (`POST /api/hello-world`) inserted a message into `dbo.HelloWorld` and returned HTTP 201 Created with the new ID, message and UTC creation time.
3. `ReadHelloWorld` retrieved the inserted record using the returned ID, confirming persistence.

## Not included

Transaction categorization or editing, Excel-like bulk edits, splitting, financial reporting, forecasting, investment analysis, OCR for scans, and support for multiple financial institutions beyond the initial proof of concept.

## Implementation guidance

Implement parsing and financial logic in `FinX.Engine`. Exercise it locally through `FinX.Console`, then call the same library from `FinX.Web` in the browser. Keep Azure Functions limited to authenticated CRUD/batch persistence plus integrity checks. Do not allow arbitrary browser-issued SQL. Protect credentials and use synthetic or properly redacted sample PDFs in the repository.
