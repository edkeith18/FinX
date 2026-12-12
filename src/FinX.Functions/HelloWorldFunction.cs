using System.Data;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FinX.Functions;

public sealed class HelloWorldFunction(
    IConfiguration configuration,
    ILogger<HelloWorldFunction> logger)
{
    [Function("ReadHelloWorld")]
    public async Task<HttpResponseData> ReadHelloWorld(
        [HttpTrigger(AuthorizationLevel.Function, "get", Route = "hello-world")]
        HttpRequestData request,
        CancellationToken cancellationToken)
    {
        var ids = request.Query.GetValues("id");
        if (ids is not { Length: 1 } ||
            !int.TryParse(ids[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return request.CreateResponse(HttpStatusCode.BadRequest);
        }

        try
        {
            await using var connection = CreateSqlConnection();
            if (connection is null)
            {
                return request.CreateResponse(HttpStatusCode.InternalServerError);
            }

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT CreatedAt, Id, Message FROM dbo.HelloWorld WHERE Id = @Id";
            command.Parameters.Add("@Id", SqlDbType.Int).Value = id;

            await connection.OpenAsync(cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return request.CreateResponse(HttpStatusCode.NotFound);
            }

            var response = request.CreateResponse(HttpStatusCode.OK);
            await response.WriteAsJsonAsync(new
            {
                CreatedAt = reader.GetDateTime(0),
                Id = reader.GetInt32(1),
                Message = reader.GetString(2)
            }, cancellationToken);
            return response;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to read a HelloWorld record.");
            return request.CreateResponse(HttpStatusCode.InternalServerError);
        }
    }

    [Function("CreateHelloWorld")]
    public async Task<HttpResponseData> Create(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "hello-world")]
        HttpRequestData request,
        CancellationToken cancellationToken)
    {
        string? message;
        try
        {
            using var body = await JsonDocument.ParseAsync(request.Body, cancellationToken: cancellationToken);
            if (body.RootElement.ValueKind != JsonValueKind.Object)
            {
                return request.CreateResponse(HttpStatusCode.BadRequest);
            }

            var properties = body.RootElement.EnumerateObject();
            if (!properties.MoveNext() ||
                !properties.Current.NameEquals("message") ||
                properties.Current.Value.ValueKind != JsonValueKind.String)
            {
                return request.CreateResponse(HttpStatusCode.BadRequest);
            }

            message = properties.Current.Value.GetString();
            if (properties.MoveNext() || string.IsNullOrWhiteSpace(message) || message.Length > 500)
            {
                return request.CreateResponse(HttpStatusCode.BadRequest);
            }
        }
        catch (JsonException)
        {
            return request.CreateResponse(HttpStatusCode.BadRequest);
        }
        catch (InvalidOperationException)
        {
            // A JSON string can contain an invalid escaped UTF-16 surrogate.
            return request.CreateResponse(HttpStatusCode.BadRequest);
        }

        try
        {
            await using var connection = CreateSqlConnection();
            if (connection is null)
            {
                return request.CreateResponse(HttpStatusCode.InternalServerError);
            }

            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO dbo.HelloWorld (Message)
                OUTPUT INSERTED.Id, INSERTED.Message, INSERTED.CreatedAt
                VALUES (@Message);
                """;
            command.Parameters.Add("@Message", SqlDbType.NVarChar, 500).Value = message;

            await connection.OpenAsync(cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                logger.LogError("The HelloWorld insert returned no row.");
                return request.CreateResponse(HttpStatusCode.InternalServerError);
            }

            var created = new
            {
                id = reader.GetInt32(0),
                message = reader.GetString(1),
                createdAt = DateTime.SpecifyKind(reader.GetDateTime(2), DateTimeKind.Utc)
            };
            await reader.CloseAsync();

            var response = request.CreateResponse(HttpStatusCode.Created);
            response.Headers.Add("Location", $"/api/hello-world?id={created.id.ToString(CultureInfo.InvariantCulture)}");
            await response.WriteAsJsonAsync(created, cancellationToken);
            return response;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to create a HelloWorld record.");
            return request.CreateResponse(HttpStatusCode.InternalServerError);
        }
    }

    private SqlConnection? CreateSqlConnection()
    {
        var server = configuration["FinXSqlServer"];
        var database = configuration["FinXSqlDatabase"];
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(database))
        {
            logger.LogError("The FinX SQL server or database application setting is missing.");
            return null;
        }

        var connectionString = new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = database,
            Authentication = SqlAuthenticationMethod.ActiveDirectoryManagedIdentity,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = false
        };

        return new SqlConnection(connectionString.ConnectionString);
    }
}
