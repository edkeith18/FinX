using FinX.Engine;
using Microsoft.Data.SqlClient;

System.Console.WriteLine($"FinX Engine {EngineInfo.Version}");
System.Console.WriteLine("Azure SQL Hello World experiment");

var database = new HelloWorldDatabase();

while (true)
{
    System.Console.WriteLine();
    System.Console.WriteLine("[N]ew message  [R]etrieve by ID  [Q]uit");
    System.Console.Write("Choose an option: ");

    var choice = System.Console.ReadLine()?.Trim();
    if (choice is null || choice.Equals("q", StringComparison.OrdinalIgnoreCase))
    {
        break;
    }

    try
    {
        if (choice.Equals("n", StringComparison.OrdinalIgnoreCase))
        {
            await InsertMessageAsync(database);
        }
        else if (choice.Equals("r", StringComparison.OrdinalIgnoreCase))
        {
            await RetrieveMessageAsync(database);
        }
        else
        {
            System.Console.WriteLine("Please choose N, R, or Q.");
        }
    }
    catch (SqlException exception)
    {
        System.Console.WriteLine($"Database error: {exception.Message}");
        System.Console.WriteLine("Check your Entra sign-in, database permissions, and Azure SQL firewall access.");
    }
    catch (Exception exception)
    {
        System.Console.WriteLine($"Could not connect to Azure SQL: {exception.Message}");
        System.Console.WriteLine("Sign in with Azure CLI (az login) or configure another supported Entra credential provider.");
    }
}

static async Task InsertMessageAsync(HelloWorldDatabase database)
{
    System.Console.Write("Enter a message (up to 500 characters): ");
    var message = System.Console.ReadLine();
    if (message is null)
    {
        System.Console.WriteLine("No message was entered.");
        return;
    }

    if (message.Length > 500)
    {
        System.Console.WriteLine("The message must be 500 characters or fewer.");
        return;
    }

    var id = await database.InsertMessageAsync(message);
    var savedMessage = await database.GetMessageAsync(id);

    if (savedMessage is null)
    {
        System.Console.WriteLine($"The message was inserted with ID {id}, but could not be read back.");
        return;
    }

    System.Console.WriteLine($"Saved and retrieved record {savedMessage.Id}: {savedMessage.Message}");
}

static async Task RetrieveMessageAsync(HelloWorldDatabase database)
{
    System.Console.Write("Enter the saved record ID: ");
    var idInput = System.Console.ReadLine();
    if (!int.TryParse(idInput, out var id) || id <= 0)
    {
        System.Console.WriteLine("Enter a positive integer ID.");
        return;
    }

    var record = await database.GetMessageAsync(id);
    if (record is null)
    {
        System.Console.WriteLine($"No HelloWorld record was found with ID {id}.");
        return;
    }

    System.Console.WriteLine($"Record {record.Id}: {record.Message}");
}

internal sealed class HelloWorldDatabase
{
    private const string ConnectionString =
        "Server=tcp:finx-sql.database.windows.net,1433;" +
        "Database=FinX;" +
        "Authentication=Active Directory Default;" +
        "Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;";

    public async Task<int> InsertMessageAsync(string message)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(
            "INSERT INTO dbo.HelloWorld (Message) OUTPUT INSERTED.Id VALUES (@Message);",
            connection);
        command.Parameters.Add("@Message", System.Data.SqlDbType.NVarChar, 500).Value = message;

        var result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result);
    }

    public async Task<HelloWorldRecord?> GetMessageAsync(int id)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(
            "SELECT Id, Message FROM dbo.HelloWorld WHERE Id = @Id;",
            connection);
        command.Parameters.Add("@Id", System.Data.SqlDbType.Int).Value = id;

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new HelloWorldRecord(reader.GetInt32(0), reader.GetString(1));
    }
}

internal sealed record HelloWorldRecord(int Id, string Message);
