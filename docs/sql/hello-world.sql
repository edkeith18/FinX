IF OBJECT_ID(N'dbo.HelloWorld', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.HelloWorld
    (
        Id int IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_HelloWorld PRIMARY KEY,
        Message nvarchar(500) NOT NULL,
        CreatedAt datetime2 NOT NULL
            CONSTRAINT DF_HelloWorld_CreatedAt DEFAULT SYSUTCDATETIME()
    );
END;
GO
