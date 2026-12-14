using System.Text.Json;
using FinX.Engine.Contracts;

namespace FinX.Engine.Tests;

public class ImportStatementContractTests
{
    [Theory]
    [InlineData(AccountIdentifierStatus.Missing)]
    [InlineData(AccountIdentifierStatus.Ambiguous)]
    [InlineData(AccountIdentifierStatus.Present)]
    public void RequestPreservesStatementAndHash(AccountIdentifierStatus status)
    {
        var account = status switch
        {
            AccountIdentifierStatus.Missing => AccountIdentification.Missing,
            AccountIdentifierStatus.Ambiguous => AccountIdentification.Ambiguous,
            _ => AccountIdentification.Present("00**-TEST")
        };
        var purchase = new StatementTransaction(new DateOnly(2029, 12, 31), new(2030, 1, 2), " Café \"A\" ", 10.25m);
        var statement = new Statement("Synthetic Bank", "Test card", account, new(2030, 1, 31),
            100.1234m, 115.6234m, [purchase, purchase, new(null, new(2030, 1, 3), "Payment", -5m)]);
        var request = new ImportStatementRequest(statement, "synthetic.pdf");

        foreach (var options in new[] { JsonSerializerOptions.Default, JsonSerializerOptions.Web })
        {
            var copy = RoundTrip(request, options);
            Assert.Equal(request.FileName, copy.FileName);
            var actual = copy.Statement;
            Assert.Equal(statement.FinancialInstitution, actual.FinancialInstitution);
            Assert.Equal(statement.SuggestedAccountName, actual.SuggestedAccountName);
            Assert.Equal(status, actual.PrimaryAccount.Status);
            Assert.Equal(account.Identifier, actual.PrimaryAccount.Identifier);
            Assert.Equal(statement.EndingDate, actual.EndingDate);
            Assert.Equal(statement.PreviousBalance, actual.PreviousBalance);
            Assert.Equal(statement.EndingBalance, actual.EndingBalance);
            Assert.Equal<StatementTransaction>(statement.Transactions, actual.Transactions);
            Assert.Equal(StatementHasher.Compute(statement), StatementHasher.Compute(actual));
        }
    }

    [Fact]
    public void ResponsePreservesIdsAndCount()
    {
        var response = new ImportStatementResponse(42, 17, 3);
        Assert.Equal(response, RoundTrip(response, JsonSerializerOptions.Default));
        Assert.Equal(response, RoundTrip(response, JsonSerializerOptions.Web));
    }

    [Fact]
    public void OmittedPrimaryAccountCannotBypassEvidenceValidation()
    {
        const string json = """
            {"Statement":{"FinancialInstitution":"Synthetic","SuggestedAccountName":"Test",
             "EndingDate":"2030-01-31","PreviousBalance":0,"EndingBalance":0,"Transactions":[]},
             "FileName":"synthetic.pdf"}
            """;
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ImportStatementRequest>(json));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"Status":99}""")]
    [InlineData("""{"Status":1,"Identifier":null}""")]
    [InlineData("""{"Status":1,"Identifier":"  "}""")]
    [InlineData("""{"Status":0,"Identifier":"TEST"}""")]
    [InlineData("""{"Status":2,"Identifier":"TEST"}""")]
    public void RejectsInvalidAccountEvidence(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AccountIdentification>(json));
    }

    private static T RoundTrip<T>(T value, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, options), options)!;
}
