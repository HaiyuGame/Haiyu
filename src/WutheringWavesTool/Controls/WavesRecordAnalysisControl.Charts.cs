using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Shapes;
using static Haiyu.Models.ConvenePool;

namespace Haiyu.Controls;

public sealed partial class WavesRecordAnalysisControl
{
    private const double ChartHeight = 174;

    private static ScrollViewer HorizontalStrip(FrameworkElement content) =>
        new()
        {
            HorizontalScrollMode = ScrollMode.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = content,
        };

    private static Button Clickable(
        FrameworkElement child,
        string title,
        Func<FrameworkElement> body
    )
    {
        var button = new Button
        {
            Content = child,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(Colors.Transparent),
        };
        AutomationProperties.SetName(button, title);
        ToolTipService.SetToolTip(button, title);
        button.Click += (_, _) =>
        {
            var content = new ScrollViewer
            {
                MaxHeight = 325,
                MaxWidth = 320,
                Content = body(),
            };
            new Flyout { Content = content }.ShowAt(button);
        };
        return button;
    }

    private FrameworkElement Portrait(GoldPull g, double size)
    {
        var tile = new Grid
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(5),
        };
        var fallback = Muted(string.IsNullOrEmpty(g.Item.Name) ? "★" : g.Item.Name[..1]);
        fallback.HorizontalAlignment = HorizontalAlignment.Center;
        tile.Children.Add(fallback);
        int id = g.Item.ResourceId;
        if (source != null && source.Icons.TryGetValue(id, out var url))
        {
            if (!images.TryGetValue(id, out var image))
                images[id] = image = new BitmapImage(new Uri(url));
            var icon = new Image { Source = image, Stretch = Stretch.Uniform };
            icon.ImageOpened += (_, _) => fallback.Visibility = Visibility.Collapsed;
            if (image.PixelWidth > 0)
                fallback.Visibility = Visibility.Collapsed;
            tile.Children.Add(icon);
        }
        return tile;
    }

    private FrameworkElement Explain(ConvenePool pool, GoldPull g)
    {
        var box = new StackPanel { Spacing = 8 };
        box.Children.Add(Label($"{g.Item.Name}  ·  {TagText(g.Kind)}", 17, Ink(g.Kind), true));
        box.Children.Add(
            Muted($"{pool.Name}  ·  {g.Item.RecordTime:yyyy.MM.dd}  ·  第 {g.Position} 抽")
        );
        box.Children.Add(
            Label(
                $"本轮出金 {g.Pulls} 抽，同名五星共 {pool.Gold.Count(x => x.Item.ResourceId == g.Item.ResourceId)} 次"
            )
        );
        if (g.Cost > 0)
        {
            if (g.Cost > g.Pulls)
            {
                var miss = pool.Gold.First(x => x.Position == g.Position - g.Pulls);
                var text = Label(
                    $"{g.Cost - g.Pulls} 抽歪到{miss.Item.Name}，再用 {g.Pulls} 抽补到 UP。"
                );
                text.TextWrapping = TextWrapping.Wrap;
                box.Children.Add(text);
            }
            box.Children.Add(Label($"本次 UP 成本 {g.Cost} 抽", 15, Gold));
        }
        else if (g.Kind == GoldKind.Miss)
            box.Children.Add(Label("本轮抽数计入下一次 UP 的成本。"));
        return box;
    }

    private void DrawHistory()
    {
        var pool = current;
        if (pool == null)
            return;
        Records.Children.Clear();
        string query = HistorySearch.Text?.Trim() ?? string.Empty;
        bool hasQuery = !string.IsNullOrEmpty(query);
        var filtered = pool
            .Gold.Where(g =>
                Filter.SelectedIndex switch
                {
                    1 => g.Cost > 0,
                    2 => g.Kind == GoldKind.Direct,
                    3 => g.Kind == GoldKind.Miss,
                    4 => g.Kind == GoldKind.Guaranteed,
                    _ => true,
                }
                && (!hasQuery
                    || (g.Item.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            )
            .Reverse()
            .ToArray();
        HistoryTitle.Text =
            $"出金记录  {filtered.Length}"
            + (Filter.SelectedIndex > 0 || hasQuery ? $" / {pool.Gold.Count}" : "");
        if (!pool.ThemeVerified)
            Records.Children.Add(Muted("联动主题未核实，抽数仅为记录间隔。"));
        if (filtered.Length == 0)
            Records.Children.Add(Muted("暂无符合条件的出金记录"));
        foreach (var g in filtered)
        {
            var color = Ink(g.Kind);
            var row = Columns(38, -1, 48, 44);
            row.Margin = new Thickness(5, 5, 5, 8);
            Add(row, Portrait(g, 38), 0);
            var info = new StackPanel { Spacing = 2 };
            info.Children.Add(Label(g.Item.Name));
            info.Children.Add(Muted(g.Item.RecordTime.ToString("yyyy.MM.dd")));
            Add(row, info, 1);
            Add(row, Label(TagText(g.Kind), 13, color), 2);
            var count = Label($"{g.Pulls} 抽", 14, null, true);
            count.HorizontalAlignment = HorizontalAlignment.Right;
            Add(row, count, 3);
            var progress = new Border
            {
                Height = 3,
                Background = color,
                CornerRadius = new CornerRadius(2),
                RenderTransform = new ScaleTransform
                {
                    ScaleX = Math.Min(
                        1,
                        g.Pulls
                            / (double)
                                Math.Max(
                                    1,
                                    pool.Limit > 0 ? pool.Limit : pool.Gold.Max(x => x.Pulls)
                                )
                    ),
                },
                VerticalAlignment = VerticalAlignment.Bottom,
            };
            var track = new Grid
            {
                Height = 3,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, -5),
            };
            track.Children.Add(progress);

            Grid.SetColumnSpan(track, 3);
            Add(row, track, 1);
            Records.Children.Add(
                Clickable(
                    row,
                    $"{g.Item.Name} · {TagText(g.Kind)} · {g.Pulls} 抽",
                    () => Explain(pool, g)
                )
            );
        }
        RecordsScroll.ChangeView(null, 0, null, true);
    }

    private static void AddLine(
        Grid area,
        double fraction,
        Brush ink,
        bool dashed,
        double opacity = 1
    )
    {
        var line = new Rectangle
        {
            Stroke = ink,
            Opacity = opacity,
            StrokeThickness = 1,
            Height = 1,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, ChartHeight * (1 - fraction), 0, 0),
            IsHitTestVisible = false,
        };
        if (dashed)
            line.StrokeDashArray = new DoubleCollection { 5, 4 };

        area.Children.Add(line);
    }

    private void DrawChart()
    {
        var pool = current;
        if (pool == null)
            return;
        bool cost = ModeChoice.SelectedIndex == 1 && pool.HasFifty;
        int Value(GoldPull gold) => cost ? gold.Cost : gold.Pulls;
        var series = pool.Gold.Where(g => Value(g) > 0).ToArray();
        double top = Math.Max(cost ? 160 : pool.Limit, series.Select(Value).DefaultIfEmpty().Max());
        double? avg = cost ? pool.UpAverage : pool.Average;
        double expected = cost ? CharacterMean : GoldMean;
        Legend.Children.Clear();
        Plot.Children.Clear();
        Plot.ColumnDefinitions.Clear();
        Extremes.Text = "";
        if (avg == null || series.Length == 0)
        {
            Plot.Children.Add(
                Muted(
                    pool.Invalid
                        ? "记录存在异常，暂不推算平均值和保底。"
                        : $"本池已抽 {pool.Count} 次，尚无{(cost ? " UP " : "出金")}记录。"
                )
            );
            return;
        }
        if (pool.HasFifty)
        {
            var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 15 };
            foreach (
                var kind in new[]
                {
                    GoldKind.Direct,
                    GoldKind.Miss,
                    GoldKind.Guaranteed,
                    GoldKind.Unknown,
                }
            )
            {
                if (kind == GoldKind.Unknown && (cost || !pool.Uncertain))
                    continue;
                var key = cost && kind == GoldKind.Guaranteed ? "补到 UP" : TagText(kind);
                keys.Children.Add(
                    Label(
                        "■ " + key + (cost ? "" : $" {series.Count(g => g.Kind == kind)}"),
                        12,
                        Ink(kind)
                    )
                );
            }
            Legend.Children.Add(keys);
        }
        var refs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        refs.Children.Add(Label("┄┄ 个人平均 " + Pulls(avg), 12));
        if (pool.HasReference)
            refs.Children.Add(Label("━━ 期望 " + Pulls(expected), 12, Reference));
        Legend.Children.Add(refs);

        Plot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        Plot.ColumnDefinitions.Add(new ColumnDefinition());
        var axis = new Grid();
        var lines = new Grid { Height = ChartHeight + 45, Margin = new Thickness(0, 22, 0, 0) };
        Brush foreground = Tone(0xF4F4F4, 0x242424);
        for (int i = 0; i <= 4; i++)
        {
            var mark = Muted((top * i / 4).ToString("0"));
            mark.VerticalAlignment = VerticalAlignment.Top;
            mark.Margin = new Thickness(0, 14 + (4 - i) * ChartHeight / 4, 0, 0);
            axis.Children.Add(mark);
            AddLine(lines, i / 4d, foreground, false, .13);
        }
        Add(Plot, axis, 0);
        if (pool.HasReference)
            AddLine(lines, expected / top, Reference, false);
        AddLine(lines, avg.Value / top, foreground, true, .85);
        var canvas = new Grid { MinWidth = series.Length * 36 };
        canvas.Children.Add(lines);
        var bars = new Grid();
        foreach (var g in series)
        {
            int col = bars.ColumnDefinitions.Count;
            bars.ColumnDefinitions.Add(new ColumnDefinition());
            double height = Value(g) / top * ChartHeight;
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, ChartHeight - height, 0, 0),
            };
            var amount = Label(Value(g).ToString(), 12, null, true);
            amount.Height = 22;
            amount.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(
                new Border
                {
                    Child = amount,
                    Background = Tone(0x292A30, 0xFAFAFA),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Padding = new Thickness(2, 0, 2, 0),
                    CornerRadius = new CornerRadius(3),
                }
            );
            void Segment(int pulls, GoldKind kind, bool split)
            {
                var block = new Border
                {
                    Background = Ink(kind),
                    Height = pulls / top * ChartHeight,
                    MaxWidth = 40,
                    Margin = new Thickness(5, 0, 5, 0),
                    CornerRadius = new CornerRadius(3, 3, 0, 0),
                };
                if (split && block.Height >= 16)
                {
                    var part = Label(pulls.ToString(), 11, Tone(0x1C2024, 0xFFFFFF), true);
                    part.HorizontalAlignment = HorizontalAlignment.Center;
                    block.Child = part;
                }
                stack.Children.Add(block);
            }
            bool split = cost && g.Cost > g.Pulls;
            Segment(g.Pulls, g.Kind, split);
            if (split)
                Segment(g.Cost - g.Pulls, GoldKind.Miss, true);
            var portrait = Portrait(g, 30);
            portrait.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(portrait);
            Add(
                bars,
                Clickable(
                    stack,
                    $"{g.Item.Name} · {Value(g)} 抽 · {g.Item.RecordTime:yyyy.MM.dd}",
                    () => Explain(pool, g)
                ),
                col
            );
        }
        canvas.Children.Add(bars);
        var strip = HorizontalStrip(canvas);
        strip.Loaded += (_, _) => strip.ChangeView(strip.ScrollableWidth, null, null, true);
        Add(Plot, strip, 1);
        var best = series.MinBy(Value)!;
        var worst = series.MaxBy(Value)!;
        var values = series.Select(Value).Order().ToArray();
        double median = (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2d;
        Extremes.Text =
            $"中位数 {median:0.#} 抽     最少 {Value(best)} 抽 {best.Item.Name}     最多 {Value(worst)} 抽 {worst.Item.Name}"
            + (pool.Longest > 0 ? $"     小保底最多连歪 {pool.Longest} 次" : "")
            + "     早 → 近";
    }

    private void DrawMonths(ConvenePool pool, DateTime[] dates)
    {
        var box = new StackPanel { Spacing = 10 };
        Months.Child = box;
        box.Children.Add(
            Label(
                $"每月抽数    ·    {pool.Name}    ·    {pool.Days.Count} 个抽卡日",
                14,
                null,
                true
            )
        );
        if (pool.Days.Count == 0 || dates.Length == 0)
            return;
        string progress =
            pool.HasFifty && !pool.Finished && !pool.Invalid && !pool.Uncertain
                ? $"    ·    本轮 UP 已用 {pool.Pending} 抽"
                : "";
        box.Children.Add(
            Muted(
                $"共 {pool.Count} 抽    ·    {pool.Gold.Count} 金    ·    四星 {pool.Fours} 个（{Rate((double)pool.Fours / pool.Count)}）"
                    + progress
            )
        );
        var totals = pool
            .Days.GroupBy(d => new DateTime(d.Key.Year, d.Key.Month, 1))
            .ToDictionary(g => g.Key, g => g.Sum(d => d.Value));
        int max = totals.Values.Max();
        var bars = new Grid();
        DateTime first = new(dates[0].Year, dates[0].Month, 1);
        int count = (dates[^1].Year - first.Year) * 12 + dates[^1].Month - first.Month + 1;
        var months =
            count <= 120
                ? Enumerable.Range(0, count).Select(i => first.AddMonths(i))
                : totals.Keys.Order();
        foreach (var month in months)
        {
            var n = totals.GetValueOrDefault(month);
            var col = bars.ColumnDefinitions.Count;
            bars.ColumnDefinitions.Add(new ColumnDefinition());
            var column = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Spacing = 3,
                Margin = new Thickness(0, 0, 0, 8),
            };
            var label = Label(n.ToString(), 12);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(label);
            column.Children.Add(
                new Border
                {
                    Height = n * 70d / max,
                    MaxWidth = 36,
                    Margin = new Thickness(6, 0, 6, 0),
                    Background = Blue,
                    CornerRadius = new CornerRadius(3, 3, 0, 0),
                }
            );
            var stamp = Muted(month.ToString(first.Year == dates[^1].Year ? "M 月" : "yy.MM"));
            stamp.HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(stamp);
            if (n == 0)
                Add(bars, column, col);
            else
                Add(
                    bars,
                    Clickable(
                        column,
                        $"{month:yyyy.MM} · {n} 抽",
                        () =>
                        {
                            var rows = new StackPanel { Spacing = 6 };
                            foreach (
                                var day in pool.Days.Where(d =>
                                    d.Key.Year == month.Year && d.Key.Month == month.Month
                                )
                            )
                            {
                                var text = Label(
                                    $"{day.Key:yyyy.MM.dd}   {day.Value} 抽   "
                                        + string.Join(
                                            "、",
                                            pool.Gold.Where(g => g.Item.RecordTime.Date == day.Key)
                                                .Select(g => g.Item.Name)
                                        )
                                );
                                text.TextWrapping = TextWrapping.Wrap;
                                rows.Children.Add(text);
                            }
                            return rows;
                        }
                    ),
                    col
                );
        }
        bars.MinWidth = bars.ColumnDefinitions.Count * 48;
        box.Children.Add(HorizontalStrip(bars));
    }
}
