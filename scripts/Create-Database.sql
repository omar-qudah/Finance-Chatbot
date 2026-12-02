-- Run against the intended local SQL Server. Never drops or overwrites a database.
-- Example: sqlcmd -S . -E -i scripts/Create-Database.sql -C
IF DB_ID(N'FinanceChatbotDB') IS NULL
    CREATE DATABASE [FinanceChatbotDB];
GO
-- EF Core initializes tables on the first dotnet run; AdvancedImport adds the versioned rule schema.
