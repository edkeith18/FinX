using System.Globalization;
using FinX.Engine;

internal static class StatementReport
{
    public static void Write(TextWriter output, Statement statement, int width)
    {
        var account = statement.PrimaryAccount;
        var rows = statement.Transactions;
        output.WriteLine($"Financial institution: {statement.FinancialInstitution}");
        output.WriteLine($"Suggested account name: {statement.SuggestedAccountName}");
        output.WriteLine($"Primary account identifier: {account.Identifier ?? account.Status.ToString()}");
        output.WriteLine($"Statement date: {Date(statement.EndingDate)}");
        output.WriteLine($"Previous balance: {Money(statement.PreviousBalance)}");
        output.WriteLine($"Ending balance: {Money(statement.EndingBalance)}");
        output.WriteLine($"Transactions extracted: {rows.Count}");
        output.WriteLine($"StatementHash: {Convert.ToHexString(StatementHasher.Compute(statement))}");
        output.WriteLine();

        const int dateWidth = 10;
        const string gap = "  ";
        int amountWidth = Math.Max(12, rows.Select(r => Money(r.Amount).Length).DefaultIfEmpty().Max());
        int fixedWidth = 2 * dateWidth + 3 * gap.Length + amountWidth;
        int descriptionWidth = Math.Clamp(width - fixedWidth - 1, 12, 80);

        void Line(string sale, string post, string description, string amount) =>
            output.WriteLine(string.Join(gap, sale.PadRight(dateWidth), post.PadRight(dateWidth),
                description.PadRight(descriptionWidth), amount.PadLeft(amountWidth)));

        Line("Sale Date", "Post Date", "Description", "Amount");
        output.WriteLine(new string('-', fixedWidth + descriptionWidth));
        decimal positive = 0, negative = 0;
        foreach (var row in rows)
        {
            var sale = row.SaleDate is DateOnly date ? Date(date) : "";
            var post = Date(row.PostDate);
            var amount = Money(row.Amount);
            foreach (var part in Wrap(row.Description, descriptionWidth))
            {
                Line(sale, post, part, amount);
                sale = post = amount = "";
            }

            if (row.Amount > 0) positive += row.Amount;
            else negative += row.Amount;
        }

        output.WriteLine();
        output.WriteLine($"Total positive amounts: {Money(positive)}");
        output.WriteLine($"Total negative amounts: {Money(negative)}");
        output.WriteLine($"Net transaction amount: {Money(positive + negative)}");
        output.WriteLine($"Transaction count: {rows.Count}");
    }

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Money(decimal value) => value.ToString("$#,##0.00;-$#,##0.00", CultureInfo.InvariantCulture);

    private static IEnumerable<string> Wrap(string description, int width)
    {
        foreach (var line in description.ReplaceLineEndings("\n").Split('\n'))
        {
            int start = 0;
            while (line.Length - start > width)
            {
                int end = start + width;
                int space = line.LastIndexOf(' ', end, width);
                if (space > start) end = space;
                else if (char.IsHighSurrogate(line[end - 1])) end--;
                yield return line[start..end];
                start = line[end] == ' ' ? end + 1 : end;
            }
            yield return line[start..];
        }
    }
}
