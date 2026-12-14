using System.Data;
using System.Text.Json;
using FinX.Engine;
using FinX.Engine.Contracts;
using Microsoft.Data.SqlClient;

namespace FinX.Functions;

internal static class StatementImportSql
{
    internal static async Task<ImportStatementResponse> SaveAsync(
        SqlConnection connection, ImportStatementRequest input, CancellationToken cancellationToken)
    {
        using var command = CreateCommand(connection, input);
        await connection.OpenAsync(cancellationToken);
        // Disposal rolls back any uncommitted work, including on cancellation.
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        command.Transaction = transaction;
        ImportStatementResponse result;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
                throw new InvalidOperationException("Missing statement import result.");

            result = new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2));
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    internal static SqlCommand CreateCommand(SqlConnection connection, ImportStatementRequest input)
    {
        var s = input.Statement;
        var command = connection.CreateCommand();
        command.CommandText = """
            SET NOCOUNT ON;
            SET XACT_ABORT ON;

            DECLARE @institutionId int, @accountId int, @matches int;
            -- Serialize imports for this institution, including the missing-key range.
            SELECT @institutionId = Id FROM Finance.FinancialInstitution WITH (UPDLOCK)
            WHERE Name = @institution;

            IF @institutionId IS NULL
            BEGIN
                INSERT Finance.FinancialInstitution (Name) VALUES (@institution);
                SET @institutionId = SCOPE_IDENTITY();
            END;

            IF NOT EXISTS (SELECT 1 FROM Finance.Account WHERE FinancialInstitutionId = @institutionId)
            BEGIN
                INSERT Finance.Account (FinancialInstitutionId, Name) VALUES (@institutionId, @suggestion);
                SET @accountId = SCOPE_IDENTITY();
            END
            ELSE
            BEGIN
                SELECT @matches = COUNT(DISTINCT a.Id), @accountId = MIN(a.Id)
                FROM Finance.Account AS a
                JOIN Finance.Statement AS s ON s.AccountId = a.Id
                WHERE a.FinancialInstitutionId = @institutionId
                  AND s.AccountIdentifier = @identifier
                  AND CONVERT(varbinary(200), s.AccountIdentifier) = CONVERT(varbinary(200), @identifier);

                IF @matches = 0 THROW 51201, 'Unknown account.', 1;
                IF @matches > 1 THROW 51202, 'Ambiguous account.', 1;
            END;

            IF EXISTS (SELECT 1 FROM Finance.Statement WHERE AccountId = @accountId AND StatementHash = @hash)
                THROW 51203, 'Duplicate statement.', 1;
            IF EXISTS (SELECT 1 FROM Finance.Statement WHERE AccountId = @accountId AND EndingDate = @endingDate)
                THROW 51204, 'Ending date conflict.', 1;

            INSERT Finance.Statement
                (AccountId, AccountIdentifier, EndingDate, PreviousBalance, EndingBalance, FileName, StatementHash)
            VALUES (@accountId, @identifier, @endingDate, @previous, @ending, @fileName, @hash);
            DECLARE @statementId int = SCOPE_IDENTITY();

            INSERT Finance.FinancialTransaction
                (StatementId, StatementTransactionNumber, SaleDate, PostDate, Description, Amount)
            SELECT @statementId, CONVERT(int, j.[key]) + 1, t.SaleDate, t.PostDate, t.Description, t.Amount
            FROM OPENJSON(@rows) AS j
            CROSS APPLY OPENJSON(j.value) WITH (
                SaleDate date 'strict $.SaleDate',
                PostDate date 'strict $.PostDate',
                Description nvarchar(1000) 'strict $.Description',
                Amount decimal(19,4) 'strict $.Amount'
            ) AS t;

            DECLARE @inserted int = @@ROWCOUNT;
            IF @inserted <> @expected THROW 51205, 'Incomplete transaction batch.', 1;
            SELECT @statementId, @accountId, @inserted;
            """;

        var parameters = command.Parameters;
        parameters.Add("@institution", SqlDbType.NVarChar, 100).Value = s.FinancialInstitution;
        parameters.Add("@suggestion", SqlDbType.NVarChar, 100).Value = s.SuggestedAccountName;
        parameters.Add("@identifier", SqlDbType.NVarChar, 100).Value = s.PrimaryAccount.Identifier!;
        parameters.Add("@endingDate", SqlDbType.Date).Value = s.EndingDate;
        parameters.Add(new SqlParameter("@previous", SqlDbType.Decimal) { Precision = 19, Scale = 4, Value = s.PreviousBalance });
        parameters.Add(new SqlParameter("@ending", SqlDbType.Decimal) { Precision = 19, Scale = 4, Value = s.EndingBalance });
        parameters.Add("@fileName", SqlDbType.NVarChar, 255).Value = input.FileName;
        parameters.Add("@hash", SqlDbType.Binary, 32).Value = StatementHasher.Compute(s);
        parameters.Add("@rows", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(s.Transactions);
        parameters.Add("@expected", SqlDbType.Int).Value = s.Transactions.Count;
        return command;
    }
}
