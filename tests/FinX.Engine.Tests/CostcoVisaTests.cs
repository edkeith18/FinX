using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace FinX.Engine.Tests;

public class CostcoVisaTests
{
    [Fact]
    public void ReadsAcrossNewYearAndKeepsIdenticalPurchases()
    {
        using var input = Fixture();
        var statement = StatementReader.Read(input);
        Assert.Equal("Citibank", statement.FinancialInstitution);
        Assert.Equal("Costco Visa", statement.SuggestedAccountName);
        Assert.Equal(new DateOnly(2027, 1, 15), statement.EndingDate);
        Assert.Equal(50m, statement.PreviousBalance);
        Assert.Equal(20m, statement.EndingBalance);
        Assert.Equal(3, statement.Transactions.Count);
        Assert.Equal(new StatementTransaction(null, new(2026, 12, 22), "PAYMENT, THANK YOU", -50m),
            statement.Transactions[0]);
        var purchase = new StatementTransaction(new(2026, 12, 31), new(2027, 1, 2),
            "TEST SHOP #7, CITY WA\nREFERENCE: A-B\nMORE INFO", 10m);
        Assert.Equal(purchase, statement.Transactions[1]);
        Assert.Equal(purchase, statement.Transactions[2]);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("duplicate summary")]
    [InlineData("missing purchase")]
    [InlineData("bad date")]
    [InlineData("outside period")]
    [InlineData("wrong sign")]
    [InlineData("bad amount")]
    [InlineData("wrong balance")]
    [InlineData("wrong totals")]
    [InlineData("missing boundary")]
    public void RejectsUnsupportedOrInconsistentStatements(string defect)
    {
        using var input = Fixture(defect);
        Assert.Throws<InvalidDataException>(() => StatementReader.Read(input));
    }

    [Fact]
    public void RejectsBrokenPdf()
    {
        using var input = new MemoryStream("%PDF-1.7 broken"u8.ToArray());
        Assert.Throws<InvalidDataException>(() => StatementReader.Read(input));
    }

    [Theory]
    [InlineData("0012")]
    [InlineData("****0012")]
    [InlineData("XXXX-0012")]
    [InlineData("xxxx xxxx 0012")]
    public void PreservesRepeatedPrimaryIdentifierAndIgnoresOtherCards(string printed)
    {
        using var input = Fixture(header: printed, repeated: printed);
        var statement = StatementReader.Read(input);
        Assert.Equal(AccountIdentifierStatus.Present, statement.PrimaryAccount.Status);
        Assert.Equal(printed, statement.PrimaryAccount.Identifier);
        Assert.DoesNotContain(printed, statement.ToString());
    }

    [Theory]
    [InlineData(null, null, AccountIdentifierStatus.Missing)]
    [InlineData("", null, AccountIdentifierStatus.Missing)]
    [InlineData("****", null, AccountIdentifierStatus.Missing)]
    [InlineData("0012", "3456", AccountIdentifierStatus.Ambiguous)]
    [InlineData("0012", "????", AccountIdentifierStatus.Ambiguous)]
    public void NeverFallsBackToCardholderNumbers(string? header, string? repeated, AccountIdentifierStatus expected)
    {
        using var input = Fixture(header: header, repeated: repeated);
        var account = StatementReader.Read(input).PrimaryAccount;
        Assert.Equal(expected, account.Status);
        Assert.Null(account.Identifier);
    }

    [Fact]
    public void ConflictingPaymentSlipPreventsIdentification()
    {
        using var input = Fixture(header: "0012", slip: "3456");
        Assert.Equal(AccountIdentification.Ambiguous, StatementReader.Read(input).PrimaryAccount);
    }

    private static MemoryStream Fixture(string defect = "", string? header = null,
        string? repeated = null, string? slip = null)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(612, 792);
        void Put(int x, int y, string text) => page.AddText(text, 9, new PdfPoint(x, y), font);
        void Total(int y, string label, string value)
        {
            Put(317, y, label);
            Put(540, y, value);
        }

        Put(388, 741, defect == "unknown" ? "Other Card" : "Costco Anywhere Visa Card by Citi");
        if (header != null) Put(300, 729, $"Account number ending in: {header}");
        if (slip != null) Put(34, 124, $"Account number ending in {slip}");
        Put(34, 689, "Billing Period: 12/16/26-01/15/27");
        Put(34, 664, "New balance as of 01/15/27:");
        Put(234, 664, "$20.00");
        Total(577, "Previous balance", defect == "wrong balance" ? "$51.00" : "$50.00");
        Total(563, "Payments", "-$50.00");
        Total(548, "Credits", "-$0.00");
        Total(534, "Purchases", defect == "wrong totals" ? "+$21.00" : "+$20.00");
        Total(519, "Cash advances", "+$0.00");
        Total(505, "Fees", "+$0.00");
        Total(491, "Interest", "+$0.00");
        Total(475, "New balance", "$20.00");
        builder.AddPage(612, 792);
        page = builder.AddPage(612, 792);
        if (repeated != null) Put(300, 729, $"Account number ending in: {repeated}");
        Put(480, 678, "Card ending in 0001");
        Put(480, 647, "Card ending in 0002");
        Put(36, 690, "New Charges $20.00");
        if (defect == "duplicate summary") Put(36, 630, "ACCOUNT SUMMARY");
        Put(36, 608, "ACCOUNT SUMMARY");
        Put(36, 594, "Sale");
        Put(99, 594, "Post");
        Put(36, 585, "Date");
        Put(99, 585, "Date");
        Put(162, 583, "Description");
        Put(547, 583, "Amount");
        Put(36, 569, "Payments, Credits and Adjustments");
        Put(99, 554, "12/22");
        Put(162, 554, "PAYMENT, THANK YOU");
        Put(535, 554, defect == "wrong sign" ? "$50.00" : "-$50.00");
        Put(36, 516, "TEST CARDHOLDER");
        Put(36, 504, "Standard Purchases");
        foreach (int y in new[] { 492, 442 })
        {
            if (defect == "missing purchase" && y == 442) continue;
            Put(36, y, defect == "bad date" ? "12/32" : "12/31");
            Put(99, y, defect == "outside period" ? "02/02" : "01/02");
            Put(162, y, "TEST SHOP #7, CITY WA");
            Put(540, y, defect == "bad amount" ? "$10.0" : "$10.00");
            Put(162, y - 12, "REFERENCE: A-B");
            Put(162, y - 24, "MORE INFO");
        }
        if (defect != "missing boundary") Put(36, 252, "Fees Charged");
        Put(36, 236, "TOTAL FEES FOR THIS PERIOD");
        Put(540, 236, "$0.00");
        return new MemoryStream(builder.Build());
    }
}
