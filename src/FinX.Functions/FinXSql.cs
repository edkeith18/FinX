using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FinX.Functions;

internal static class FinXSql
{
    internal static SqlConnection? CreateConnection(IConfiguration configuration, ILogger logger)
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
