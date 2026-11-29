# Milestone 1 — FinX Hello World

**Status:** In progress — the direct console-to-Azure SQL connectivity experiment is verified; PDF import and Azure Functions persistence remain planned.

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
- **Statement:** Id, FinancialInstitutionId, FileName, ImportedAt, FileHash
- **Transaction:** Id, StatementId, TransactionDate, Description, Amount (`decimal(19,4)`)

Transactions link to their institution through their source statement.

## Shredder contract (starting concept)

```csharp
public interface IStatementShredder
{
    bool CanHandle(string pdfText);
    IReadOnlyList<ImportedTransaction> Shred(string pdfText);
}
```

The contract may evolve for layout data, statement metadata and extraction validation. An unknown or ambiguous format must fail clearly, not be guessed.

## Acceptance criteria

- [x] **Console SQL connectivity experiment:** `FinX.Console` connects to Azure SQL using Microsoft Entra authentication, inserts messages into `HelloWorld`, and reads them back by ID. Two inserted records were independently confirmed in Azure SQL Query Editor and retrieved by ID after restarting the console, verifying persistence.
- [ ] The browser accepts a PDF selection.
- [ ] A recognized PDF selects the correct institution-specific shredder.
- [ ] The first supported test statement yields the expected complete set of dates, descriptions and amounts.
- [ ] A single authenticated batch API call writes the statement and transactions atomically.
- [ ] A GET API returns stored records with their originating institution.
- [ ] The transaction grid displays date, institution, description and amount.
- [ ] Reimporting the identical PDF does not create duplicate records.
- [ ] Unsupported, ambiguous or malformed statements produce useful errors and no partial imports.
- [ ] Extraction validates counts/totals where present and reports imported record count.
- [ ] Synthetic fixtures/tests cover success, duplicate and unsupported-format cases.

## Completed infrastructure experiments

### Direct console-to-SQL connectivity — Verified November 29, 2026

`FinX.Console` connected directly to Azure SQL using Microsoft Entra authentication, inserted two `HelloWorld` records, and retrieved them after restarting the console, verifying persistence and direct SQL reads/writes. This is a temporary experiment, not the intended client architecture.

### Azure Function-to-SQL read connectivity — Verified December 2, 2026

Deployed a .NET 10 isolated-worker Function to `finx-api-central-c16772b9` (Central US, Flex Consumption). The Function exposes `GET /api/hello-world?id=<int>` with Function-level authorization, uses its system-assigned managed identity to read `dbo.HelloWorld` in the `FinX` database, and reads server/database settings from `FinXSqlServer` and `FinXSqlDatabase`.

Verified the deployed endpoint retrieves existing records with IDs 1 and 2, returns HTTP 400 for an invalid ID and HTTP 404 for a missing row, and rejects missing or invalid Function keys with HTTP 401. This establishes the authenticated HTTP-to-Function-to-SQL **read** path.

**Still unverified:** Function-to-SQL writes and `FinX.Console` calls through HTTP. `FinX.Console` still connects directly to SQL. PDF ingestion and transaction processing remain unimplemented; Milestone 1 is still in progress.

## Not included

Transaction categorization or editing, Excel-like bulk edits, splitting, financial reporting, forecasting, investment analysis, OCR for scans, and support for multiple financial institutions beyond the initial proof of concept.

## Implementation guidance

Implement parsing and financial logic in `FinX.Engine`. Exercise it locally through `FinX.Console`, then call the same library from `FinX.Web` in the browser. Keep Azure Functions limited to authenticated CRUD/batch persistence plus integrity checks. Do not allow arbitrary browser-issued SQL. Protect credentials and use synthetic or properly redacted sample PDFs in the repository. Decide the first supported institution before implementing its shredder.
