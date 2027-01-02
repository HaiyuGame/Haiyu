using Haiyu.DesktopLifeProgram.Services.Games;
using Haiyu.DesktopLifeProgram.Services.Notifications;
using Haiyu.DesktopLifeProgram.Services.Tasks;
using Haiyu.DesktopLifeProgram.Services.Tray;
using Haiyu.DesktopLifeProgram.Services.Verification;
using Haiyu.DesktopLifeProgram.Transport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Waves.Core;
using Waves.Core.Services;

var instance = args switch
{
    [] or ["--tasks"] => "Main",
    ["--instance", var id] when Guid.TryParseExact(id, "N", out _) => id,
    _ => throw new ArgumentException("Expected --instance <32 hex digits>"),
};

// 每个会话和实例只允许一个后台持有管道。
using var singleton = new Mutex(
    false,
    Haiyu.IPC.Transport.Wire.Name(instance, false),
    out bool first
);
if (!first)
    return;
Waves.Core.GameContext.GameContextFactory.GameBassPath =
    instance == "Main"
        ? Waves.Settings.AppSettings.BassFolder
        : Path.Combine(Path.GetTempPath(), "HaiyuIPCTest", instance);
var builder = Host.CreateApplicationBuilder();
builder.Services.AddSingleton(s => new ScheduleRegistry(
    s.GetRequiredService<SystemEventPublisher>(),
    instance != "Main",
    instance == "Main"
));
builder.Services.AddSingleton<VerificationJobs>();
builder.Services.AddSingleton<GrayExtension.GrayOpenService>().AddGameContext();
builder.Services.AddSingleton(_ => new Waves.Core.Contracts.CloudConfigManager(
    Waves.Settings.AppSettings.CloudFolderPath
));
builder.Services.AddSingleton<
    Waves.Core.Contracts.CloudGame.IWavesCloudGameService,
    Waves.Core.Services.CloudGameServices.WavesCloudGameService
>();
builder.Services.AddSingleton<GameHub>();
builder.Services.AddSingleton(_ => new Haiyu.DesktopLifeProgram.Services.Abi.AbiHost(
    instance == "Main" ? null : Path.Combine(Path.GetTempPath(), "HaiyuIPCTest", instance, "abi")
));
builder.Services.AddSingleton<TrayService>();
builder.Services.AddSingleton<SystemNotificationBridge>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SystemNotificationBridge>());
builder.Services.AddHostedService(sp => new ScopedHost(
    instance,
    sp.GetRequiredService<GameHub>(),
    sp.GetRequiredService<Haiyu.DesktopLifeProgram.Services.Abi.AbiHost>(),
    sp.GetRequiredService<TrayService>(),
    sp.GetRequiredService<SystemNotificationBridge>(),
    sp.GetRequiredService<VerificationJobs>()
));
builder.Services.AddHostedService(sp => new LifeServer(
    instance,
    sp.GetRequiredService<VerificationJobs>(),
    sp.GetRequiredService<IHostApplicationLifetime>()
));
if (instance == "Main")
    builder.Services.AddHostedService(sp => sp.GetRequiredService<TrayService>());
var host = builder.Build();
if (instance == "Main")
{
    var settings = new Waves.Settings.AppSettings();
    var jobs = host.Services.GetRequiredService<VerificationJobs>();
    foreach (var task in jobs.Snapshot().Tasks)
        if (
            Waves.Core.Adaptives.BoolAdaptive.Instance.GetForward(
                await settings.ReadAsync(task.SettingName)
            )
        )
            jobs.Execute(
                new(
                    Guid.NewGuid(),
                    Haiyu.IPC.Enums.LifeAction.TaskStart,
                    null,
                    default,
                    null,
                    null,
                    task.Id
                ),
                host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping
            );
}
await host.RunAsync();
