using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinX.Engine.Contracts;

namespace FinX.Engine.Tests;

public class StatementUploaderTests
{
    private static readonly ImportStatementRequest Request = new(
        new("Test Bank", "Card", AccountIdentification.Present("**TEST"), new(2030, 1, 31),
            10m, 5m, [new(null, new(2030, 1, 4), "Payment", -5m)]), "test.pdf");

    [Fact]
    public async Task PostsSharedRequestAndReturnsIdsAndCount()
    {
        var expected = new ImportStatementResponse(42, 17, 1);
        using var client = CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(expected), out var handler);
        Assert.Equal(expected, await StatementUploader.UploadAsync(client, Request));
        Assert.Equal(1, handler.Calls);
        Assert.Equal(Request.FileName, handler.Input!.FileName);
        Assert.Equal(StatementHasher.Compute(Request.Statement), StatementHasher.Compute(handler.Input.Statement));
    }

    [Theory]
    [InlineData(409, "duplicate_statement")]
    [InlineData(409, "ending_date_conflict")]
    [InlineData(400, "identifier_required")]
    public async Task PreservesFunctionRejectionWithoutRetry(int status, string code)
    {
        using var client = CreateClient((HttpStatusCode)status,
            JsonSerializer.Serialize(new { code, message = "Rejected." }), out var handler);
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => StatementUploader.UploadAsync(client, Request));
        Assert.Equal((HttpStatusCode)status, error.StatusCode);
        Assert.Equal($"{code}: Rejected.", error.Message);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(500)]
    [InlineData(409)]
    public async Task DoesNotExposeHostErrorBody(int status)
    {
        using var client = CreateClient((HttpStatusCode)status, "private details", out _);
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => StatementUploader.UploadAsync(client, Request));
        Assert.Equal((HttpStatusCode)status, error.StatusCode);
        Assert.DoesNotContain("private details", error.Message);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("not JSON")]
    public async Task RejectsMissingOrMalformedResult(string body)
    {
        using var client = CreateClient(HttpStatusCode.OK, body, out _);
        await Assert.ThrowsAsync<JsonException>(() => StatementUploader.UploadAsync(client, Request));
    }

    private static HttpClient CreateClient(HttpStatusCode status, string body, out Handler handler)
    {
        handler = new Handler(status, body);
        return new(handler) { BaseAddress = new Uri("https://example.invalid") };
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public ImportStatementRequest? Input { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://example.invalid/api/statements/import", request.RequestUri!.AbsoluteUri);
            Input = await request.Content!.ReadFromJsonAsync<ImportStatementRequest>(token);
            return new(status) { Content = new StringContent(body) };
        }
    }
}
