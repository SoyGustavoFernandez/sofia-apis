using System.Text.Json;
using System.Text.Json.Serialization;

namespace SOFIA.Application.Sunat.Contracts;

// One serializer for payloads and answers, nulls are left out of requests
public static class SunatJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
