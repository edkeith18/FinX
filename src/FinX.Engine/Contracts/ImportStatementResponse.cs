namespace FinX.Engine.Contracts;

public sealed record ImportStatementResponse(
    int StatementId,
    int AccountId,
    int TransactionCount);
