# Milestone 1 — FinX Hello World

**Status:** Planned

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

## Not included

Transaction categorization or editing, Excel-like bulk edits, splitting, financial reporting, forecasting, investment analysis, OCR for scans, and support for multiple financial institutions beyond the initial proof of concept.

## Implementation guidance

Implement parsing and financial logic in `FinX.Engine`. Exercise it locally through `FinX.Console`, then call the same library from `FinX.Web` in the browser. Keep Azure Functions limited to authenticated CRUD/batch persistence plus integrity checks. Do not allow arbitrary browser-issued SQL. Protect credentials and use synthetic or properly redacted sample PDFs in the repository. Decide the first supported institution before implementing its shredder.
