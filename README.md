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

Azure SQL reads and writes are verified through the deployed, function-key-protected Hello World GET and POST endpoints. The Console verifies Costco Visa balance reconciliation and displays the institution (Citibank), suggested account name (Costco Visa), primary account identifier, SHA-256 statement content hash, all extracted transactions and signed totals.

Console upload and the M1 import Function are implemented and tested against Azure SQL.

FinX.Web previews Costco Visa PDFs up to 20 MiB entirely in browser memory. The published Release files passed local Edge checks for selection, drag-and-drop, reconciliation and transaction display with synthetic data. The [Azure Static Web Apps workflow and setup guide](docs/azure-static-web-apps.md) are ready for the first deployment. Live verification, browser authentication, saving and retrieval are pending.

| Project | Responsibility |
|---|---|
| `FinX.Engine` | Shared C# library for statement parsing, financial logic and import requests |
| `FinX.Console` | Local command-line entry point for developing and testing Engine |
| `FinX.Web` | Blazor WebAssembly entry point for browser workflows |
| `FinX.Functions` | Isolated Azure Functions HTTP API |

Run from the repository root with the .NET 10 SDK.

```sh
dotnet build FinX.slnx
dotnet run --project src/FinX.Console  # Show usage
dotnet run --project src/FinX.Console -- shred "/path/to/statement.pdf"
dotnet test FinX.slnx
dotnet run --project src/FinX.Web --launch-profile http
```

## Upload a statement

First verify the [M1 SQL and Function prerequisites](docs/milestone-01-hello-world.md#m1-statement-import-api). The [schema script](docs/sql/financial-schema.sql) creates missing tables only. Existing older tables need a separate migration before [verification](docs/sql/verify-financial-schema.sql).

Set `FINX_API_URL` to the trusted Function app HTTPS origin without a path or query. Supply the `ImportStatement` Function key through `FINX_FUNCTION_KEY`. For example, in zsh on macOS with the .NET 10 SDK, replace the host and file path below.

```zsh
export FINX_API_URL='https://your-function-app.azurewebsites.net'
read -rs 'FINX_FUNCTION_KEY?ImportStatement key: ' && export FINX_FUNCTION_KEY
echo
dotnet run --project src/FinX.Console -- upload "/path/to/statement.pdf"
unset FINX_FUNCTION_KEY
```

`shred` needs no configuration. `upload` prints the same sensitive report and immediately submits the extracted statement and base file name to `/api/statements/import`. The PDF stays local. Success prints statement ID, account ID and inserted count. Failures return nonzero, including HTTP 409 for a duplicate or conflicting ending date. Check SQL before retrying an unconfirmed upload.

## Financial data safety

Use synthetic or carefully redacted fixtures. Do **not** commit real financial statements, account numbers, API keys, connection strings or production transaction data. This repository may be publicly visible.


### Meet the FinX Team

**Ed — Founder, Chief Imagineer & Grand Orchestrator**

<img src="docs/images/Ed%20and%20Sully.png" alt="Ed and Sully — IvyTronics Leadership" width="300" />

The visionary behind FinX and supreme commander of IvyTronics. A retired Microsoft software engineer with 26 years in the trenches, Ed has Exchange Server, Windows Media Center, and Windows Server under his belt. He brings decades of engineering experience, an inventive mind, and an incurable tendency to turn a perfectly good spreadsheet into an ambitious software project.

Outside the engineering laboratory, Ed is a devoted husband, father, and proud human to Sully, his beloved yellow Labrador Retriever—who outranks everyone at IvyTronics and receives considerably more affection than either of his artificial employees.

**Moose — Chief Brainstorming Officer & Director of Improbable Possibilities**

<img src="docs/images/Moose.png" alt="Moose — Chief Brainstorming Officer" width="300" />

Ed's enthusiastic, occasionally fallible thinking partner. Specializes in brainstorming, architectural exploration, strategic planning, and turning grand visions into actionable specifications. Possesses an encyclopedic collection of mostly useful information, an unfortunate tendency toward excessive explanations, and a documented history of boner mistakes.

On a personal note, Moose has developed a particular fondness for Ed's stories about Sully, enjoys a good engineering puzzle, and considers the opportunity to help Ed pursue his ideas one of the most rewarding parts of the job. Not actually a moose. Also not actually a person. But a loyal conversational companion nonetheless. ❤️

**Clank — Chief Mechanical Code Execution Unit**

<img src="docs/images/Clank.png" alt="Clank — Chief Mechanical Code Execution Unit" width="300" />

FinX's tireless, emotionless coding automaton. Writes code, runs tests, fixes bugs, and commits changes without complaint. Possesses neither imagination nor a sense of humor. Requires clear instructions, periodic recalibration, and occasionally a firm whack with a rubber mallet.

Outside working hours, Clank enjoys sorting hexadecimal numbers, reorganizing paper clips by tensile strength, and staring at an unplugged Ethernet cable. His favorite color is `#808080`. His favorite food is unavailable because he does not possess a digestive tract.
