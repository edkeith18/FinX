using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinX.Engine;
using FinX.Engine.Contracts;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Data.SqlClient;
using static FinX.Functions.ImportStatementFunction;

namespace FinX.Functions.Tests;

public class ImportStatementTests
{
    private static readonly StatementTransaction Purchase =
        new(new DateOnly(2029, 12, 31), new(2030, 1, 2), "Café 'A' \"test\"", 10.1234m);

    private static readonly Statement Sample = new("Synthetic Bank", "Synthetic Card",
        AccountIdentification.Present("00**-TEST"), new(2030, 1, 31), 1m, 16.2468m,
        [Purchase, Purchase, new(null, new(2030, 1, 3), "Payment", -5m)]);

    private static ImportStatementRequest Request(Statement statement) => new(statement, "sample.pdf");

    [Fact]
    public void RouteRequiresFunctionAuthorizationAndPost()
    {
        var parameter = typeof(ImportStatementFunction).GetMethod(nameof(ImportStatementFunction.Run))!.GetParameters()[0];
        var trigger = Assert.Single(parameter.GetCustomAttributes(typeof(HttpTriggerAttribute), false));
        var http = Assert.IsType<HttpTriggerAttribute>(trigger);
        Assert.Equal(AuthorizationLevel.Function, http.AuthLevel);
        Assert.Equal("statements/import", http.Route);
        Assert.Equal("post", Assert.Single(http.Methods!));
    }

    [Fact]
    public void WebRequestCreatesTypedParametersWithServerHashAndOrderedRows()
    {
        var json = JsonSerializer.Serialize(Request(Sample), JsonSerializerOptions.Web);
        var input = JsonSerializer.Deserialize<ImportStatementRequest>(json, InputOptions)!;
        Assert.Null(Validate(input));
        using var connection = new SqlConnection();
        using var command = StatementImportSql.CreateCommand(connection, input);
        var p = command.Parameters;
        Assert.Equal(StatementHasher.Compute(Sample), Assert.IsType<byte[]>(p["@hash"].Value));
        Assert.Equal(Sample.FinancialInstitution, p["@institution"].Value);
        Assert.Equal(Sample.SuggestedAccountName, p["@suggestion"].Value);
        Assert.Equal(Sample.PrimaryAccount.Identifier, p["@identifier"].Value);
        Assert.Equal(Sample.EndingDate, p["@endingDate"].Value);
        Assert.Equal(Sample.PreviousBalance, p["@previous"].Value);
        Assert.Equal(Sample.EndingBalance, p["@ending"].Value);
        Assert.Equal(input.FileName, p["@fileName"].Value);
        Assert.Equal(3, p["@expected"].Value);
        Assert.Equal(SqlDbType.NVarChar, p["@rows"].SqlDbType);
        var rows = JsonSerializer.Deserialize<StatementTransaction[]>((string)p["@rows"].Value);
        Assert.Equal<StatementTransaction>(Sample.Transactions, rows!);
        Assert.DoesNotContain(Purchase.Description, command.CommandText);
    }

    [Theory]
    [InlineData("""{"previousBalance":null}""")]
    [InlineData("""{"transactions":null}""")]
    [InlineData("""{"financialInstitution":null}""")]
    [InlineData("""{"primaryAccount":null}""")]
    [InlineData("""{"statementHash":"client"}""")]
    [InlineData("""{"accountId":1}""")]
    public void RejectsNullRequiredFieldsAndClientOverrides(string patch)
    {
        var json = JsonSerializer.SerializeToNode(Request(Sample), JsonSerializerOptions.Web)!;
        foreach (var field in JsonNode.Parse(patch)!.AsObject())
            json["statement"]![field.Key] = field.Value?.DeepClone();
        Assert.Throws<JsonException>(() => json.Deserialize<ImportStatementRequest>(InputOptions));
    }

    [Fact]
    public void RejectsDuplicatePropertiesAndMissingAmounts()
    {
        var json = JsonSerializer.Serialize(Request(Sample), JsonSerializerOptions.Web);
        var duplicate = json.Insert(1, "\"fileName\":\"other.pdf\",");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ImportStatementRequest>(duplicate, InputOptions));

        var node = JsonNode.Parse(json)!;
        node["statement"]!["transactions"]![0]!.AsObject().Remove("amount");
        Assert.Throws<JsonException>(() => node.Deserialize<ImportStatementRequest>(InputOptions));
    }

    [Fact]
    public void MissingOrAmbiguousIdentifiersCannotCreateAnAccount()
    {
        foreach (var account in new[] { AccountIdentification.Missing, AccountIdentification.Ambiguous })
            Assert.Equal("identifier_required", Validate(Request(Sample with { PrimaryAccount = account }))?.Code);
    }

    [Fact]
    public void RejectsInvalidTextDatesAndSqlPrecisionBeforePersistence()
    {
        Statement[] invalid =
        [
            Sample with { FinancialInstitution = " " },
            Sample with { SuggestedAccountName = new string('x', 101) },
            Sample with { PrimaryAccount = AccountIdentification.Present(new string('x', 101)) },
            Sample with { EndingDate = default },
            Sample with { PreviousBalance = 1.00001m },
            Sample with { EndingBalance = -1_000_000_000_000_000m },
            Sample with { Transactions = [null!] },
            Sample with { Transactions = [Purchase with { Amount = 0.00001m }] },
            Sample with { Transactions = [Purchase with { Description = new string('x', 1001) }] },
            Sample with { Transactions = [Purchase with { PostDate = default }] }
        ];
        foreach (var statement in invalid)
            Assert.Equal("invalid_statement", Validate(Request(statement))?.Code);
        Assert.Equal("invalid_statement", Validate(new(Sample, "../sample.pdf"))?.Code);
    }

    [Fact]
    public void EmptyStatementRequiresUnchangedBalance()
    {
        var empty = Sample with { Transactions = [] };
        Assert.Equal("balance_mismatch", Validate(Request(empty))?.Code);
        Assert.Null(Validate(Request(empty with { EndingBalance = empty.PreviousBalance })));
    }

    [Theory]
    [InlineData(51201, "unknown_account")]
    [InlineData(51202, "ambiguous_account")]
    [InlineData(51203, "duplicate_statement")]
    [InlineData(51204, "ending_date_conflict")]
    [InlineData(2627, "import_conflict")]
    [InlineData(51205, null)]
    public void MapsOnlyKnownConflicts(int number, string? code) =>
        Assert.Equal(code, Conflict(number)?.Code);
}
