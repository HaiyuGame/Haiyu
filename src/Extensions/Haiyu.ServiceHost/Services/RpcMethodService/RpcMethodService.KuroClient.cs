using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Haiyu.KuroClient;
using Waves.Api.Models;
using Waves.Api.Models.Communitys;
using Waves.Api.Models.KuroClient.Options;
using Waves.Api.Models.Rpc;

namespace Haiyu.ServiceHost.Services;

public partial class RpcMethodService
{
    private static readonly string[] KuroClientMethodNames =
    [
        "IsLoginAsync",
        "GetGamerDataAsync",
        "GetGamerAsync",
        "SendSMSAsync",
        "LoginAsync",
        "GetSignInDataAsync",
        "GetSignRecordAsync",
        "SignInAsync",
        "GetWavesMineAsync",
        "PostQrValueAsync",
        "QRLoginAsync",
        "GetQrCodeAsync",
        "GetDeviceInfosAsync",
        "GetBindServerAsync",
        "SendVerifyGameCode",
        "BindGamer",
        "GetGamerBassDataAsync",
        "GetGamerRoleDataAsync",
        "GetGamerCalabashDataAsync",
        "GetGamerTowerIndexDataAsync",
        "GetGamerExploreIndexDataAsync",
        "GetGamerChallengeIndexDataAsync",
        "RefreshGamerDataAsync",
        "GetGamerRoilDetily",
        "GetGamerChallengeDetails",
        "GetGamerSkinAsync",
        "GetGamerSlashDetailAsync",
        "GetBriefHeaderAsync",
        "GetVersionBrefItemAsync",
        "GetWeekBrefItemAsync",
        "GetMonthBrefItemAsync",
        "UpdateRefreshToken",
        "InitAsync",
        "GetMainWikiAsync",
        "InitMapPostion",
        "SignInClientAsync",
        "FeedHomeListsAsync",
        "PostIdLikeAsync",
        "SharedPostIdAsync",
        "GetFeedPageDetailAsync",
        "GetEncourageProcessAsync",
        "GetEncourageTotalGoldAsync",
    ];

    public Task<string> GetKuroClientMethodsAsync(string _, List<RpcParams>? parameters = null)
    {
        VerifyToken(parameters);
        return Task.FromResult(
            JsonSerializer.Serialize(KuroClientMethodNames, RpcServiceJsonContext.Default.StringArray)
        );
    }

