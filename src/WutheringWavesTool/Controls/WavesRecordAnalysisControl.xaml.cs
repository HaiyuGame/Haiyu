using Microsoft.UI.Text;
using Waves.Core.Helpers;
using Windows.ApplicationModel.DataTransfer;
using static Haiyu.Models.ConvenePool;

namespace Haiyu.Controls;

public sealed partial class WavesRecordAnalysisControl : UserControl
{
    public WavesRecordAnalysisViewModel ViewModel
    {
        get => (WavesRecordAnalysisViewModel)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(WavesRecordAnalysisViewModel), typeof(WavesRecordAnalysisControl),
        new PropertyMetadata(null, (owner, args) =>
            ((WavesRecordAnalysisControl)owner).Connect(args.NewValue as WavesRecordAnalysisViewModel)));

    private WavesRecordAnalysisViewModel? source;
    private ConvenePool[] pools = [], visiblePools = [];
    private ConvenePool? current;
    private bool resetting;
    private bool stacked, narrow;
    private readonly Dictionary<int, BitmapImage> images = [];

    public WavesRecordAnalysisControl()
    {
        InitializeComponent();
        Loaded += (_, _) => Connect(ViewModel);
        Unloaded += (_, _) => Connect(null);
        ActualThemeChanged += (_, _) => { if (IsLoaded) Render(); };
        SizeChanged += (_, args) => ResizePanel(args.NewSize.Width);
        Primary.SizeChanged += (_, args) =>
            History.Height = stacked ? 338 : Math.Max(290, args.NewSize.Height);
    }

    private void Connect(WavesRecordAnalysisViewModel? next)
    {
        if (source != null) source.Changed -= Refresh;
        source = IsLoaded ? next : null;
        if (source != null)
        {
            source.Changed += Refresh;
            Refresh();
        }
    }

    private void ResizePanel(double width)
    {
        bool stack = width < 934, compact = width < 780;
        if (stacked == stack && narrow == compact) return;
        stacked = stack;
        narrow = compact;
        Details.ColumnDefinitions[1].Width = new GridLength(stack ? 0 : 316);
        Grid.SetColumnSpan(Primary, stack ? 2 : 1);
        Grid.SetColumn(History, stack ? 0 : 1);
        Grid.SetColumnSpan(History, stack ? 2 : 1);
        Grid.SetRow(History, stack ? 1 : 0);
        History.Height = stack ? 338 : Math.Max(290, Primary.ActualHeight);
        Grid.SetColumn(RangeText, compact ? 0 : 1);
        Grid.SetRow(RangeText, compact ? 1 : 0);
        Grid.SetColumnSpan(RangeText, compact ? 3 : 1);
        RangeText.Margin = compact ? new Thickness(0,4,0,0) : new Thickness(0);
        Grid.SetColumnSpan(Roles, compact ? 2 : 1);
        Grid.SetColumn(Weapons, compact ? 0 : 1);
        Grid.SetColumnSpan(Weapons, compact ? 2 : 1);
        Grid.SetRow(Weapons, compact ? 1 : 0);
        if (IsLoaded) Render();
    }

    private void Refresh()
    {
        if (source == null) return;
        images.Clear();
        if (!ReferenceEquals(pools, source.Pools))
        {
            pools = source.Pools;
            SelectPools();
        }
        Render();
    }

    private void SelectPools()
    {
        resetting = true;
        visiblePools = pools.Where(p => p.Count > 0 || ShowEmpty.IsChecked == true).ToArray();
        PoolChoice.Items.Clear();
        foreach (var p in visiblePools)
            PoolChoice.Items.Add(p.Name + "   " + (p.Reported ? $"{p.Count} 抽" : "未收录"));
        current = visiblePools.FirstOrDefault(p => p.Id == current?.Id) ?? visiblePools.FirstOrDefault();
        PoolChoice.SelectedIndex = Array.IndexOf(visiblePools, current);
        ModeChoice.SelectedIndex = Filter.SelectedIndex = 0;
        HistorySearch.Text = string.Empty;
        resetting = false;
    }

    private void ChangeVisibility(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        SelectPools();
        Render();
    }

