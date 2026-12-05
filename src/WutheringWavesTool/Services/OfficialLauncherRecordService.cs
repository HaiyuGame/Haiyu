using Waves.Core.Services;

namespace Haiyu.Services;

/// <summary>保留桌面端服务注册入口；文件与协议处理由核心服务完成。</summary>
public class OfficialLauncherRecordService : Waves.Core.Services.OfficialLauncherRecordService, IOfficialLauncherRecordService
{
    public OfficialLauncherRecordService(
        [FromKeyedServices("AppLog")] LoggerService loggerService,
        AppSettings appSettings,
        IServiceProvider serviceProvider
    ) : base(loggerService, appSettings, serviceProvider) { }
}
