-- Initial Azure SQL deployment. Run as one standalone batch.
-- Existing tables are left intact. This is not a migration for schema drift.
IF @@TRANCOUNT <> 0
    THROW 51000, 'Run the financial schema deployment outside any existing transaction.', 1;

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    -- CREATE SCHEMA requires its own batch but participates in this transaction.
    IF SCHEMA_ID(N'Finance') IS NULL
        EXEC(N'CREATE SCHEMA Finance;');

    IF OBJECT_ID(N'Finance.FinancialInstitution', N'U') IS NULL
    BEGIN
        CREATE TABLE Finance.FinancialInstitution
        (
            Id int IDENTITY(1,1) NOT NULL,
            Name nvarchar(100) NOT NULL,
            CONSTRAINT PK_FinancialInstitution PRIMARY KEY (Id),
            CONSTRAINT UQ_FinancialInstitution_Name UNIQUE (Name)
        );
    END;

    IF OBJECT_ID(N'Finance.Account', N'U') IS NULL
    BEGIN
        CREATE TABLE Finance.Account
        (
            Id int IDENTITY(1,1) NOT NULL,
            FinancialInstitutionId int NOT NULL,
            Name nvarchar(100) NOT NULL,
            CONSTRAINT PK_Account PRIMARY KEY (Id),
            CONSTRAINT FK_Account_FinancialInstitution FOREIGN KEY (FinancialInstitutionId)
                REFERENCES Finance.FinancialInstitution (Id)
        );

        CREATE INDEX IX_Account_FinancialInstitutionId ON Finance.Account (FinancialInstitutionId);
    END;

    IF OBJECT_ID(N'Finance.Statement', N'U') IS NULL
    BEGIN
        CREATE TABLE Finance.Statement
        (
            Id int IDENTITY(1,1) NOT NULL,
            AccountId int NOT NULL,
            -- Printed text can be masked, incomplete or shared by multiple accounts.
            AccountIdentifier nvarchar(100) NULL,
            EndingDate date NOT NULL,
            PreviousBalance decimal(19,4) NOT NULL,
            EndingBalance decimal(19,4) NOT NULL,
            FileName nvarchar(255) NOT NULL,
            -- SHA-256 of normalized statement contents, stored as 32 raw bytes.
            StatementHash binary(32) NOT NULL,
            ImportedAt datetime2(3) NOT NULL
                CONSTRAINT DF_Statement_ImportedAt DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_Statement PRIMARY KEY (Id),
            CONSTRAINT FK_Statement_Account FOREIGN KEY (AccountId) REFERENCES Finance.Account (Id),
            CONSTRAINT UQ_Statement_AccountId_StatementHash UNIQUE (AccountId, StatementHash)
        );

        -- The unique key above also supports joins on AccountId.
        -- Find historical identifiers, then scope the matching accounts by institution.
        CREATE INDEX IX_Statement_AccountIdentifier_AccountId ON Finance.Statement (AccountIdentifier, AccountId);
    END;

    IF OBJECT_ID(N'Finance.FinancialTransaction', N'U') IS NULL
    BEGIN
        CREATE TABLE Finance.FinancialTransaction
        (
            Id int IDENTITY(1,1) NOT NULL,
            StatementId int NOT NULL,
            StatementTransactionNumber int NOT NULL,
            SaleDate date NULL,
            PostDate date NOT NULL,
            Description nvarchar(1000) NOT NULL,
            Amount decimal(19,4) NOT NULL,
            CONSTRAINT PK_FinancialTransaction PRIMARY KEY (Id),
            CONSTRAINT FK_FinancialTransaction_Statement FOREIGN KEY (StatementId)
                REFERENCES Finance.Statement (Id),
            CONSTRAINT CK_FinancialTransaction_PositiveOrdinal CHECK (StatementTransactionNumber >= 1),
            -- The leading StatementId also supports joins to Finance.Statement.
            CONSTRAINT UQ_FinancialTransaction_StatementOrdinal UNIQUE (StatementId, StatementTransactionNumber)
        );
    END;

    COMMIT TRANSACTION;
    SELECT N'Financial schema deployment completed. Run verification separately.' AS Result;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
