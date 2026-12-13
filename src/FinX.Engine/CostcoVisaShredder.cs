using System.Globalization;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace FinX.Engine;

internal sealed class CostcoVisaShredder : IStatementShredder
{
    private const string Brand = "Costco Anywhere Visa Card by Citi";
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public bool CanHandle(PdfDocument document) => document.NumberOfPages >= 3 &&
        PdfLine.Read(document.GetPage(1)).Any(line => line.Text().Contains(Brand, StringComparison.Ordinal));

    public Statement Shred(PdfDocument document)
    {
        var cover = PdfLine.Read(document.GetPage(1));
        var period = Unique(cover, l => l.Text(0, 300).StartsWith("Billing Period:", StringComparison.Ordinal));
        var dates = Regex.Match(period.Text(0, 300), @"^Billing Period: (\d\d/\d\d/\d\d)-(\d\d/\d\d/\d\d)$");
        if (!dates.Success) throw new InvalidDataException("Invalid billing period format.");
        var start = ParseDate(dates.Groups[1].Value);
        var end = ParseDate(dates.Groups[2].Value);
        if (end.DayNumber - start.DayNumber is < 0 or > 35)
            throw new InvalidDataException("Invalid billing period.");

        decimal Total(string label) => Money(Unique(cover, l => l.Text(310, 500) == label).Text(500));
        var previous = Total("Previous balance");
        var balance = Total("New balance");
        var asOf = Unique(cover, l => l.Text(0, 220) == $"New balance as of {dates.Groups[2].Value}:");
        if (Money(asOf.Text(220, 310)) != balance)
            throw new InvalidDataException("Closing balances disagree.");

        if (Total("Cash advances") != 0 || Total("Fees") != 0 || Total("Interest") != 0 || Total("Credits") != 0)
            throw new InvalidDataException("Only purchases and payments are supported.");

        var summary = PdfLine.Read(document.GetPage(3));
        var rows = ReadRows(summary, start, end);
        if (rows.Count == 0 || rows.Where(r => r.Amount > 0).Sum(r => r.Amount) != Total("Purchases")
            || rows.Where(r => r.Amount < 0).Sum(r => r.Amount) != Total("Payments")
            || previous + rows.Sum(r => r.Amount) != balance)
            throw new InvalidDataException("Transactions do not reconcile with the statement totals.");

        var account = ReadPrimaryAccount(document, cover, summary);
        return new Statement("Citibank", "Costco Visa", account, end, previous, balance, rows.AsReadOnly());
    }

    private static AccountIdentification ReadPrimaryAccount(PdfDocument document, PdfLine[] cover, PdfLine[] summary)
    {
        // Only statement headers and the cover payment slip are authoritative.
        // Cardholder labels and merchant descriptions cannot identify the account.
        const string label = "Account number ending in";
        string? identifier = null;
        bool unreadable = false;
        for (int page = 1; page <= document.NumberOfPages; page++)
        {
            var lines = page switch
            {
                1 => cover,
                3 => summary,
                _ => PdfLine.Read(document.GetPage(page))
            };
            foreach (var line in lines)
            {
                if (line.Baseline < 700 && !(page == 1 && line.Baseline < 200)) continue;
                var text = line.Text();
                int index = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
                if (index < 0) continue;

                var value = text[(index + label.Length)..].TrimStart(':', ' ');
                if (value.Length == 0) continue;
                if (!Regex.IsMatch(value, @"^[Xx*0-9]+(?:[- ][Xx*0-9]+)*$") || !value.Any(char.IsAsciiDigit))
                {
                    unreadable = true;
                    continue;
                }
                if (identifier != null && identifier != value) return AccountIdentification.Ambiguous;
                identifier = value;
            }
        }

        if (identifier == null) return AccountIdentification.Missing;
        return unreadable ? AccountIdentification.Ambiguous : AccountIdentification.Present(identifier);
    }

    private static List<StatementTransaction> ReadRows(PdfLine[] lines, DateOnly start, DateOnly end)
    {
        // US Letter layout in PDF points. Ignore the vertical print code in the left margin.
        var body = lines.Select(l => l.Text(30)).ToArray();
        int Marker(string label)
        {
            int index = Array.IndexOf(body, label);
            if (index < 0 || index != Array.LastIndexOf(body, label))
                throw new InvalidDataException($"Missing or ambiguous {label} section.");
            return index;
        }

        var summary = Marker("ACCOUNT SUMMARY");
        var columns = Marker("Sale Post");
        var dates = Marker("Date Date");
        var details = Marker("Description Amount");
        var payments = Marker("Payments, Credits and Adjustments");
        var fees = Marker("Fees Charged");
        if (!(summary < columns && columns < dates && dates < details && details < payments && payments < fees))
            throw new InvalidDataException("Unexpected account summary layout.");

        var rows = new List<StatementTransaction>();
        bool purchases = false, canContinue = false;
        for (int i = payments + 1; i < fees; i++)
        {
            if (body[i] == "") continue;
            if (body[i] == "Standard Purchases")
            {
                purchases = true;
                canContinue = false;
                continue;
            }

            var sale = lines[i].Text(30, 90);
            var post = lines[i].Text(90, 150);
            var description = lines[i].Text(150, 510);
            var amount = lines[i].Text(510);
            if (sale == "" && post == "" && amount == "" && canContinue)
            {
                var last = rows[^1];
                rows[^1] = last with { Description = last.Description + "\n" + description };
                continue;
            }

            // A cardholder heading precedes each purchase block.
            if (i + 1 < fees && body[i + 1] == "Standard Purchases" && amount == ""
                && sale.Length > 0 && !body[i].Any(char.IsDigit))
                continue;

            var posted = ResolveDate(post, end);
            DateOnly? sold = sale == "" ? null : ResolveDate(sale, posted);
            var value = Money(amount);
            if (posted < start || sold < start.AddMonths(-1) || description == "" ||
                (purchases ? value <= 0 : value >= 0))
                throw new InvalidDataException("Invalid transaction date, description or sign.");

            rows.Add(new(sold, posted, description, value));
            canContinue = true;
        }
        return rows;
    }

    private static PdfLine Unique(PdfLine[] lines, Func<PdfLine, bool> match)
    {
        var found = lines.Where(match).ToArray();
        return found.Length == 1 ? found[0] : throw new InvalidDataException("Missing or ambiguous statement field.");
    }

    private static DateOnly ParseDate(string date) =>
        ParseFullDate(date.Insert(6, "20")); // Two-digit statement years represent 2000–2099.

    private static DateOnly ParseFullDate(string text) =>
        DateOnly.TryParseExact(text, "MM/dd/yyyy", Invariant, DateTimeStyles.None, out var date)
            ? date : throw new InvalidDataException("Invalid statement date.");

    // Posting is on or before closing, and sale is on or before posting.
    private static DateOnly ResolveDate(string text, DateOnly latest)
    {
        int year = latest.Year;
        if (string.CompareOrdinal(text, latest.ToString("MM/dd", Invariant)) > 0) year--;
        return ParseFullDate(text + "/" + year.ToString(Invariant));
    }

    private static decimal Money(string text)
    {
        if (!Regex.IsMatch(text, @"^[+-]?\$(?:\d+|\d{1,3}(?:,\d{3})+)\.\d{2}$"))
            throw new InvalidDataException("Invalid statement amount.");
        return decimal.Parse(text.Replace("$", ""), NumberStyles.AllowLeadingSign | NumberStyles.AllowThousands |
            NumberStyles.AllowDecimalPoint, Invariant);
    }
}