    public async Task<string> CallKuroClientAsync(string _, List<RpcParams>? parameters = null)
    {
        VerifyToken(parameters);
        var operation = RequireParameter(parameters, "operation");
        var argumentsJson = GetParameter(parameters, "arguments") ?? "{}";
        using var argumentsDocument = JsonDocument.Parse(argumentsJson);
        var arguments = argumentsDocument.RootElement;

        KuroAccount? selectedAccount = null;
        if (arguments.TryGetProperty("accountId", out var accountIdElement))
        {
            var accountId = accountIdElement.GetString();
            if (!string.IsNullOrWhiteSpace(accountId))
            {
                var localAccount = await KuroAccountService.GetUserAsync(accountId);
                selectedAccount = localAccount is null ? null : KuroAccount.Create(localAccount);
            }
        }
        selectedAccount ??= KuroAccountService.CurrentAccount;

        KuroAccount Account() => selectedAccount
            ?? throw new ArgumentException("No Kuro account selected. Pass accountId or select an account in Haiyu.");
        GameRoilDataItem Role() => ReadArgument(arguments, "role", RpcServiceJsonContext.Default.GameRoilDataItem);
        var ctx = RpcServiceJsonContext.Default;

        return operation switch
        {
            "IsLoginAsync" => JsonSerializer.Serialize(await KuroClient.IsLoginAsync(Account()), ctx.Boolean),
            "GetGamerDataAsync" => SerializeOrNull(await KuroClient.GetGamerDataAsync(Account(), Role()), ctx.GamerDataModel),
            "GetGamerAsync" => SerializeOrNull(await KuroClient.GetGamerAsync(Account(), ReadArgument(arguments, "gameId", ctx.Int32)), ctx.GamerRoil),
            "SendSMSAsync" => SerializeOrNull(
                await KuroClient.SendSMSAsync(
                    ReadArgument(arguments, "mobile", ctx.String),
                    ReadArgument(arguments, "geeTestData", ctx.String),
                    ReadArgument(arguments, "tokenDid", ctx.String)
                ),
                ctx.SMSResultModel
            ),
            "LoginAsync" => SerializeOrNull(
                await KuroClient.LoginAsync(
                    ReadArgument(arguments, "mobile", ctx.String),
                    ReadArgument(arguments, "code", ctx.String),
                    ReadArgument(arguments, "tokenDid", ctx.String)
                ),
                ctx.AccountModel
            ),
            "GetSignInDataAsync" => SerializeOrNull(await KuroClient.GetSignInDataAsync(Account(), Role()), ctx.SignIn),
            "GetSignRecordAsync" => SerializeOrNull(await KuroClient.GetSignRecordAsync(Account(), Role()), ctx.SignRecord),
            "SignInAsync" => SerializeOrNull(await KuroClient.SignInAsync(Account(), Role()), ctx.SignInResult),
            "GetWavesMineAsync" => SerializeOrNull(await KuroClient.GetWavesMineAsync(Account(), ReadArgument(arguments, "id", ctx.Int64)), ctx.AccountMine),
            "PostQrValueAsync" => SerializeOrNull(await KuroClient.PostQrValueAsync(Account(), ReadArgument(arguments, "qrText", ctx.String)), ctx.ScanScreenModel),
            "QRLoginAsync" => SerializeOrNull(
                await KuroClient.QRLoginAsync(
                    Account(),
                    ReadArgument(arguments, "qrText", ctx.String),
                    ReadArgument(arguments, "verifyCode", ctx.String),
                    ReadArgument(arguments, "id", ctx.String)
                ),
                ctx.QRLoginResult
            ),
            "GetQrCodeAsync" => SerializeOrNull(await KuroClient.GetQrCodeAsync(Account(), ReadArgument(arguments, "qrCode", ctx.String)), ctx.SMSModel),
            "GetDeviceInfosAsync" => SerializeOrNull(await KuroClient.GetDeviceInfosAsync(Account()), ctx.DeviceInfo),
            "GetBindServerAsync" => SerializeOrNull(await KuroClient.GetBindServerAsync(Account(), ReadArgument(arguments, "gameId", ctx.Int32)), ctx.AddUserGameServer),
            "SendVerifyGameCode" => SerializeOrNull(
                await KuroClient.SendVerifyGameCode(
                    Account(),
                    ReadArgument(arguments, "gameId", ctx.String),
                    ReadArgument(arguments, "serverId", ctx.String),
                    ReadArgument(arguments, "roleId", ctx.String)
                ),
                ctx.SendGameVerifyCode
            ),
            "BindGamer" => SerializeOrNull(
                await KuroClient.BindGamer(
                    Account(),
                    ReadArgument(arguments, "gameId", ctx.String),
                    ReadArgument(arguments, "serverId", ctx.String),
                    ReadArgument(arguments, "roleId", ctx.String),
                    ReadArgument(arguments, "verifyCode", ctx.String)
                ),
                ctx.BindGameVerifyCode
            ),
            "GetGamerBassDataAsync" => SerializeOrNull(await KuroClient.GetGamerBassDataAsync(Account(), Role()), ctx.GamerBassData),
            "GetGamerRoleDataAsync" => SerializeOrNull(await KuroClient.GetGamerRoleDataAsync(Account(), Role()), ctx.GamerRoleData),
            "GetGamerCalabashDataAsync" => SerializeOrNull(await KuroClient.GetGamerCalabashDataAsync(Account(), Role()), ctx.GamerCalabashData),
            "GetGamerTowerIndexDataAsync" => SerializeOrNull(await KuroClient.GetGamerTowerIndexDataAsync(Account(), Role()), ctx.GamerTowerModel),
            "GetGamerExploreIndexDataAsync" => SerializeOrNull(await KuroClient.GetGamerExploreIndexDataAsync(Account(), Role()), ctx.GamerExploreIndexData),
            "GetGamerChallengeIndexDataAsync" => SerializeOrNull(await KuroClient.GetGamerChallengeIndexDataAsync(Account(), Role()), ctx.GamerChallengeIndexData),
            "RefreshGamerDataAsync" => SerializeOrNull(await KuroClient.RefreshGamerDataAsync(Account(), Role()), ctx.GamerDataBool),
            "GetGamerRoilDetily" => SerializeOrNull(await KuroClient.GetGamerRoilDetily(Account(), Role(), ReadArgument(arguments, "roleId", ctx.Int64)), ctx.GamerRoilDetily),
            "GetGamerChallengeDetails" => SerializeOrNull(await KuroClient.GetGamerChallengeDetails(Account(), Role(), ReadArgument(arguments, "countryCode", ctx.Int32)), ctx.GamerChallengeDetily),
            "GetGamerSkinAsync" => SerializeOrNull(await KuroClient.GetGamerSkinAsync(Account(), Role()), ctx.GamerSkin),
            "GetGamerSlashDetailAsync" => SerializeOrNull(await KuroClient.GetGamerSlashDetailAsync(Account(), Role()), ctx.GamerSlashDetailData),
            "GetBriefHeaderAsync" => SerializeOrNull(await KuroClient.GetBriefHeaderAsync(Account()), ctx.BriefHeader),
            "GetVersionBrefItemAsync" => SerializeOrNull(
                await KuroClient.GetVersionBrefItemAsync(
                    Account(),
                    ReadArgument(arguments, "roleId", ctx.String),
                    ReadArgument(arguments, "serverId", ctx.String),
                    ReadArgument(arguments, "versionId", ctx.String)
                ),
                ctx.ResourceBrefItem
            ),
            "GetWeekBrefItemAsync" => SerializeOrNull(
                await KuroClient.GetWeekBrefItemAsync(
                    Account(),
                    ReadArgument(arguments, "roleId", ctx.String),
                    ReadArgument(arguments, "serverId", ctx.String),
                    ReadArgument(arguments, "versionId", ctx.String)
                ),
                ctx.ResourceBrefItem
            ),
            "GetMonthBrefItemAsync" => SerializeOrNull(
                await KuroClient.GetMonthBrefItemAsync(
                    Account(),
                    ReadArgument(arguments, "roleId", ctx.String),
                    ReadArgument(arguments, "serverId", ctx.String),
                    ReadArgument(arguments, "versionId", ctx.String)
                ),
                ctx.ResourceBrefItem
            ),
            "UpdateRefreshToken" => SerializeOrNull(await KuroClient.UpdateRefreshToken(Account(), Role()), ctx.RefreshToken),
            "GetMainWikiAsync" => SerializeOrNull(await KuroClient.GetMainWikiAsync(Account()), ctx.WikiHomeModel),
            "SignInClientAsync" => SerializeOrNull(await KuroClient.SignInClientAsync(Account()), ctx.KuroClientReturnCodeKuroClientSignInModel),
            "FeedHomeListsAsync" => SerializeOrNull(await KuroClient.FeedHomeListsAsync(Account(), ReadArgument(arguments, "option", ctx.HomeFeedOption)), ctx.KuroClientReturnCodeKuroClientHomeFeedModel),
            "PostIdLikeAsync" => SerializeOrNull(await KuroClient.PostIdLikeAsync(Account(), ReadArgument(arguments, "option", ctx.HomeFeedLikeOption)), ctx.KuroClientReturnCodeBoolean),
            "SharedPostIdAsync" => SerializeOrNull(await KuroClient.SharedPostIdAsync(Account(), ReadArgument(arguments, "option", ctx.HomeFeedSharedOption)), ctx.KuroClientReturnCodeBoolean),
            "GetFeedPageDetailAsync" => SerializeOrNull(await KuroClient.GetFeedPageDetailAsync(Account(), ReadArgument(arguments, "option", ctx.HomeFeedPostDetailOption)), ctx.KuroClientReturnCodeKuroClientPostPageDetail),
            "GetEncourageProcessAsync" => SerializeOrNull(await KuroClient.GetEncourageProcessAsync(Account(), ReadArgument(arguments, "option", ctx.EncourageProcessOption)), ctx.KuroClientReturnCodeKuroEncourageProcessModel),
            "GetEncourageTotalGoldAsync" => SerializeOrNull(await KuroClient.GetEncourageTotalGoldAsync(Account()), ctx.KuroClientReturnCodeEncourageTotalGoldModel),
            "InitAsync" => JsonSerializer.Serialize(await InvokeWithoutResultAsync(KuroClient.InitAsync), ctx.RpcSuccessResult),
            "InitMapPostion" => JsonSerializer.Serialize(await InvokeWithoutResultAsync(() => KuroClient.InitMapPostion(Account())), ctx.RpcSuccessResult),
            _ => throw new ArgumentException($"Unsupported KuroClient operation: {operation}"),
        };
    }

