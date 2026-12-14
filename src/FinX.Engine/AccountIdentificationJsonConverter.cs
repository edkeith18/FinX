using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinX.Engine;

internal sealed class AccountIdentificationJsonConverter : JsonConverter<AccountIdentification>
{
    // Require an explicit status so an omitted value cannot silently become Missing.
    private sealed record Evidence([property: JsonRequired] AccountIdentifierStatus Status, string? Identifier);

    public override bool HandleNull => true;

    public override AccountIdentification Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonSerializer.Deserialize<Evidence>(ref reader, options) switch
        {
            { Status: AccountIdentifierStatus.Missing, Identifier: null } => AccountIdentification.Missing,
            { Status: AccountIdentifierStatus.Ambiguous, Identifier: null } => AccountIdentification.Ambiguous,
            { Status: AccountIdentifierStatus.Present, Identifier: string id } when !string.IsNullOrWhiteSpace(id)
                => AccountIdentification.Present(id),
            _ => throw new JsonException("Invalid primary account identification.")
        };
    }

    public override void Write(Utf8JsonWriter writer, AccountIdentification value, JsonSerializerOptions options)
    {
        if (value is null) throw new JsonException("Primary account identification is required.");
        JsonSerializer.Serialize(writer, new Evidence(value.Status, value.Identifier), options);
    }
}
