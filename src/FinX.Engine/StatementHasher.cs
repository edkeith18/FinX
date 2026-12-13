using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FinX.Engine;

/// <summary>Stable statement content digest. See docs/architecture.md for the byte contract.</summary>
public static class StatementHasher
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static byte[] Compute(Statement statement)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Utf8);

        void WriteField(string? value)
        {
            // BinaryWriter writes Int32 little-endian. Write raw bytes, never its string format.
            if (value is null)
            {
                writer.Write(-1);
                return;
            }

            var bytes = Utf8.GetBytes(value);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        WriteField(statement.FinancialInstitution);
        WriteField(statement.PrimaryAccount.Identifier);
        WriteField(Date(statement.EndingDate));
        WriteField(Number(statement.PreviousBalance));
        WriteField(Number(statement.EndingBalance));
        WriteField(statement.Transactions.Count.ToString(Invariant));
        foreach (var row in statement.Transactions)
        {
            WriteField(Date(row.SaleDate));
            WriteField(Date(row.PostDate));
            WriteField(row.Description);
            WriteField(Number(row.Amount));
        }

        return SHA256.HashData(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)));
    }

    private static string? Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", Invariant);

    // Decimal supports at most 28 fractional digits.
    private static string Number(decimal value) => value.ToString("0.############################", Invariant);
}
