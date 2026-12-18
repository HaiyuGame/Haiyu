using System.Text.Json;

internal static class AccountResponseTests
{
    public static async Task RunAsync()
    {
        Check(
            await Parse("""{"code":0,"data":"opaque+/="}""")
                == new AccountResponse(0, "", "opaque+/="),
            "opaque data"
        );
        Check(
            await Parse("""{"code":42,"message":"error"}""")
                == new AccountResponse(42, "error", ""),
            "error message"
        );
        Check((await Parse("{}")).Code == -1, "missing code");
        Check((await Parse("""{"code":"0"}""")).Code == -1, "non-numeric code");
        await Reject<JsonException>("[]");
        await Reject<JsonException>("{");
        await Reject<InvalidDataException>("""{"code":0,"data":""}""");
        await Reject<InvalidDataException>("""{"code":0,"data":null}""");
        Check(AccountResponse.ParseRet("""{"id":7}"""u8)["id"]!.GetValue<int>() == 7, "object ret");
        Check(AccountResponse.ParseRet("[1]"u8).GetValue<string>() == "[1]", "array as text");
        Check(AccountResponse.ParseRet("中文"u8).GetValue<string>() == "中文", "UTF-8 text");
        Console.WriteLine("PASS account envelope and ret parsing (11 cases)");
    }

    private static async Task<AccountResponse> Parse(string json)
    {
        using var body = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        return await AccountResponse.ParseAsync(body);
    }

    private static async Task Reject<T>(string json)
        where T : Exception
    {
        try
        {
            await Parse(json);
        }
        catch (T)
        {
            return;
        }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    private static void Check(bool ok, string name)
    {
        if (!ok)
            throw new Exception(name);
    }
}
