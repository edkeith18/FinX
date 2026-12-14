using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinX.Engine;
using FinX.Engine.Contracts;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FinX.Functions;

public sealed class ImportStatementFunction(
    IConfiguration configuration,
    ILogger<ImportStatementFunction> logger)
{
    internal static readonly JsonSerializerOptions InputOptions = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict
    };

    [Function("ImportStatement")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "statements/import")]
        HttpRequestData request, CancellationToken cancellationToken)
    {
        ImportStatementRequest? input;
        try
        {
            input = await JsonSerializer.DeserializeAsync<ImportStatementRequest>(
                request.Body, InputOptions, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return await Error(HttpStatusCode.BadRequest, "invalid_request", "Invalid statement import JSON.");
        }

        if (input is null)
            return await Error(HttpStatusCode.BadRequest, "invalid_request", "A statement import request is required.");
        if (Validate(input) is { } problem)
            return await Error(HttpStatusCode.BadRequest, problem.Code, problem.Message);

        ImportStatementResponse result;
        try
        {
            await using var connection = FinXSql.CreateConnection(configuration, logger);
            if (connection is null)
                return await Error(HttpStatusCode.InternalServerError, "import_failed", "Statement import is unavailable.");

            result = await StatementImportSql.SaveAsync(connection, input, cancellationToken);
        }
        catch (SqlException ex) when (Conflict(ex.Number) is { } conflict)
        {
            return await Error(HttpStatusCode.Conflict, conflict.Code, conflict.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // SQL exception text may contain keys, identifiers or truncated financial data.
            logger.LogError("Statement import failed ({Type}, SQL number {Number}).",
                ex.GetType().Name, (ex as SqlException)?.Number);
            return await Error(HttpStatusCode.InternalServerError, "import_failed", "Could not complete statement import.");
        }

        var response = request.CreateResponse(HttpStatusCode.OK);
        await response.WriteAsJsonAsync(result, cancellationToken);
        return response;

        async Task<HttpResponseData> Error(HttpStatusCode status, string code, string message)
        {
            var error = request.CreateResponse(status);
            await error.WriteAsJsonAsync(new { code, message }, cancellationToken);
            return error;
        }
    }

    internal static (string Code, string Message)? Conflict(int number) => number switch
    {
        51201 => ("unknown_account", "No existing account matches this identifier."),
        51202 => ("ambiguous_account", "More than one account matches this identifier."),
        51203 => ("duplicate_statement", "This statement has already been imported."),
        51204 => ("ending_date_conflict", "Another statement exists for this account and ending date."),
        2627 or 2601 => ("import_conflict", "The import conflicts with an existing record."),
        _ => null
    };

    internal static (string Code, string Message)? Validate(ImportStatementRequest input)
    {
        if (!ValidFields(input))
            return ("invalid_statement", "Check required fields, lengths, dates and decimal precision.");

        if (input.Statement.PrimaryAccount.Status != AccountIdentifierStatus.Present)
            return ("identifier_required", "A single primary account identifier is required.");

        if (!input.Statement.BalancesReconcile())
            return ("balance_mismatch", "Transactions do not reconcile with the statement balances.");

        return null;
    }

    private static bool ValidFields(ImportStatementRequest input)
    {
        static bool Text(string? text, int limit) => !string.IsNullOrWhiteSpace(text) && text.Length <= limit;
        static bool Money(decimal value) => value is > -1_000_000_000_000_000m and < 1_000_000_000_000_000m
            && decimal.Round(value, 4) == value;

        var s = input.Statement;
        return Text(input.FileName, 255) && input.FileName.IndexOfAny(['/', '\\', '\0']) < 0
            && Text(s.FinancialInstitution, 100) && Text(s.SuggestedAccountName, 100)
            && s.PrimaryAccount.Identifier is not { Length: > 100 }
            && s.EndingDate != default && Money(s.PreviousBalance) && Money(s.EndingBalance)
            && s.Transactions.All(row => row is not null && row.PostDate != default
                && row.SaleDate != DateOnly.MinValue && Text(row.Description, 1000) && Money(row.Amount));
    }
}
