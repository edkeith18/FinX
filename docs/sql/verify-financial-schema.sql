-- Run the entire batch after deployment. No synthetic rows are committed.
-- Identity counters can advance even after rollback.
IF @@TRANCOUNT <> 0
    THROW 51100, 'Run verification outside any existing transaction.', 1;

IF OBJECT_ID(N'Finance.FinancialInstitution', N'U') IS NULL
    OR OBJECT_ID(N'Finance.Account', N'U') IS NULL
    OR OBJECT_ID(N'Finance.Statement', N'U') IS NULL
    OR OBJECT_ID(N'Finance.FinancialTransaction', N'U') IS NULL
    THROW 51101, 'One or more financial tables are missing.', 1;

IF COL_LENGTH(N'Finance.Account', N'AccountIdentifier') IS NOT NULL
    THROW 51104, 'The logical account still contains a statement identifier column.', 1;

-- Expected constraint violations must roll back only their own statement.
DECLARE @restoreAbort bit = CASE WHEN (@@OPTIONS & 16384) = 16384 THEN 1 ELSE 0 END;
SET XACT_ABORT OFF;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @name nvarchar(100) = N'Synthetic ' + CONVERT(nvarchar(36), NEWID());
    DECLARE @hash binary(32) = HASHBYTES('SHA2_256', @name);
    DECLARE @identifier nvarchar(100) = N'00XX-TEST';

    INSERT Finance.FinancialInstitution (Name) VALUES (@name);
    DECLARE @institution int = SCOPE_IDENTITY();

    INSERT Finance.Account (FinancialInstitutionId, Name)
    VALUES (@institution, N'Synthetic A');
    DECLARE @account int = SCOPE_IDENTITY();

    INSERT Finance.Account (FinancialInstitutionId, Name)
    VALUES (@institution, N'Synthetic B');
    DECLARE @secondAccount int = SCOPE_IDENTITY();

    INSERT Finance.Statement (AccountId, AccountIdentifier, EndingDate, PreviousBalance, EndingBalance, FileName, StatementHash)
    VALUES (@account, @identifier, '20300131', 0, 15, N'synthetic-a.pdf', @hash);
    DECLARE @statement int = SCOPE_IDENTITY();

    INSERT Finance.Statement (AccountId, AccountIdentifier, EndingDate, PreviousBalance, EndingBalance, FileName, StatementHash)
    VALUES (@secondAccount, @identifier, '20300131', 0, 1, N'synthetic-b.pdf', @hash);
    DECLARE @secondStatement int = SCOPE_IDENTITY();

    IF (SELECT COUNT(DISTINCT AccountId) FROM Finance.Statement
        WHERE AccountId IN (@account, @secondAccount) AND StatementHash = @hash) <> 2
        THROW 51107, 'Both accounts must accept the same statement hash.', 1;

    -- Account A used a different identifier before sharing its current suffix with B.
    DECLARE @historical nvarchar(100) = N'00XX-OLD';
    INSERT Finance.Statement (AccountId, AccountIdentifier, EndingDate, PreviousBalance, EndingBalance, FileName, StatementHash)
    VALUES
        (@account, NULL, '20291031', 0, 0, N'missing.pdf', HASHBYTES('SHA2_256', @name + N'C')),
        (@account, @historical, '20291130', 0, 0, N'nov.pdf', HASHBYTES('SHA2_256', @name + N'D')),
        (@account, @historical, '20291231', 0, 0, N'dec.pdf', HASHBYTES('SHA2_256', @name + N'E'));

    IF (SELECT COUNT(DISTINCT StatementHash) FROM Finance.Statement WHERE AccountId = @account) <> 4
        THROW 51108, 'Expected four distinct statement hashes for account A.', 1;

    IF NOT EXISTS (SELECT 1 FROM Finance.Statement WHERE AccountId = @account AND AccountIdentifier IS NULL)
        THROW 51105, 'Missing statement identifier did not round-trip as NULL.', 1;

    IF (SELECT COUNT(DISTINCT s.AccountId)
        FROM Finance.Statement AS s
        JOIN Finance.Account AS a ON a.Id = s.AccountId
        WHERE a.FinancialInstitutionId = @institution AND s.AccountIdentifier = @identifier) <> 2
        THROW 51102, 'Shared statement identifier did not match both accounts.', 1;

    IF NOT EXISTS
    (
        SELECT 1
        FROM Finance.Statement AS s
        JOIN Finance.Account AS a ON a.Id = s.AccountId
        WHERE a.FinancialInstitutionId = @institution AND s.AccountIdentifier = @historical
        GROUP BY a.FinancialInstitutionId
        HAVING COUNT(*) = 2 AND COUNT(DISTINCT s.AccountId) = 1 AND MIN(s.AccountId) = @account
    )
        THROW 51106, 'Repeated historical identifier did not resolve to account A alone.', 1;

    INSERT Finance.FinancialTransaction
        (StatementId, StatementTransactionNumber, SaleDate, PostDate, Description, Amount)
    VALUES
        (@statement, 1, '20300101', '20300102', N'Synthetic purchase', 10),
        (@statement, 2, '20300101', '20300102', N'Synthetic purchase', 10),
        (@statement, 3, NULL, '20300103', N'Synthetic payment', -5),
        (@secondStatement, 1, '20300101', '20300102', N'Synthetic purchase', 1);

    IF NOT EXISTS
    (
        SELECT s.Id
        FROM Finance.FinancialInstitution AS i
        JOIN Finance.Account AS a ON a.FinancialInstitutionId = i.Id
        JOIN Finance.Statement AS s ON s.AccountId = a.Id
        JOIN Finance.FinancialTransaction AS t ON t.StatementId = s.Id
        WHERE i.Name = @name AND a.Id = @account AND s.Id = @statement
          AND s.StatementHash = @hash AND s.ImportedAt IS NOT NULL
        GROUP BY s.Id, s.PreviousBalance, s.EndingBalance
        HAVING COUNT(*) = 3 AND s.PreviousBalance + SUM(t.Amount) = s.EndingBalance
           AND COUNT(CASE WHEN t.StatementTransactionNumber IN (1, 2)
                          AND t.Description = N'Synthetic purchase' AND t.Amount = 10 THEN 1 END) = 2
           AND COUNT(CASE WHEN t.StatementTransactionNumber = 3
                          AND t.SaleDate IS NULL AND t.Amount = -5 THEN 1 END) = 1
    )
        THROW 51103, 'Synthetic financial hierarchy failed verification.', 1;

    BEGIN TRY
        UPDATE Finance.Statement SET StatementHash = @hash
        WHERE AccountId = @account AND EndingDate = '20291231';
        THROW 51110, 'Expected UQ_Statement_AccountId_StatementHash to reject the update.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 2627 OR CHARINDEX(N'UQ_Statement_AccountId_StatementHash', ERROR_MESSAGE()) = 0
            THROW;
    END CATCH;

    BEGIN TRY
        UPDATE Finance.FinancialTransaction SET StatementTransactionNumber = 1
        WHERE StatementId = @statement AND StatementTransactionNumber = 2;
        THROW 51111, 'Expected UQ_FinancialTransaction_StatementOrdinal to reject the update.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 2627 OR CHARINDEX(N'UQ_FinancialTransaction_StatementOrdinal', ERROR_MESSAGE()) = 0
            THROW;
    END CATCH;

    BEGIN TRY
        UPDATE Finance.FinancialTransaction SET StatementTransactionNumber = 0
        WHERE StatementId = @statement AND StatementTransactionNumber = 1;
        THROW 51112, 'Expected CK_FinancialTransaction_PositiveOrdinal to reject the update.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547 OR CHARINDEX(N'CK_FinancialTransaction_PositiveOrdinal', ERROR_MESSAGE()) = 0
            THROW;
    END CATCH;

    BEGIN TRY
        UPDATE Finance.Account SET FinancialInstitutionId = -1 WHERE Id = @account;
        THROW 51113, 'Expected FK_Account_FinancialInstitution to reject the update.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547 OR CHARINDEX(N'FK_Account_FinancialInstitution', ERROR_MESSAGE()) = 0
            THROW;
    END CATCH;

    BEGIN TRY
        UPDATE Finance.Statement SET AccountId = -1 WHERE Id = @statement;
        THROW 51114, 'Expected FK_Statement_Account to reject the update.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547 OR CHARINDEX(N'FK_Statement_Account', ERROR_MESSAGE()) = 0
            THROW;
    END CATCH;

    BEGIN TRY
        UPDATE Finance.FinancialTransaction SET StatementId = -1 WHERE StatementId = @statement;
        THROW 51115, 'Expected FK_FinancialTransaction_Statement to reject the update.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547 OR CHARINDEX(N'FK_FinancialTransaction_Statement', ERROR_MESSAGE()) = 0
            THROW;
    END CATCH;

    IF XACT_STATE() <> 1
        THROW 51120, 'Unexpected transaction state during verification.', 1;

    ROLLBACK TRANSACTION;
    IF @restoreAbort = 1 SET XACT_ABORT ON;
    SELECT N'PASS: financial schema verified. Synthetic rows rolled back.' AS Result;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    IF @restoreAbort = 1 SET XACT_ABORT ON;
    THROW;
END CATCH;