    private void DrawBreakdown()
    {
        Breakdown.Children.Clear();
        Breakdown.Children.Add(Label("分池明细   ·   全档案", 17, null, true));
        void Row(string name, string group, string count, string gold, string four, Brush? brush = null)
        {
            var row = Columns(-1.55,-1.05,-1,-.75,-.75);
            Add(row, Label(name,13,brush),0);
            Add(row, Label(group,13),1);
            Add(row, Label(count,13),2);
            Add(row, Label(gold,13),3);
            Add(row, Label(four,13),4);
            Breakdown.Children.Add(row);
        }
        Row("卡池","归入","抽数","五星","四星");
        foreach (var p in pools)
            Row(p.Name, p.HasFifty ? "角色" : p.Weapon ? "武器" : "单列",
                p.Reported ? $"{p.Count}" : "未收录", p.Reported ? $"{p.Gold.Count}" : "—",
                p.Reported ? $"{p.Fours}" : "—", p.HasFifty ? Gold : p.Weapon ? Blue : null);
        Row("合计", "全档案", $"{pools.Sum(p => p.Count)}", $"{pools.Sum(p => p.Gold.Count)}", $"{pools.Sum(p => p.Fours)}");
        Breakdown.Children.Add(Muted("单列项目不参与两侧汇总。未收录表示档案中没有该池数据。"));
    }

    private void Render()
    {
        Roles.Child = Overview(false);
        Weapons.Child = Overview(true);
        DrawBreakdown();
        Details.Visibility = Show(current != null);
        Months.Visibility = Show(current?.Days.Count > 0);
        PoolChoice.IsEnabled = current != null;
        var days = pools.SelectMany(p => p.Days.Keys).Distinct().Order().ToArray();
        int separate = pools.Where(p => !p.Weapon && !p.HasFifty).Sum(p => p.Count);
        RangeText.Text = !pools.Any(p => p.Count > 0) ? "暂无抽卡记录" :
            (days.Length == 0 ? "" : $"{days[0]:yyyy.MM.dd} – {days[^1]:yyyy.MM.dd}   ·   ") +
            $"全档案 {pools.Sum(p => p.Count)} 抽   ·   单列 {separate} 抽   ·   {days.Length} 个抽卡日";
        ToolTipService.SetToolTip(RangeText, RangeText.Text);
        if (current == null) return;
        bool hasPulls = current.Count > 0;
        History.Visibility = ChartCard.Visibility = Show(hasPulls);
        Grid.SetColumnSpan(Primary, stacked || !hasPulls ? 2 : 1);
        ModeChoice.Visibility = Filter.Visibility = Show(current.HasFifty && current.Gold.Count > 0);
        if (!hasPulls)
        {
            Summary.Child = PoolSummary(current);
            return;
        }
        Summary.Child = PoolSummary(current);
        DrawChart();
        DrawHistory();
        DrawMonths(current, days);
    }

