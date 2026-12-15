using System.Net;
using System.Text.Json;
using FinX.Engine;
using FinX.Engine.Contracts;

const string usage = "Usage: FinX.Console shred <statement.pdf>\n       FinX.Console upload <statement.pdf>";
if (args.Length == 0)
{
    Console.WriteLine(usage);
    return 0;
}

if (args is not ["shred" or "upload", var path])
{
    Console.Error.WriteLine(usage);
    return 1;
}

Statement statement;
try
{
    using var input = File.OpenRead(path);
    statement = StatementReader.Read(input);
    var width = Console.IsOutputRedirected ? 100 : Console.WindowWidth;
    StatementReport.Write(Console.Out, statement, width);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
{
    Console.Error.WriteLine(ex is InvalidDataException ? ex.Message : "Cannot open statement file.");
    return 1;
}

if (args[0] == "shred") return 0;

var key = Environment.GetEnvironmentVariable("FINX_FUNCTION_KEY");
if (!Uri.TryCreate(Environment.GetEnvironmentVariable("FINX_API_URL"), UriKind.Absolute, out var url)
    || url.Scheme != Uri.UriSchemeHttps || url.PathAndQuery != "/" || url.Fragment != "" || url.UserInfo != ""
    || string.IsNullOrWhiteSpace(key) || key.Any(char.IsControl))
{
    Console.Error.WriteLine("Set FINX_API_URL to the Function app HTTPS origin and FINX_FUNCTION_KEY to its import key.");
    return 1;
}

using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = url };
client.DefaultRequestHeaders.Add("x-functions-key", key);
try
{
    var result = await StatementUploader.UploadAsync(client, new(statement, Path.GetFileName(path)));
    Console.WriteLine($"Upload succeeded. Statement ID: {result.StatementId}, Account ID: {result.AccountId}, Transactions inserted: {result.TransactionCount}");
    return 0;
}
catch (HttpRequestException ex) when (ex.StatusCode is { } status)
{
    var detail = status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Check FINX_FUNCTION_KEY and Function access.",
        HttpStatusCode.BadRequest or HttpStatusCode.Conflict => ex.Message,
        _ => "Check the Function deployment and verify import status before retrying."
    };
    Console.Error.WriteLine($"Upload failed (HTTP {(int)status}). {detail}");
}
catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
{
    Console.Error.WriteLine("Upload could not be confirmed. Check connectivity and verify import status before retrying.");
}
return 1;
