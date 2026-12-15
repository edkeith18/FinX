using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinX.Engine.Contracts;

namespace FinX.Engine;

public static class StatementUploader
{
    private static readonly JsonSerializerOptions ResponseOptions = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true
    };

    private sealed record ImportError(string Code, string Message);

    public static async Task<ImportStatementResponse> UploadAsync(HttpClient client,
        ImportStatementRequest request, CancellationToken cancellationToken = default)
    {
        // Buffer the JSON so the isolated Function receives a Content-Length.
        using var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(request, JsonSerializerOptions.Web));
        content.Headers.ContentType = new("application/json");
        using var response = await client.PostAsync("/api/statements/import", content, cancellationToken);
        if (response.StatusCode == HttpStatusCode.OK)
            return await response.Content.ReadFromJsonAsync<ImportStatementResponse>(ResponseOptions, cancellationToken)
                ?? throw new JsonException("Missing import response.");

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
        {
            try
            {
                var error = await response.Content.ReadFromJsonAsync<ImportError>(ResponseOptions, cancellationToken);
                if (error != null)
                    throw new HttpRequestException($"{error.Code}: {error.Message}", null, response.StatusCode);
            }
            catch (JsonException)
            {
                // A host or proxy may return a non-JSON error. Never echo the raw body.
            }
        }

        throw new HttpRequestException("Unexpected import response.", null, response.StatusCode);
    }
}
