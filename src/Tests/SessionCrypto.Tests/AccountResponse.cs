using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// AccountDataManager::Post, launcher 1.2.8.2416, VA 0x140180840.
// Only the JSON boundary. No assumptions about the binary layout inside data.
internal sealed record AccountResponse(int Code, string Message, string Data)
{
    public static async Task<AccountResponse> ParseAsync(HttpContent content)
    {
        using var stream = await content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected an account response object");

        string StringField(string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()! : string.Empty;

        int code = -1;
        if (root.TryGetProperty("code", out var number) && number.ValueKind == JsonValueKind.Number
            && number.TryGetDecimal(out var n) && n >= int.MinValue && n <= int.MaxValue
            && decimal.Truncate(n) == n)
            code = (int)n;

        string data = StringField("data");
        if (code == 0 && data.Length == 0)
            throw new InvalidDataException("Account response: code=0 but data empty");
        return new(code, StringField("message"), data);
    }

    // Already authenticated plaintext only. Unlike the login callback, arrays stay text.
    public static JsonNode ParseRet(ReadOnlySpan<byte> plaintext)
    {
        if (plaintext.IsEmpty)
            throw new InvalidDataException("Empty plaintext");
        try
        {
            if (JsonNode.Parse(plaintext) is JsonObject obj)
                return obj;
        }
        catch (JsonException) { /* The account callback also accepts plain text. */ }
        return JsonValue.Create(Encoding.UTF8.GetString(plaintext));
    }
}
