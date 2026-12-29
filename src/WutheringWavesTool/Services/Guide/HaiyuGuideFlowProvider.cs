using Haiyu.Guide.Contracts;
using Haiyu.Guide.Models;

namespace Haiyu.Services.Guide;

/// <summary>
/// 内置操作指引流程数据源，按页面作用域与全局导览组织文案与锚点映射。
/// </summary>
public sealed class HaiyuGuideFlowProvider : IGuideFlowProvider
{
    public IEnumerable<GuideFlowDescriptor> GetFlows()
    {
        return (GuideFlowDescriptor[])
            [
                BuildGlobalShellFlow(),
                BuildWavesV2Flow(),
                BuildPunishV2Flow(),
                BuildHomeFlow(),
                BuildToolkitFlow(),
            ];
    }

    private static GuideFlowDescriptor BuildGlobalShellFlow() =>
        new()
        {
            FlowId = "haiyu.global.shell",
            ScopeKey = HaiyuGuideScopes.GlobalShell,
            Title = "全局导览",
            Subtitle = "快速认识Haiyu的核心布局与交互入口",
            Version = 1,
            IsGlobal = true,
            Steps = (GuideStepDescriptor[])
                [
                    new GuideStepDescriptor
                    {
                        Id = "shell.runtime",
                        AnchorId = "shell.runtime-status",
                        Title = "运行状态与内存监控",
                        Description =
                            "点击左上角应用徽标可查看 RPC / ABI 服务状态、托管与非托管内存占用，并支持手动触发 GC 回收。",
                        IconGlyph = "\uE9D9",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "shell.account",
                        AnchorId = "shell.account-bar",
                        Title = "库街区账号与签到栏",
                        Description =
                            "集中管理库街区登录账号、本地账户切换与每日库洛币任务进度，头像点击即可展开详情。",
                        IconGlyph = "\uE77B",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "shell.island",
                        AnchorId = "shell.dynamic-island",
                        Title = "顶部灵动岛与音乐入口",
                        Description =
                            "中央灵动岛会根据优先级自动展示应用通知、区服切换、下载/校验任务与音乐播放器；无任务时点击双层同心圆即可唤起音乐。",
                        Tip = "展开状态下滚动鼠标滚轮可快速切换多个活跃胶囊。",
                        IconGlyph = "\uE8D6",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 6,
                        Shape = GuideHighlightShape.Pill,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "shell.nav",
                        AnchorId = "shell.nav-rail",
                        Title = "左侧主导航栏",
                        Description =
                            "在首页数据面板、鸣潮 V2、云鸣潮、战双 V2 与实用工具箱之间无缝切换，游戏页会自动联动壁纸与区服胶囊。",
                        IconGlyph = "\uE700",
                        PreferredPlacement = GuidePlacement.Right,
                        HighlightPadding = 4,
                        HighlightCornerRadius = 12,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "shell.settings",
                        AnchorId = "shell.settings-btn",
                        Title = "应用设置中心",
                        Description =
                            "可在这里调整外观主题、动态壁纸、游戏目录、音乐缓存位置、代理与高级运行选项。",
                        IconGlyph = "\uE713",
                        PreferredPlacement = GuidePlacement.Right,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "shell.guide-btn",
                        AnchorId = "shell.guide-trigger",
                        Title = "随时唤起操作指引",
                        Description =
                            "在任意页面点击右上角问号按钮，即可查看当前页面专属的聚光灯操作步骤，或展开“步骤总览”自由跳步。",
                        Tip = "按键盘 F1 也可随时打开或关闭本页指引。",
                        IconGlyph = "\uE897",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                ],
        };

    private static GuideFlowDescriptor BuildWavesV2Flow() =>
        new()
        {
            FlowId = "haiyu.page.waves-v2",
            ScopeKey = HaiyuGuideScopes.WavesV2,
            Title = "鸣潮 V2",
            Subtitle = "鸣潮游戏支持，包含分包、资源量、启动项配置等内容",
            Version = 1,
            Steps = (GuideStepDescriptor[])
                [
                    new GuideStepDescriptor
                    {
                        Id = "waves.island",
                        AnchorId = "shell.dynamic-island",
                        Title = "区服切换与任务监控",
                        Description =
                            "进入鸣潮页面后，顶部灵动岛会自动加载区服选择胶囊，可在官服 / B服 / 国际服等之间一键切换",
                        IconGlyph = "\uE8AB",
                        PreferredPlacement = GuidePlacement.Bottom,
                        Shape = GuideHighlightShape.Pill,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "waves.more",
                        AnchorId = "waves.more-menu",
                        Title = "分包配置与壁纸获取",
                        Description =
                            "点击右上角更多菜单可切换游戏分包方案，并支持一键复制当前版本的官方高清图片或视频壁纸地址。",
                        IconGlyph = "\uE712",
                        PreferredPlacement = GuidePlacement.Left,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "waves.launch",
                        AnchorId = "waves.launch-bar",
                        Title = "一键启动与游戏维护",
                        Description =
                            "主按钮支持安装、更新与启动游戏；右侧工具图标菜单内置 DX11 启动切换、修复校验、重选目录、清理配置与卸载管理。",
                        Tip =
                            "遇到启动异常时，优先在维护菜单中使用“修复游戏”或“切换 DX11”以及禁用DLSS尝试。",
                        IconGlyph = "\uE768",
                        PreferredPlacement = GuidePlacement.Left,
                        HighlightPadding = 8,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "waves.cards",
                        AnchorId = "waves.card-switcher",
                        Title = "角色卡片与版本公告",
                        Description =
                            "左下角卡片支持在角色数据与官方活动（轮播/公告）之间切换，点击右侧小箭头即可翻面。",
                        IconGlyph = "\uE8F1",
                        PreferredPlacement = GuidePlacement.Right,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                ],
        };

    private static GuideFlowDescriptor BuildPunishV2Flow() =>
        new()
        {
            FlowId = "haiyu.page.punish-v2",
            ScopeKey = HaiyuGuideScopes.PunishV2,
            Title = "战双 V2",
            Subtitle = "快速上手战双区服切换与游戏维护",
            Version = 1,
            Steps = (GuideStepDescriptor[])
                [
                    new GuideStepDescriptor
                    {
                        Id = "punish.island",
                        AnchorId = "shell.dynamic-island",
                        Title = "区服切换与实时任务",
                        Description =
                            "顶部灵动岛会在战双页面自动挂载区服胶囊，方便切换官服、B服等客户端；下载、解压与校验进度会同步出现在状态胶囊中。",
                        IconGlyph = "\uE8AB",
                        PreferredPlacement = GuidePlacement.Bottom,
                        Shape = GuideHighlightShape.Pill,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "punish.more",
                        AnchorId = "punish.more-menu",
                        Title = "官方壁纸快捷获取",
                        Description = "点击右上角菜单即可复制当前战双版本的静态壁纸或动态视频直链",
                        IconGlyph = "\uE712",
                        PreferredPlacement = GuidePlacement.Left,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "punish.launch",
                        AnchorId = "punish.launch-bar",
                        Title = "启动游戏与资源管理",
                        Description =
                            "主按钮会自动识别当前状态（下载/更新/启动游戏）；右侧菜单提供强制结束、修复校验、重新选择目录与游戏设置等常用工具。",
                        IconGlyph = "\uE768",
                        PreferredPlacement = GuidePlacement.Left,
                        HighlightPadding = 8,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "punish.cards",
                        AnchorId = "punish.card-switcher",
                        Title = "指挥官数据与资讯",
                        Description =
                            "在指挥官数据卡片与版本轮播公告之间自由切换，随时查看体力恢复与官方活动通知。",
                        IconGlyph = "\uE8F1",
                        PreferredPlacement = GuidePlacement.Right,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                ],
        };

    private static GuideFlowDescriptor BuildHomeFlow() =>
        new()
        {
            FlowId = "haiyu.page.home",
            ScopeKey = HaiyuGuideScopes.Home,
            Title = "首页指引",
            Subtitle = "了解首页数据标签与快捷联动",
            Version = 1,
            Steps = (GuideStepDescriptor[])
                [
                    new GuideStepDescriptor
                    {
                        Id = "home.tabs",
                        AnchorId = "home.tab-switcher",
                        Title = "多模块数据标签切换",
                        Description =
                            "通过顶部分段导航栏快速切换不同数据视图，所有内容均按需加载以降低内存占用。",
                        IconGlyph = "\uE8FD",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "home.account",
                        AnchorId = "shell.account-bar",
                        Title = "绑定与切换库街区账号",
                        Description =
                            "尚未看到角色数据时，可先在此添加或切换库街区账号，登录后页面会自动刷新。",
                        IconGlyph = "\uE77B",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "home.island",
                        AnchorId = "shell.dynamic-island",
                        Title = "音乐与系统通知胶囊",
                        Description =
                            "点击标题栏中央同心圆随时播放鸣潮 / 战双原声专辑，音乐缓存可在“设置-存储与其他”中进行管理",
                        IconGlyph = "\uE8D6",
                        PreferredPlacement = GuidePlacement.Bottom,
                        Shape = GuideHighlightShape.Pill,
                    },
                ],
        };

    private static GuideFlowDescriptor BuildToolkitFlow() =>
        new()
        {
            FlowId = "haiyu.page.toolkit",
            ScopeKey = HaiyuGuideScopes.Toolkit,
            Title = "工具箱指引",
            Subtitle = "高效使用监控、清理与日志分析工具",
            Version = 1,
            Steps = (GuideStepDescriptor[])
                [
                    new GuideStepDescriptor
                    {
                        Id = "toolkit.abi",
                        AnchorId = "toolkit.import-abi",
                        Title = "导入 ABI 运行时",
                        Description =
                            "如需启用扩展监控与高级能力，可在此导入本地 ABI 运行时包，工具箱会自动完成加载校验。",
                        IconGlyph = "\uE7B8",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 6,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "toolkit.token",
                        AnchorId = "toolkit.token-reader",
                        Title = "库街区 Token 读取",
                        Description =
                            "通过协议辅助快速读取登录凭证，使用时注意在Android系统中打开ADB调试，支持库街区版本<3.1.2",
                        IconGlyph = "\uE72E",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 4,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "toolkit.monitor",
                        AnchorId = "toolkit.monitor",
                        Title = "游戏性能监控",
                        Description =
                            "可独立配置监控悬浮窗样式与指标，并随时启动或关闭实时帧率与资源监控工具。",
                        IconGlyph = "\uE977",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 4,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "toolkit.clear",
                        AnchorId = "toolkit.clear-memory",
                        Title = "内存与缓存清理",
                        Description = "一键释放冗余内存与临时缓存",
                        IconGlyph = "\uE83D",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 4,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "toolkit.log",
                        AnchorId = "toolkit.log-decrypt",
                        Title = "游戏日志解密",
                        Description = "解密游戏日志，获取一些关键的信息",
                        IconGlyph = "\uEC87",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 4,
                        HighlightCornerRadius = 10,
                    },
                    new GuideStepDescriptor
                    {
                        Id = "toolkit.gameOfficial",
                        AnchorId = "toolkit.gameOfficial-wavesGameConfig",
                        Description =
                            "此工具可以写入鸣潮官方启动器配置，如果从Haiyu迁移到官方启动器时可使用",
                        IconGlyph = "\uEC87",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 4,
                        HighlightCornerRadius = 10,
                        Title = "官服记录维护工具",
                    },
                    new GuideStepDescriptor
                    {
                        Id = "toolkit.record",
                        AnchorId = "toolkit.record-archor",
                        Description =
                            "抽卡记录工具可在鸣潮游戏页面的工具按钮下按照日志查询抽卡或在云鸣潮中查询抽卡，按照同一个游戏账号进行存储数据",
                        IconGlyph = "\uEC87",
                        PreferredPlacement = GuidePlacement.Bottom,
                        HighlightPadding = 4,
                        HighlightCornerRadius = 10,
                        Title = "抽卡记录工具",
                    },
                ],
        };
}
