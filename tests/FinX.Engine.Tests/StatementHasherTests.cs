using System.Globalization;

namespace FinX.Engine.Tests;

public class StatementHasherTests
{
    private const string Expected = "B53F17D29B3908A1849706F6F1FE554102B0C1D003D24C6D8B2FD5772637D37F";

    private static Statement Sample()
    {
        var purchase = new StatementTransaction(new DateOnly(2030, 1, 1), new(2030, 1, 2), " Café|☕ ", 10.00m);
        return new("Synthetic", "Card", AccountIdentification.Present("00**-X"),
            new(2030, 1, 31), -5.25m, 12.75m,
            [purchase, purchase, new(null, new(2030, 1, 3), "Credit", -2m)]);
    }

    private static string Hash(Statement statement) => Convert.ToHexString(StatementHasher.Compute(statement));

    [Fact]
    public void MatchesFixedVectorAcrossInstancesAndRepeatedCalls()
    {
        var s = Sample();
        Assert.Equal(Expected, Hash(s));
        Assert.Equal(Expected, Hash(s));
        Assert.Equal(Expected, Hash(Sample()));
        Assert.Equal(Expected, Hash(s with { SuggestedAccountName = "Another name" }));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("ar-SA")]
    [InlineData("th-TH")]
    public void CultureDoesNotChangeBytes(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(Expected, Hash(Sample()));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void IgnoresScaleButPreservesFullPrecision()
    {
        var s = Sample();
        var p = s.Transactions[0];
        Assert.Equal(Expected, Hash(s with
        {
            PreviousBalance = -5.2500m, EndingBalance = 12.750m,
            Transactions = [p with { Amount = 10m }, p with { Amount = 10.0m }, s.Transactions[2]]
        }));
        Assert.NotEqual(Hash(s with { EndingBalance = 1m }),
            Hash(s with { EndingBalance = 1.0000000000000000000000000001m }));
        Assert.NotEqual(Hash(s with { EndingBalance = decimal.MaxValue }),
            Hash(s with { EndingBalance = decimal.MaxValue - 1 }));
    }

    [Fact]
    public void IncludesEveryStatementField()
    {
        var s = Sample();
        Assert.NotEqual(Expected, Hash(s with { FinancialInstitution = "Other" }));
        Assert.NotEqual(Expected, Hash(s with { PrimaryAccount = AccountIdentification.Present("0**-X") }));
        Assert.NotEqual(Expected, Hash(s with { PrimaryAccount = AccountIdentification.Present("00XX-X") }));
        Assert.NotEqual(Expected, Hash(s with { EndingDate = s.EndingDate.AddDays(1) }));
        Assert.NotEqual(Expected, Hash(s with { PreviousBalance = 0 }));
        Assert.NotEqual(Expected, Hash(s with { EndingBalance = 0 }));
    }

    [Fact]
    public void IncludesEveryFieldOfRepeatedRowsAndPreservesOrder()
    {
        var s = Sample();
        var p = s.Transactions[0];
        var c = s.Transactions[2];
        string ChangeSecond(StatementTransaction row) => Hash(s with { Transactions = [p, row, c] });
        Assert.NotEqual(Expected, ChangeSecond(p with { SaleDate = null }));
        Assert.NotEqual(Expected, ChangeSecond(p with { PostDate = p.PostDate.AddDays(1) }));
        Assert.NotEqual(Expected, ChangeSecond(p with { Description = p.Description.Trim() }));
        Assert.NotEqual(Expected, ChangeSecond(p with { Amount = -10m }));
        Assert.NotEqual(Expected, Hash(s with { Transactions = [p, c, p] }));
        Assert.NotEqual(Expected, Hash(s with { Transactions = [p, c] }));
        Assert.NotEqual(Expected, Hash(s with { Transactions = [p, p, p, c] }));
    }

    [Fact]
    public void NullIdentifiersAndEmptyStatementsAreStable()
    {
        var s = Sample() with { PrimaryAccount = AccountIdentification.Missing, Transactions = [] };
        Assert.Equal(Hash(s), Hash(s));
        Assert.Equal(Hash(s), Hash(s with { PrimaryAccount = AccountIdentification.Ambiguous }));
        Assert.NotEqual(Hash(s), Hash(s with { PrimaryAccount = AccountIdentification.Present("null") }));
        Assert.NotEqual(Hash(s), Hash(s with { Transactions = [Sample().Transactions[2]] }));
    }

    [Fact]
    public void LengthPrefixesSeparateFieldsEvenWithEmbeddedDelimiters()
    {
        var s = Sample();
        var a = s with { FinancialInstitution = "A|B", PrimaryAccount = AccountIdentification.Present("|C") };
        var b = s with { FinancialInstitution = "A", PrimaryAccount = AccountIdentification.Present("|B|C") };
        Assert.NotEqual(Hash(a), Hash(b));
    }
}
