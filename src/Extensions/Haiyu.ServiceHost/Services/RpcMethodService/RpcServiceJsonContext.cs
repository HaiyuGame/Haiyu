using System.Text.Json.Serialization;
using Waves.Api.Models;
using Waves.Api.Models.CloudGame;
using Waves.Api.Models.Communitys;
using Waves.Api.Models.Communitys.DataCenter;
using Waves.Api.Models.Communitys.DataCenter.ResourceBrief;
using Waves.Api.Models.GameWikiiClient;
using Waves.Api.Models.KuroClient;
using Waves.Api.Models.KuroClient.Options;
using Waves.Api.Models.QRLogin;

namespace Haiyu.ServiceHost.Services;

internal sealed record RpcSuccessResult(bool Success);

internal sealed record RpcCloudAccountItem(
    string AccountId,
    string DisplayName,
    bool IsSelected
);

internal sealed record RpcCloudAccountSelectResult(
    bool Success,
    string AccountId
);

internal sealed record RpcCloudGachaPoolResult(
    int PoolType,
    PlayerReponse? Response
);

internal sealed record RpcCloudGachaRecordsResult(
    string AccountId,
    RecordData Record,
    List<RpcCloudGachaPoolResult> Pools
);

internal sealed record RpcLocalAccountItem(
    string? AccountId,
    string? DeviceId,
    string? DisplayName,
    string? Phone,
    bool IsSelected
);

internal sealed record RpcCurrentAccountResult(
    string AccountId,
    string DeviceId
);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString
)]
[JsonSerializable(typeof(RpcSuccessResult))]
[JsonSerializable(typeof(RpcCloudAccountItem))]
[JsonSerializable(typeof(List<RpcCloudAccountItem>))]
[JsonSerializable(typeof(RpcCloudAccountSelectResult))]
[JsonSerializable(typeof(RpcCloudGachaPoolResult))]
[JsonSerializable(typeof(List<RpcCloudGachaPoolResult>))]
[JsonSerializable(typeof(RpcCloudGachaRecordsResult))]
[JsonSerializable(typeof(RpcLocalAccountItem))]
[JsonSerializable(typeof(List<RpcLocalAccountItem>))]
[JsonSerializable(typeof(RpcCurrentAccountResult))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(CloudApiResponse<RecordData>))]
[JsonSerializable(typeof(PlayerReponse))]
[JsonSerializable(typeof(GameRoilDataItem))]
[JsonSerializable(typeof(HomeFeedOption))]
[JsonSerializable(typeof(HomeFeedLikeOption))]
[JsonSerializable(typeof(HomeFeedSharedOption))]
[JsonSerializable(typeof(HomeFeedPostDetailOption))]
[JsonSerializable(typeof(EncourageProcessOption))]
[JsonSerializable(typeof(GamerDataModel))]
[JsonSerializable(typeof(GamerRoil))]
[JsonSerializable(typeof(SMSResultModel))]
[JsonSerializable(typeof(AccountModel))]
[JsonSerializable(typeof(SignIn))]
[JsonSerializable(typeof(SignRecord))]
[JsonSerializable(typeof(SignInResult))]
[JsonSerializable(typeof(AccountMine))]
[JsonSerializable(typeof(ScanScreenModel))]
[JsonSerializable(typeof(QRLoginResult))]
[JsonSerializable(typeof(SMSModel))]
[JsonSerializable(typeof(DeviceInfo))]
[JsonSerializable(typeof(AddUserGameServer))]
[JsonSerializable(typeof(SendGameVerifyCode))]
[JsonSerializable(typeof(BindGameVerifyCode))]
[JsonSerializable(typeof(GamerBassData))]
[JsonSerializable(typeof(GamerRoleData))]
[JsonSerializable(typeof(GamerCalabashData))]
[JsonSerializable(typeof(GamerTowerModel))]
[JsonSerializable(typeof(GamerExploreIndexData))]
[JsonSerializable(typeof(GamerChallengeIndexData))]
[JsonSerializable(typeof(GamerDataBool))]
[JsonSerializable(typeof(GamerRoilDetily))]
[JsonSerializable(typeof(GamerChallengeDetily))]
[JsonSerializable(typeof(GamerSkin))]
[JsonSerializable(typeof(GamerSlashDetailData))]
[JsonSerializable(typeof(BriefHeader))]
[JsonSerializable(typeof(ResourceBrefItem))]
[JsonSerializable(typeof(RefreshToken))]
[JsonSerializable(typeof(WikiHomeModel))]
[JsonSerializable(typeof(KuroClientReturnCode<KuroClientSignInModel>))]
[JsonSerializable(typeof(KuroClientReturnCode<KuroClientHomeFeedModel>))]
[JsonSerializable(typeof(KuroClientReturnCode<bool>))]
[JsonSerializable(typeof(KuroClientReturnCode<KuroClientPostPageDetail>))]
[JsonSerializable(typeof(KuroClientReturnCode<KuroEncourageProcessModel>))]
[JsonSerializable(typeof(KuroClientReturnCode<EncourageTotalGoldModel>))]
internal partial class RpcServiceJsonContext : JsonSerializerContext
{
}
