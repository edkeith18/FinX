namespace FinX.Engine.Contracts;

public sealed record ImportStatementRequest(
    Statement Statement,
    string FileName);
