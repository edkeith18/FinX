using System.Text;
using System.Text.Json.Serialization;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace FinX.Engine;

public enum AccountIdentifierStatus { Missing, Present, Ambiguous }

/// <summary>Printed primary account evidence only. Never a unique account key.</summary>
[JsonConverter(typeof(AccountIdentificationJsonConverter))]
public sealed record AccountIdentification
{
    public AccountIdentifierStatus Status { get; }
    public string? Identifier { get; }

    private AccountIdentification(AccountIdentifierStatus status, string? identifier)
    {
        Status = status;
        Identifier = identifier;
    }

    public static AccountIdentification Missing { get; } = new(AccountIdentifierStatus.Missing, null);
    public static AccountIdentification Ambiguous { get; } = new(AccountIdentifierStatus.Ambiguous, null);

    public static AccountIdentification Present(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        return new(AccountIdentifierStatus.Present, identifier);
    }

    // Avoid including the printed identifier in generated record diagnostics.
    public override string ToString() => Status.ToString();
}

public sealed record Statement(string FinancialInstitution, string SuggestedAccountName,
    [property: JsonRequired] AccountIdentification PrimaryAccount,
    DateOnly EndingDate, decimal PreviousBalance,
    decimal EndingBalance, IReadOnlyList<StatementTransaction> Transactions)
{
    public bool BalancesReconcile() =>
        PreviousBalance + NetAmount() == EndingBalance;

    public decimal NetAmount() => Transactions.Sum(row => row.Amount);
    public decimal PositiveTotal() => Transactions.Where(row => row.Amount > 0).Sum(row => row.Amount);
    public decimal NegativeTotal() => Transactions.Where(row => row.Amount < 0).Sum(row => row.Amount);
}

public sealed record StatementTransaction(DateOnly? SaleDate, DateOnly PostDate, string Description, decimal Amount);

internal interface IStatementShredder
{
    bool CanHandle(PdfDocument document);
    /// <summary>
    /// Supply the canonical institution and a suggested account name for the recognized format.
    /// Extract the primary account identifier or report missing or ambiguous evidence.
    /// </summary>
    Statement Shred(PdfDocument document);
}

public static class StatementReader
{
    private static readonly IStatementShredder[] Shredders = [new CostcoVisaShredder()];

    public static Statement Read(Stream pdf)
    {
        try
        {
            using var document = PdfDocument.Open(pdf);
            var matches = Shredders.Where(s => s.CanHandle(document)).ToArray();
            if (matches.Length != 1)
                throw new InvalidDataException("Unsupported or ambiguous statement format.");

            return matches[0].Shred(document);
        }
        catch (Exception ex) when (ex is not (InvalidDataException or OutOfMemoryException or OperationCanceledException))
        {
            throw new InvalidDataException("Unable to read the statement PDF.", ex);
        }
    }
}

// PdfPig can split a printed word into individual glyphs. Rebuild each column
// in reading order, retaining explicit spaces and gaps between positioned words.
internal sealed class PdfLine(double baseline, IEnumerable<Letter> letters)
{
    public double Baseline { get; } = baseline;

    public static PdfLine[] Read(Page page) => page.Letters
        .GroupBy(l => Math.Round(l.StartBaseLine.Y))
        .OrderByDescending(group => group.Key)
        .Select(group => new PdfLine(group.Key, group.OrderBy(l => l.StartBaseLine.X).ToArray()))
        .ToArray();

    public string Text(double left = 0, double right = double.MaxValue)
    {
        var text = new StringBuilder();
        double end = 0;
        foreach (var letter in letters)
        {
            var x = letter.StartBaseLine.X;
            if (x < left || x >= right) continue;
            if (x - end > 1.5) text.Append(' ');
            text.Append(letter.Value);
            end = letter.EndBaseLine.X;
        }
        return string.Join(' ', text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
