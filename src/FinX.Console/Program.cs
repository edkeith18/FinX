using FinX.Engine;

const string usage = "Usage: FinX.Console shred <statement.pdf>";
if (args.Length == 0)
{
    Console.WriteLine(usage);
    return;
}

if (args is not ["shred", var path])
{
    Console.Error.WriteLine(usage);
    Environment.ExitCode = 1;
    return;
}

try
{
    using var input = File.OpenRead(path);
    var statement = StatementReader.Read(input);
    var width = Console.IsOutputRedirected ? 100 : Console.WindowWidth;
    StatementReport.Write(Console.Out, statement, width);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
{
    Console.Error.WriteLine(ex is InvalidDataException ? ex.Message : "Cannot open statement file.");
    Environment.ExitCode = 1;
}
