using System.Data;
using System.Globalization;
using System.Net;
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
    [Function("GetHelloWorld")]
    public async Task<HttpResponseData> Run(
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

        var server = configuration["FinXSqlServer"];
        var database = configuration["FinXSqlDatabase"];
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(database))
        {
            logger.LogError("The FinX SQL server or database application setting is missing.");
            return request.CreateResponse(HttpStatusCode.InternalServerError);
        }

        try
        {
            var connectionString = new SqlConnectionStringBuilder
            {
                DataSource = server,
                InitialCatalog = database,
                Authentication = SqlAuthenticationMethod.ActiveDirectoryManagedIdentity,
                Encrypt = SqlConnectionEncryptOption.Mandatory,
                TrustServerCertificate = false
            };

            await using var connection = new SqlConnection(connectionString.ConnectionString);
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
}
