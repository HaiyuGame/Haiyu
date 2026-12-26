using System;
using System.Collections.Generic;
using System.Text;
using Haiyu.DynamicIsland.Views.ServerSelect.Services;
using Serilog;
using Waves.Core.Services;

namespace Haiyu.ViewModel.ToolkitsViewModel;
/*
 数据结构
 1. 日志类型：App日志，游戏核心日志
 2. 日志筛选：通过条件筛选
 3. 文件查询合并：需要想一下怎么去把日志给合并起来，又快又好
 4. 是否把日志查看改成一个非常小的Framework项目，与Haiyu隔离
 5. 如果进行隔离，则需要在崩溃后自动打开这个exe查看，需要看一下架构如何设计，怎么判断退出码，有时候闪退Haiyu无法判断弹出这个日志查看，是独立出来一个看门狗线程还是怎么样
    不过这些更改应该不会大幅度降低应用性能，只会增加复杂度，看看怎么优雅的做错误退出判断与日志显示。
 */



public sealed partial class AppLoggerViewModel : ViewModelBase
{
    [ObservableProperty]
    public partial ObservableCollection<LogFileHeader> AppLogFileHeader { get; set; }


    [ObservableProperty]
    public partial ObservableCollection<LogFileHeader> GetContextFileHeader { get; set; }

    private List<LogMessage> currentLogCache;

    [ObservableProperty]
    public partial ObservableCollection<LogMessage> CurrentLogs { get; set; }
    
    public IServiceProvider ServiceProvider { get; }

    [ObservableProperty]
    private partial ObservableCollection<ServerDisplay> Display { get; set; }

    /// <summary>
    /// 当前选择游戏核心日志
    /// </summary>
    [ObservableProperty]
    private partial ServerDisplay SelectDisplay { get; set; }

    public AppLoggerViewModel(IServiceProvider serviceProvider)
    {
        ServiceProvider = serviceProvider;
        #region 鸣潮日志
        Display = ServerSelectService.GetPunishV2Games.Concat(ServerSelectService.GetWavesV2Games).ToObservableCollection();
        #endregion
    }

    [RelayCommand]
    async Task Loaded()
    {
        var appLog = Instance.Host.Services.GetKeyedService<LoggerService>("AppLog");
        this.AppLogFileHeader = (await appLog.GetLogsFileListAsync()).ToObservableCollection();
        
    }
}