    public async Task<string> GetLocalAccountsAsync(string _, List<RpcParams>? parameters = null)
    {
        VerifyToken(parameters);
        var users = await KuroAccountService.GetUsersAsync() ?? [];
        var result = users.Select(x => new RpcLocalAccountItem(
            x.TokenId,
            x.TokenDid,
            x.DisplayName,
            x.Phone,
            x.IsSelect
        )).ToList();
        return JsonSerializer.Serialize(result, RpcServiceJsonContext.Default.ListRpcLocalAccountItem);
    }

    public Task<string> GetCurrentAccountAsync(string _, List<RpcParams>? parameters = null)
    {
        VerifyToken(parameters);
        var account = KuroAccountService.CurrentAccount;
        var json = account is null
            ? "null"
            : JsonSerializer.Serialize(
                new RpcCurrentAccountResult(account.UserId, account.DeviceId),
                RpcServiceJsonContext.Default.RpcCurrentAccountResult
            );
        return Task.FromResult(json);
    }

    private static string SerializeOrNull<T>(T? value, JsonTypeInfo<T> typeInfo) where T : class =>
        value is null ? "null" : JsonSerializer.Serialize(value, typeInfo);

    private static async Task<RpcSuccessResult> InvokeWithoutResultAsync(Func<Task> action)
    {
        await action();
        return new RpcSuccessResult(true);
    }

    private static string? GetParameter(List<RpcParams>? parameters, string key) =>
        parameters?.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase))?.Value;

    private static string RequireParameter(List<RpcParams>? parameters, string key) =>
        GetParameter(parameters, key) is { Length: > 0 } value
            ? value
            : throw new ArgumentException($"Missing RPC parameter: {key}");

    private static T ReadArgument<T>(JsonElement arguments, string name, JsonTypeInfo<T> typeInfo)
    {
        if (!arguments.TryGetProperty(name, out var value))
            throw new ArgumentException($"Missing KuroClient argument: {name}");

        return value.Deserialize(typeInfo)
            ?? throw new ArgumentException($"Invalid KuroClient argument: {name}");
    }
}