    private void PoolChanged(object sender, SelectionChangedEventArgs e)
    {
        int index = PoolChoice.SelectedIndex;
        if (resetting || index < 0 || index >= visiblePools.Length) return;
        current = visiblePools[index];
        resetting = true;
        ModeChoice.SelectedIndex = Filter.SelectedIndex = 0;
        HistorySearch.Text = string.Empty;
        resetting = false;
        Render();
    }

    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!resetting) DrawChart();
    }

    private void FilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!resetting) DrawHistory();
    }

    private void HistorySearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!resetting) DrawHistory();
    }

    private int _copyReportVersion;

    private async void CopyReportClicked(object sender, RoutedEventArgs e)
    {
        if (!pools.Any(p => p.Count > 0))
            return;

        static GachaPoolSummaryInput ToSummary(ConvenePool p) =>
            new(
                PoolName: p.Name,
                TotalPulls: p.Count,
                CurrentPity: p.Pity,
                GoldCount: p.Gold.Count,
                AverageGoldPulls: p.Average ?? 0,
                WinRate: p.WinRate ?? -1,
                BestPity: p.Gold.Count > 0 ? p.Gold.Min(g => g.Pulls) : 0,
                WorstPity: p.Gold.Count > 0 ? p.Gold.Max(g => g.Pulls) : 0,
                RecentGolds: p.Gold
                    .AsEnumerable()
                    .Reverse()
                    .Select(g => new GachaGoldEntryInput(
                        g.Item.Name ?? "未知",
                        g.Pulls,
                        p.HasFifty,
                        g.Kind is GoldKind.Direct or GoldKind.Guaranteed or GoldKind.Weapon,
                        g.Kind == GoldKind.Guaranteed
                    ))
                    .ToList()
            );

        var total = ConvenePool.Total(pools.Where(p => p.Count > 0));
        var featured = FeaturedTotal(pools.Where(p => p.Count > 0 && p.HasFifty));
        var overview = new GachaOverviewInput(
            AccountLabel: source?.AccountLabel ?? string.Empty,
            RangeText: RangeText.Text ?? string.Empty,
            TotalPulls: total.Count,
            TotalGolds: total.Gold,
            AverageGoldPulls: total.Average ?? 0,
            OverallWinRate: featured.WinRate ?? -1,
            Pools: pools.Where(p => p.Count > 0).Select(ToSummary).ToList(),
            SelectedPool: current is { Count: > 0 } ? ToSummary(current) : null
        );

        var report = GachaSummaryReportFormatter.BuildTextReport(overview);
        var package = new DataPackage();
        package.SetText(report);
        Clipboard.SetContent(package);

        int version = ++_copyReportVersion;
        CopyReportButton.Content = "已复制 ✓";
        await Task.Delay(2000);
        if (_copyReportVersion == version && IsLoaded)
        {
            CopyReportButton.Content = "复制战报";
        }
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    private static string Number(double? value) => value?.ToString("0.00") ?? "—";
    private static string Rate(double? value) => value.HasValue ? Number(value * 100) + "%" : "—";
    private static string Pulls(double? value) => value.HasValue ? Number(value) + " 抽" : "—";

    private SolidColorBrush Tone(uint dark, uint light)
    {
        uint rgb = ActualTheme == ElementTheme.Light ? light : dark;
        return new SolidColorBrush(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    private Brush Gold => Tone(0xF1CB88, 0x85550B);
    private Brush Blue => Tone(0x97C9FF, 0x155997);
    private Brush Reference => Tone(0x83D7E4, 0x00697A);
    private Brush Ink(GoldKind kind) => kind switch
    {
        GoldKind.Direct => Tone(0x79D9BC, 0x007755),
        GoldKind.Miss => Tone(0xF1989C, 0xB23442),
        GoldKind.Weapon => Blue,
        _ => Gold
    };
    private static string TagText(GoldKind kind) => kind switch
    {
        GoldKind.Unknown => "待核对", GoldKind.Direct => "不歪", GoldKind.Miss => "歪",
        GoldKind.Guaranteed => "大保底", GoldKind.Weapon => "UP", _ => "五星"
    };

    private static TextBlock Label(string text, double size = 14, Brush? brush = null, bool bold = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis };
        if (brush != null) block.Foreground = brush;
        if (bold) block.FontWeight = FontWeights.SemiBold;
        return block;
    }

    private static TextBlock Muted(string text)
    {
        var block = Label(text, 12);
        block.Opacity = .76;
        return block;
    }

    private static Grid Columns(params double[] widths)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        foreach (double w in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition {
                Width = w == 0 ? GridLength.Auto : w < 0 ? new GridLength(-w, GridUnitType.Star) : new GridLength(w)
            });
        return grid;
    }

    private static void Add(Grid grid, FrameworkElement child, int column, int row = 0)
    {
        Grid.SetColumn(child, column);
        Grid.SetRow(child, row);
        grid.Children.Add(child);
    }

    private StackPanel Metric(string title, string value, string? expected = null,
        string? note = null, Brush? color = null)
    {
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(Label(title, 13));
        stack.Children.Add(Label(value, narrow ? 17 : 20, color, true));
        if (note != null) stack.Children.Add(Muted(note));
        if (expected != null) stack.Children.Add(Label("期望 " + expected, 12, Reference));
        return stack;
    }

    private StackPanel Overview(bool weapon)
    {
        var parts = pools.Where(x => x.Count > 0 && (weapon ? x.Weapon : x.HasFifty)).ToArray();
        var total = ConvenePool.Total(parts);
        bool anyData = pools.Any(x => x.Reported && (weapon ? x.Weapon : x.HasFifty));
        Brush color = weapon ? Blue : Gold;
        var panel = new StackPanel { Spacing = 8 };
        var header = Columns(0, -1);
        Add(header, Label(weapon ? "武器池" : "角色池", 16, color, true), 0);
        var list = Muted(string.Join("  ·  ", parts.Select(x =>
            $"{x.Name.Replace("武器","").Replace("角色","")} {x.Count}")));
        list.HorizontalAlignment = HorizontalAlignment.Right;
        ToolTipService.SetToolTip(list, list.Text);
        Add(header, list, 1);
        panel.Children.Add(header);
        var numbers = Columns(-1, -.8, -1.35, -1);
        Add(numbers, Metric("总抽数", anyData ? $"{total.Count}" : "—"), 0);
        Add(numbers, Metric("出金数", anyData ? $"{total.Gold}" : "—"), 1);
        Add(numbers, Metric("平均出金", Pulls(total.Average), Pulls(GoldMean), color: color), 2);
        Add(numbers, Metric("出金率", Rate(total.Rate), Rate(1 / GoldMean)), 3);
        panel.Children.Add(numbers);
        var up = FeaturedTotal(parts);
        string caption = weapon ? $"常驻 {parts.Where(p => !p.Featured).Sum(p => p.Count)} 抽"
            : $"不歪率 {Rate(up.WinRate)}";
        var line = Muted(!anyData ? "暂无收录记录" : $"UP {up.Ups} 次   ·   平均 UP {Pulls(up.Average)}   ·   {caption}");
        ToolTipService.SetToolTip(line, line.Text + (weapon ? "（常驻不计 UP）" : "（仅小保底）"));
        panel.Children.Add(line);
        if (parts.Any(p => p.Invalid || p.Uncertain))
            panel.Children.Add(Muted("有待核对的记录，UP 指标仅使用可判定的完整轮次。"));
        return panel;
    }

    private Grid PoolSummary(ConvenePool p)
    {
        var grid = narrow ? Columns(-1,-1) : Columns(-1.58,-1,-1,-1);
        if (narrow)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowSpacing = 10;
        }
        bool capped = p.Count > 0 && p.Limit > 0 && !p.Finished && !p.Invalid && !p.Uncertain;
        string status = p.HasFifty ? (p.Guaranteed ? "大保底" : "小保底") : p.Featured ? "五星必为 UP" : "";
        string heading = p.Count == 0 ? p.Name : !p.Known ? "仅计入全档案" :
            p.Invalid || p.Uncertain ? "记录待核对" : p.Finished ? "已达目标" :
            p.Id is 8 or 9 or 10 or 11 or 12 or 13 ? p.Group + " · " + status : "当前垫抽   " + status;
        var pity = Metric(heading, capped ? $"{p.Pity} / {p.Limit} 抽" :
            !p.Reported ? "未收录" : $"共 {p.Count} 抽");
        if (capped)
        {
            pity.Children.Add(new ProgressBar { Maximum = p.Limit, Value = p.Pity, Foreground = Gold, Margin = new Thickness(0,4,14,4) });
            var note = Muted((p.Id is >= 8 and <= 13 ? "按记录推算，" : "") + $"至多 {p.Limit-p.Pity} 抽出金" + (p.HasFifty && !p.Guaranteed ? $" · {2*p.Limit-p.Pity} 抽出 UP" : ""));
            note.TextWrapping = TextWrapping.Wrap;
            pity.Children.Add(note);
        }
        else if (p.Invalid || p.Uncertain) pity.Children.Add(Muted("保底或期次无法确认"));
        else if (!p.Reported) pity.Children.Add(Muted("请更新抽卡记录"));
        else if (p.Finished) pity.Children.Add(Muted("不再推算下次保底"));
        Add(grid, pity, 0);
        if (p.Count == 0)
        {
            var empty = Muted(p.Reported ? "档案已包含此池，暂无抽卡记录。" : "档案中没有这个卡池，暂不推算抽数或保底。");
            empty.TextWrapping = TextWrapping.Wrap;
            Grid.SetColumnSpan(empty, narrow ? 1 : 3);
            Add(grid, empty, 1);
            return grid;
        }
        int n = p.Gold.Count;
        var rate = Rate(p.Count == 0 ? null : (double)n / p.Count);
        string? Ref(string text) => p.HasReference ? text : null;
        Add(grid, Metric("平均出金", Pulls(p.Average), Ref(Pulls(GoldMean)), $"共 {n} 金" + (p.HasFifty ? " · " + rate : "")), 1);
        Add(grid, p.Featured
            ? Metric("平均 UP", Pulls(p.UpAverage), Ref(Pulls(p.HasFifty ? CharacterMean : GoldMean)), $"共 {p.Ups} 个 UP")
            : Metric("四星率", Rate(p.Count == 0 ? null : (double)p.Fours / p.Count), Ref(Rate(FourRate)), $"共 {p.Fours} 个四星"),
            narrow ? 0 : 2, narrow ? 1 : 0);
        Add(grid, p.HasFifty
            ? Metric("不歪率", Rate(p.WinRate), "50.00%", $"小保底 {p.Wins} 胜 {p.Misses} 歪", Gold)
            : Metric("出金率", rate, Ref(Rate(1 / GoldMean)), $"{p.Count} 抽 · {p.Fours} 个四星"),
            narrow ? 1 : 3, narrow ? 1 : 0);
        return grid;
    }
}
