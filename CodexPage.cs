using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using Billing = CodexPrices.Mode;
using PriceRule = CodexPrices.Rule;
using Tokens = CodexUsage.Tokens;
using UsageEvent = CodexUsage.Entry;

partial class Box
{
    record UsageSettings(string? Folder = null, double[]? Rates = null, PriceRule[]? Rules = null)
    {
        public PriceRule? RuleFor(UsageEvent entry) => Rules?.FirstOrDefault(r => r.Matches(entry));
    }
    enum UsagePeriod { Today, Yesterday, Hour, SixHours, Day, Week, Month, All, Custom }
    UsagePeriod codexPeriod;
    string? codexProvider;
    DateTime customStart = DateTime.Today, customFinish = DateTime.Today.AddMinutes(1439);
    static readonly string[] UsageColors = [Palette.Accent, Palette.Purple, Palette.Teal, Palette.Amber];

    static Border UsagePanel(UIElement child) => new()
    {
        Child = child, Padding = new(15, 12, 15, 12), Background = C(Palette.Panel),
        BorderBrush = C(Palette.Outline), BorderThickness = new(1), CornerRadius = new(12)
    };

    static string Compact(long n) => n switch
    {
        >= 1000000000 => $"{n / 1e9:0.##}B", >= 1000000 => $"{n / 1e6:0.##}M",
        >= 1000 => $"{n / 1e3:0.##}K", _ => n.ToString()
    };

    static Tokens SumUsage(IEnumerable<UsageEvent> events) =>
        events.Aggregate(default(Tokens), (sum, e) => sum + e.Usage);

    void CodexPage()
    {
        rebuildView = () => Tool(24, null);
        string config = Path.Combine(store, "codex-usage.json");
        UsageSettings settings = new();
        try
        {
            if (File.Exists(config)) settings = JsonSerializer.Deserialize<UsageSettings>(File.ReadAllText(config)) ?? new();
            static bool Valid(double[]? values) => values is { Length: 3 } && values.All(n => double.IsFinite(n) && n >= 0);
            settings = settings with
            {
                Rates = Valid(settings.Rates) ? settings.Rates : null,
                Rules = settings.Rules?.Where(r => r != null && Enum.IsDefined(r.Mode) &&
                    (r.Rates == null ? r.Mode != Billing.Custom : Valid(r.Rates))).ToArray()
            };
        }
        catch (Exception ex) { Note("无法读取用量设置。" + ex.Message); }
        var cancel = new CancellationTokenSource();
        leaveView = () => cancel.Cancel();
        CodexUsage? data = null;
        DateTime updated = default;
        var period = Choice("今天 昨天 近1小时 近6小时 近24小时 近7天 近30天 全部 自定义");
        period.SelectedIndex = (int)codexPeriod;
        var source = new ComboBox { Width = 180 };
        var fromDate = new DatePicker { SelectedDate = customStart.Date, Width = 142 };
        var toDate = new DatePicker { SelectedDate = customFinish.Date, Width = 142 };
        var fromTime = Field(customStart.ToString("HH:mm"), 70);
        var toTime = Field(customFinish.ToString("HH:mm"), 70);
        fromTime.ToolTip = toTime.ToolTip = "本地时间 HH:mm，包含起止分钟";
        var path = T("", 13, Palette.Secondary);
        var state = T("", 12, Palette.Muted);
        var body = new StackPanel();
        var estimator = QuotaEstimator(out var setCurrentCost);
        var quality = T("", 12, Palette.Muted);
        quality.TextWrapping = TextWrapping.Wrap;
        var pricePanel = new StackPanel();
        (string Provider, string Model)? inspectedModel = null;
        var prices = new CodexPrices();
        Task? checking = null;
        var priceState = T("正在检查模型价格…", 12, Palette.Muted);
        var filters = new DockPanel();
        var bar = new DockPanel();
        var location = new DockPanel();
        var reset = B("恢复默认", () => ChangeRoot(null));
        var refresh = B("刷新", Scan, "Primary");
        var select = B("选择目录", () =>
        {
            var dialog = new OpenFolderDialog { Title = "选择 Codex 数据目录或 sessions 文件夹" };
            if (Directory.Exists(path.Text)) dialog.InitialDirectory = path.Text;
            if (dialog.ShowDialog(this) == true) ChangeRoot(dialog.FolderName);
        });
        DockPanel.SetDock(refresh, Dock.Right);
        bar.Children.Add(refresh);
        bar.Children.Add(ToolHeading(24));
        Add(bar, 0);
        DockPanel.SetDock(reset, Dock.Right);
        location.Children.Add(reset);
        DockPanel.SetDock(select, Dock.Right);
        select.Margin = new(0, 0, 8, 0);
        location.Children.Add(select);
        reset.Visibility = settings.Folder == null ? Visibility.Collapsed : Visibility.Visible;
        location.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center,
            Children = { T("本地数据目录", 11, Palette.Muted), path } });


        var clear = B("重置筛选", () =>
        {
            period.SelectedIndex = (int)UsagePeriod.Today;
            source.SelectedIndex = 0;
        }, "Default", 9);
        DockPanel.SetDock(clear, Dock.Right);
        filters.Children.Add(clear);
        filters.Children.Add(Row(T("来源", 13, Palette.Muted), source, T("时间", 13, Palette.Muted), period));
        Add(filters, 10);
        var range = Row(T("从", 13, Palette.Muted), fromDate, fromTime, T("至", 13, Palette.Muted), toDate, toTime);
        range.Visibility = codexPeriod == UsagePeriod.Custom ? Visibility.Visible : Visibility.Collapsed;
        Add(range, 8);
        Add(state, 10);
        Add(body, 4);
        Add(estimator, 12);

        Add(UsagePanel(location), 12);
        Add(quality, 8);
        Add(pricePanel, 10);
        Add(priceState, 4);
        var fields = Enumerable.Range(0, 3).Select(i => Field(settings.Rates?[i].ToString() ?? "", 75)).ToArray();
        var pricing = new Expander { Header = "未匹配模型的备用单价  ·  美元 / 百万 Tokens" };
        pricing.Content = Row(T("非缓存输入", 12), fields[0], T("缓存", 12), fields[1], T("输出", 12), fields[2],
            B("保存", () =>
            {
                double[]? rates = null;
                if (fields.Any(f => !string.IsNullOrWhiteSpace(f.Text)))
                {
                    rates = new double[3];
                    for (int i = 0; i < 3; i++)
                        if (!double.TryParse(fields[i].Text, NumberStyles.Float, CultureInfo.CurrentCulture, out rates[i]) ||
                            !double.IsFinite(rates[i]) || rates[i] < 0)
                        { Note("请输入三项非负单价，或全部留空以清除设置。"); return; }
                }
                Save(settings with { Rates = rates });
                Render();
            }, "Primary"));
        Add(pricing);
        period.SelectionChanged += (_, _) =>
        {
            inspectedModel = null;
            codexPeriod = (UsagePeriod)period.SelectedIndex;
            range.Visibility = codexPeriod == UsagePeriod.Custom ? Visibility.Visible : Visibility.Collapsed;
            Render();
        };
        source.SelectionChanged += (_, _) =>
        {
            if (source.SelectedIndex < 0) return;
            inspectedModel = null;
            codexProvider = source.SelectedIndex == 0 ? null : (string)source.SelectedItem;
            source.ToolTip = source.SelectedItem;
            Render();
        };
        fromDate.SelectedDateChanged += (_, _) => Render();
        toDate.SelectedDateChanged += (_, _) => Render();
        fromTime.TextChanged += (_, _) => Render();
        toTime.TextChanged += (_, _) => Render();
        try { prices = CodexPrices.Load(store); }
        catch (Exception) { /* Missing or invalid cache will be replaced on successful download. */ }
        Scan();

        async Task UpdatePrices()
        {
            priceState.Text = "正在检查模型价格…";
            try
            {
                prices = await prices.Update(store, cancel.Token);
                priceState.Text = $"Wei-Shaw  ·  {prices.Count} 个模型  ·  SHA256 已校验  ·  第三方费用仅供参考";
                Render();
            }
            catch (Exception ex)
            {
                priceState.Text = (prices.Count > 0 ? "使用本地缓存价格" : "在线价格不可用") + "  ·  " + ex.Message;
            }
            priceState.ToolTip = priceState.Text;
        }

        void Save(UsageSettings value)
        {
            settings = value;
            try { File.WriteAllText(config, JsonSerializer.Serialize(value)); }
            catch (Exception ex) { Note("本次设置仅在当前页面生效。" + ex.Message); }
        }
        void ChangeRoot(string? folder)
        {
            Save(settings with { Folder = folder });
            location.Children[0].Visibility = folder == null ? Visibility.Collapsed : Visibility.Visible;
            Scan();
        }
        async void Scan()
        {
            var root = settings.Folder ?? CodexUsage.DefaultFolder();
            path.ToolTip = path.Text = root;
            data = null;
            if (checking == null || checking.IsCompleted) checking = UpdatePrices();
            setCurrentCost(null);
            body.Children.Clear();
            pricePanel.Children.Clear();
            quality.Text = "";
            state.Text = "正在扫描本地会话…";
            filters.IsEnabled = bar.IsEnabled = location.IsEnabled = false;
            try
            {
                var scan = await Task.Run(() => CodexUsage.Scan(root, cancel.Token));
                if (cancel.IsCancellationRequested) return;
                var providers = scan.Entries.Select(e => e.Provider).Distinct().Order().ToList();
                var selected = codexProvider == null ? 0 : providers.IndexOf(codexProvider) + 1;
                providers.Insert(0, "全部来源");
                source.ItemsSource = providers;
                source.SelectedIndex = selected;
                data = scan;
                quality.Text = $"日志读取 {scan.Files - scan.Failed} / {scan.Files}    ·    无新增用量 {scan.Empty} 个文件    ·    排除重复 {scan.Replays} 条    ·    解析错误 {scan.Errors} 条";
                updated = DateTime.Now;
                Render();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { state.ToolTip = state.Text = "读取失败  ·  " + ex.Message; }
            finally
            {
                filters.IsEnabled = bar.IsEnabled = location.IsEnabled = true;
            }
        }
        void Render()
        {
            if (data == null) return;
            setCurrentCost(null);
            body.Children.Clear();
            pricePanel.Children.Clear();
            var today = updated.Date;
            if (codexPeriod == UsagePeriod.Custom)
            {
                bool ParseClock(string value, out TimeOnly clock) =>
                    TimeOnly.TryParseExact(value.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out clock);
                if (fromDate.SelectedDate is not DateTime first || toDate.SelectedDate is not DateTime last ||
                    !ParseClock(fromTime.Text, out var from) || !ParseClock(toTime.Text, out var to))
                {
                    state.ToolTip = state.Text = "请选择起止日期，时间使用 24 小时制，例如 09:30。";
                    return;
                }
                var begin = first.Date + from.ToTimeSpan();
                var finish = last.Date + to.ToTimeSpan();
                if (finish < begin || finish >= DateTime.MaxValue.AddMinutes(-1))
                {
                    state.ToolTip = state.Text = "请检查时间范围，结束时间应不早于开始时间。";
                    return;
                }
                customStart = begin;
                customFinish = finish;
            }
            var start = codexPeriod switch
            {
                UsagePeriod.Yesterday => today.AddDays(-1),
                UsagePeriod.Hour => updated.AddHours(-1),
                UsagePeriod.SixHours => updated.AddHours(-6),
                UsagePeriod.Day => updated.AddDays(-1),
                UsagePeriod.Week => today.AddDays(-6),
                UsagePeriod.Month => today.AddDays(-29),
                UsagePeriod.All => data.Entries.Select(e => e.Time.Date).DefaultIfEmpty(today).Min(),
                UsagePeriod.Custom => customStart,
                _ => today
            };
            var end = codexPeriod switch
            {
                UsagePeriod.Yesterday => today,
                UsagePeriod.Custom => customFinish.AddMinutes(1),
                UsagePeriod.Hour or UsagePeriod.SixHours or UsagePeriod.Day or UsagePeriod.Today => updated.AddTicks(1),
                _ => today.AddDays(1)
            };
            var rows = data.Entries.Where(e => (codexProvider == null || e.Provider == codexProvider)
                && e.Time >= start && e.Time < end).ToList();
            var sum = SumUsage(rows);
            double? Cost(UsageEvent e) => prices.Estimate(e, settings.Rates, settings.RuleFor(e));
            int matched = rows.Count(e => Cost(e).HasValue);
            string Price(IEnumerable<UsageEvent> group)
            {
                var costs = group.Select(Cost).OfType<double>().ToArray();
                if (costs.Length == 0) return "未计价";
                var amount = costs.Sum();
                return amount is > 0 and < .01 ? "<$0.01" : $"${amount:0.00}";
            }
            state.ToolTip = state.Text = data.Files == 0 ? "未找到 JSONL 日志，请检查数据目录。" :
                $"更新于 {updated:HH:mm:ss}    ·    " +
                (rows.Count == 0 ? "此时段暂无用量" : $"{rows.Count:N0} 次请求") + $"    ·    本地 {start:MM/dd HH:mm} – {end.AddTicks(-1):MM/dd HH:mm}";
            var cards = new UniformGrid { Columns = 3, Margin = new(-5, 0, -5, 0) };
            void Metric(string title, string value, string sub, string color, string icon)
            {
                var number = T(value, 23, bold: true);
                number.Margin = new(0, 6, 0, 2);
                number.ToolTip = value;
                var card = UsagePanel(new StackPanel { Children = {
                    Row(Glyph(icon, 14, color), T(title, 12, Palette.Secondary)), number, T(sub, 12, Palette.Muted) } });
                card.Margin = new(5);
                cards.Children.Add(card);
            }
            Metric("合计 Tokens", Compact(sum.Total), $"{sum.Total:N0} Tokens", Palette.Accent, "\uE9D9");
            Metric("输入 Tokens", Compact(sum.Input), $"{sum.Input:N0} Tokens", UsageColors[0], "\uE74A");
            Metric("缓存输入", Compact(sum.Cached), $"占输入 {sum.Cached / (double)Math.Max(1,sum.Input):P1}", UsageColors[1], "\uE950");
            Metric("输出 Tokens", Compact(sum.Output), $"{sum.Output:N0} Tokens", UsageColors[2], "\uE74B");
            Metric("请求数", $"{rows.Count:N0}", "非零用量事件", Palette.Accent, "\uE9D2");
            Metric("估算费用", Price(rows), matched < rows.Count ? $"已计价 {matched:N0} / {rows.Count:N0} 次" : "参考价格，非实际账单", UsageColors[3], "\uE8C7");
            body.Children.Add(cards);
            if (rows.Count > 0)
                pricePanel.Children.Add(ModelPrices(rows, prices, settings, inspectedModel,
                    e => inspectedModel = (e.Provider, e.Model), rule =>
                    {
                        var rules = (settings.Rules ?? []).Where(r => r.Provider != rule.Provider || r.Model != rule.Model);
                        Save(settings with { Rules = rules.Append(rule).ToArray() });
                        inspectedModel = (rule.Provider, rule.Model);
                        Render();
                    }));

            var duration = end - start;
            int minutes = codexPeriod is UsagePeriod.Today or UsagePeriod.Yesterday ? 60 :
                duration.TotalMinutes switch
                {
                    <= 120 => 1, <= 600 => 5, <= 1440 => 15, <= 4320 => 60,
                    _ => 1440 * Math.Max(1, (int)Math.Ceiling(duration.TotalDays / 120))
                };
            long ticks = minutes * TimeSpan.TicksPerMinute;
            int count = (int)((duration.Ticks - 1) / ticks + 1);
            string granularity = minutes switch
            {
                1 => "每分钟", 60 => "每小时", 1440 => "每天",
                >= 1440 => $"每 {minutes / 1440} 天", _ => $"每 {minutes} 分钟"
            };
            var bins = new Tokens[count];
            var costs = new double[count];
            foreach (var e in rows)
            {
                int i = (int)((e.Time - start).Ticks / ticks);
                bins[i] += e.Usage;
                costs[i] += Cost(e) ?? 0;
            }
            if (matched > 0 && matched == rows.Count) setCurrentCost(costs.Sum());
            DateTime BinStart(int i) => start.AddTicks(i * ticks);
            string Label(int i) => BinStart(i).ToString(minutes < 1440 ? (start.Date == end.AddTicks(-1).Date ? "HH:mm" : "MM/dd HH:mm") :
                duration.TotalDays > 365 ? "yy/MM/dd" : "MM/dd");
            string Interval(int i)
            {
                var until = (i + 1 == count ? end : BinStart(i + 1)).AddTicks(-1);
                return $"{BinStart(i):MM/dd HH:mm:ss} – {until:MM/dd HH:mm:ss}";
            }
            var chart = UsageChart(bins, Label, Interval, matched == 0 ? null : costs);
            var trend = UsagePanel(new StackPanel { Children = {
                T("使用趋势    ·    " + granularity, 15, bold:true), chart } });
            trend.Margin = new(0, 6, 0, 12);
            body.Children.Add(trend);
            UsageDetails(body, rows, sum, Price);
        }
    }

    string quotaPercent = "61", quotaExpense = "11.06";

    Border QuotaEstimator(out Action<double?> setCurrentCost)
    {
        var panel = new StackPanel();
        var percent = Field(quotaPercent, 104);
        var expense = Field(quotaExpense, 122);
        var full = T("—", 22, UsageColors[0], true);
        var remaining = T("—", 14, UsageColors[2], true);
        var note = T("", 12, Palette.Muted);
        var header = new DockPanel();
        double? currentCost = null;
        var use = B("带入筛选费用", () =>
        {
            if (currentCost is double value)
                expense.Text = value.ToString("0.00########", CultureInfo.InvariantCulture);
        }, Palette.Tint);
        use.Padding = new(10, 5, 10, 5);
        ToolTipService.SetShowOnDisabled(use, true);
        setCurrentCost = value =>
        {
            currentCost = value;
            use.IsEnabled = value.HasValue;
            use.Opacity = use.IsEnabled ? 1 : .5;
            use.ToolTip = value.HasValue ? $"复制当前筛选范围的估算费用 ${value:0.00}，请确认与额度周期一致"
                : "当前筛选需有用量且所有请求均已计价";
        };
        setCurrentCost(null);
        DockPanel.SetDock(use, Dock.Right);
        header.Children.Add(use);
        header.Children.Add(Row(Glyph("\uE8C7", 15, UsageColors[3]), T("额度预估器", 15, bold: true)));
        panel.Children.Add(header);
        var inputs = new UniformGrid { Columns = 3, Margin = new(0, 10, 0, 8) };
        void Column(string label, FrameworkElement field)
        {
            field.Margin = new(0, 5, 0, 0);
            field.HorizontalAlignment = HorizontalAlignment.Left;
            inputs.Children.Add(new StackPanel { Children = { T(label, 12, Palette.Muted), field } });
        }
        Column("已用额度（%）", percent);
        Column("已用估算费用（美元）", expense);
        Column("100% 预计费用", full);
        panel.Children.Add(inputs);
        panel.Children.Add(Row(remaining, note));

        void Calculate()
        {
            quotaPercent = percent.Text;
            quotaExpense = expense.Text;
            full.ToolTip = full.Text = "—";
            remaining.Text = "";
            note.Foreground = C(Palette.Amber);
            string p = percent.Text.Trim().Replace('％', '%');
            string amount = expense.Text.Trim().Replace('＄', '$');
            if (p.EndsWith('%')) p = p[..^1].Trim();
            if (amount.StartsWith('$')) amount = amount[1..].Trim();
            bool Number(string text, out decimal value) => decimal.TryParse(text,
                NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
            if (!Number(p, out var used) || used is <= 0 or > 100)
            {
                note.Text = "已用额度需大于 0% 且不超过 100%。";
                return;
            }
            if (!Number(amount, out var cost))
            {
                note.Text = "请输入非负的美元金额，例如 11.06。";
                return;
            }
            try
            {
                decimal total = cost / (used / 100m);
                full.ToolTip = full.Text = $"${total:N2}";
                remaining.Text = $"剩余 {100 - used:0.####}%  ≈  ${total - cost:N2}";
                note.Text = "按当前消耗比例推算，请使用同一额度周期的数据。";
                note.Foreground = C(Palette.Muted);
            }
            catch (ArithmeticException) { note.Text = "输入超出可计算范围。"; }
        }
        percent.TextChanged += (_, _) => Calculate();
        expense.TextChanged += (_, _) => Calculate();
        Calculate();
        return UsagePanel(panel);
    }

    double[]? EditModelRates(UsageEvent entry, double[]? values)
    {
        var panel = new StackPanel { Margin = new(22) };
        var dialog = new Window
        {
            Owner = this, Title = "自定义单价", Width = 436, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = C(Palette.Paper), FontFamily = FontFamily, Content = panel
        };
        var name = T($"{entry.Provider}  ·  {entry.Model}", 16, bold: true);
        name.ToolTip = name.Text;
        panel.Children.Add(name);
        panel.Children.Add(T("美元 / 百万 Tokens，所有输入长度使用相同单价。", 12, Palette.Muted));
        string[] labels = ["非缓存输入", "缓存读取", "输出"];
        var inputs = new TextBox[3];
        for (int i = 0; i < inputs.Length; i++)
        {
            inputs[i] = Field(values?[i].ToString("G15") ?? "", 226);
            var label = T(labels[i]);
            label.Width = 120;
            var row = Row(label, inputs[i]);
            row.Margin = new(0, 12, 0, 0);
            panel.Children.Add(row);
        }
        var error = T("", 12, Palette.Negative);
        error.Height = 30;
        panel.Children.Add(error);
        double[] result = new double[3];
        var save = B("保存并应用", () =>
        {
            for (int i = 0; i < 3; i++)
            {
                if (double.TryParse(inputs[i].Text, NumberStyles.Float, CultureInfo.CurrentCulture, out result[i])
                    && double.IsFinite(result[i]) && result[i] >= 0) continue;
                error.Text = labels[i] + "单价必须为非负数字。";
                inputs[i].Focus();
                return;
            }
            dialog.DialogResult = true;
        }, "Primary");
        save.IsDefault = true;
        var back = B("取消", () => dialog.DialogResult = false);
        back.IsCancel = true;
        var buttons = Row(back, save);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        panel.Children.Add(buttons);
        return dialog.ShowDialog() == true ? result : null;
    }

    Border ModelPrices(List<UsageEvent> rows, CodexPrices prices, UsageSettings settings,
        (string Provider, string Model)? selected, Action<UsageEvent> remember, Action<PriceRule> apply)
    {
        var latest = rows.GroupBy(e => (e.Provider, e.Model)).Select(g => g.MaxBy(e => e.Time)!)
            .OrderByDescending(e => e.Time).ToArray();
        var panel = new StackPanel();
        var header = new DockPanel();
        var units = T("美元 / 百万 Tokens", 12, Palette.Muted);
        DockPanel.SetDock(units, Dock.Right);
        header.Children.Add(units);
        var picker = new ComboBox
        {
            ItemsSource = latest.Select(e => $"{e.Provider}  ·  {e.Model}").ToArray(),
            SelectedIndex = Math.Max(0, Array.FindIndex(latest, e => (e.Provider, e.Model) == selected)),
            Width = 265
        };
        picker.ToolTip = "默认显示筛选范围内最近使用的模型，切换只影响单价展示";
        var tag = T("", 12, UsageColors[0]);
        header.Children.Add(Row(T("模型单价", 15, bold: true), picker, tag));
        panel.Children.Add(header);
        var rates = new StackPanel { Margin = new(0, 8, 0, 0) };
        panel.Children.Add(rates);

        void Show()
        {
            rates.Children.Clear();
            var entry = latest[picker.SelectedIndex];
            picker.ToolTip = $"{entry.Provider}  ·  {entry.Model}";
            var rule = settings.RuleFor(entry);
            var mode = rule?.Mode ?? Billing.Automatic;
            var active = prices.RateFor(entry, settings.Rates, rule);
            var tiers = prices.Tiers(entry.Model);
            tag.Text = picker.SelectedIndex == 0 ? "最近使用" : "";
            var modes = Choice("自动阶梯计费 固定标准单价 自定义单价");
            modes.MinWidth = 145;
            modes.SelectedIndex = (int)mode;
            void Edit()
            {
                var standard = tiers.FirstOrDefault();
                var initial = rule?.Rates ?? (standard == null ? settings.Rates :
                    [standard.Input * 1e6, standard.Cache * 1e6, standard.Output * 1e6]);
                var values = EditModelRates(entry, initial);
                if (values == null) { modes.SelectedIndex = (int)mode; return; }
                apply(new(entry.Provider, entry.Model, Billing.Custom, values));
            }
            modes.SelectionChanged += (_, _) =>
            {
                if (modes.SelectedIndex < 0 || modes.SelectedIndex == (int)mode) return;
                var next = (Billing)modes.SelectedIndex;
                if (next == Billing.Custom) Edit();
                else apply(new(entry.Provider, entry.Model, next, rule?.Rates));
            };
            var options = Row(T("计费模式", 13, Palette.Muted), modes);
            if (mode == Billing.Custom)
            {
                var edit = B("编辑单价", Edit);
                edit.Padding = new(10, 5, 10, 5);
                edit.Margin = new(10, 0, 0, 0);
                options.Children.Add(edit);
            }
            var hint = T(mode switch
            {
                Billing.Standard => "始终按基础档计价，不加收长上下文费用",
                Billing.Custom => "仅用于此来源和模型",
                _ => "按单次输入量匹配价格档位"
            }, 12, Palette.Muted);
            hint.Margin = new(12, 0, 0, 0);
            options.Children.Add(hint);
            options.Margin = new(0, 0, 0, 5);
            rates.Children.Add(options);
            if (active == null)
            {
                rates.Children.Add(T("暂无匹配价格，可选择自定义单价或在页底设置备用单价。", 12, Palette.Muted));
                return;
            }
            bool manual = tiers.Count == 0;
            if (manual || mode != Billing.Automatic) tiers = [active];
            void Line(string title, string input, string cache, string output, bool highlight = false)
            {
                var line = new Grid { Height = 25 };
                foreach (int weight in new[] { 37, 21, 21, 21 })
                    line.ColumnDefinitions.Add(new() { Width = new(weight, GridUnitType.Star) });
                string[] cells = [title, input, cache, output];
                for (int i = 0; i < cells.Length; i++)
                {
                    var cell = T(cells[i], highlight ? 14 : 12, highlight ?
                        (i == 0 ? Palette.Text : UsageColors[i - 1]) : Palette.Muted, highlight);
                    cell.TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right;
                    cell.ToolTip = cells[i];
                    Grid.SetColumn(cell, i);
                    line.Children.Add(cell);
                }
                rates.Children.Add(line);
            }
            Line("单次输入量", "非缓存输入", "缓存读取", "输出");
            string Price(double value) => $"${value * 1e6:0.00######}";
            for (int i = 0; i < tiers.Count; i++)
            {
                var tier = tiers[i];
                var level = mode == Billing.Custom ? "自定义单价" : manual ? "备用单价" : tiers.Count == 1 ? "标准价" :
                    i == 0 ? $"≤ {tiers[1].Threshold:N0}" :
                    i == tiers.Count - 1 ? $"> {tier.Threshold:N0}" :
                    $"{tier.Threshold + 1:N0} – {tiers[i + 1].Threshold:N0}";
                bool current = tier == active;
                if (current && tiers.Count > 1) level += "  ·  最近请求";
                Line(level, Price(tier.Input), Price(tier.Cache), Price(tier.Output), current);
            }
        }
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex < 0) return;
            remember(latest[picker.SelectedIndex]);
            Show();
        };
        Show();
        var card = UsagePanel(panel);
        card.Margin = new(0, 6, 0, 6);
        return card;
    }

    static FrameworkElement UsageChart(Tokens[] bins, Func<int,string> label, Func<int,string> interval, double[]? cost)
    {
        var plot = new Canvas { Height = 230, ClipToBounds = true, Background = Brushes.Transparent };
        string[] names = ["输入", "缓存", "输出", "费用（美元）"];
        var legend = Row(Enumerable.Range(0, cost == null ? 3 : 4)
            .Select(i => T("●  " + names[i], 12, UsageColors[i])).ToArray());
        legend.HorizontalAlignment = HorizontalAlignment.Center;
        var tooltip = new ToolTip { Placement = PlacementMode.Mouse, IsHitTestVisible = false };
        plot.ToolTip = tooltip;
        ToolTipService.SetInitialShowDelay(plot, 50);
        ToolTipService.SetShowDuration(plot, 60000);
        const double left = 60, top = 20, height = 175;
        double width = 0;
        double X(int i) => left + width * (bins.Length == 1 ? .5 : i / (bins.Length - 1d));
        var guide = new Border { Width = 1, Height = height, Background = C("#8B96AD"), Visibility = Visibility.Hidden };
        plot.MouseLeave += (_, _) => guide.Visibility = Visibility.Hidden;
        plot.MouseMove += (_, e) =>
        {
            if (width <= 0) return;
            int i = (int)Math.Round(Math.Clamp((e.GetPosition(plot).X - left) / width, 0, 1) * (bins.Length - 1));
            var t = bins[i];
            Canvas.SetLeft(guide, X(i));
            guide.Visibility = Visibility.Visible;
            tooltip.Content = $"{interval(i)}\n合计 {t.Total:N0}\n输入  {t.Input:N0}\n缓存  {t.Cached:N0}\n输出  {t.Output:N0}" +
                (cost == null ? "" : $"\n估算  ${cost[i]:0.00##}");
        };
        plot.SizeChanged += (_, _) =>
        {
            plot.Children.Clear();
            width = plot.ActualWidth - left - (cost == null ? 32 : 78);
            if (width <= 0) return;
            void At(FrameworkElement item, double x, double y)
            {
                Canvas.SetLeft(item, x);
                Canvas.SetTop(item, y);
                plot.Children.Add(item);
            }
            double max = Math.Max(1, bins.Max(t => Math.Max(t.Input, t.Output)));
            double dollars = cost == null ? 0 : Math.Max(.0004, cost.Max());
            for (int i = 0; i <= 4; i++)
            {
                double y = top + height * (1 - i / 4d);
                At(new Border { Background = C(Palette.Outline), Height = 1, Width = width }, left, y);
                At(T(max < 4 ? $"{max*i/4:0.##}" : Compact((long)Math.Round(max*i/4)), 11, Palette.Muted), 0, y - 8);
                if (cost != null) At(T("$" + (dollars * i / 4).ToString(dollars < .04 ? "0.0000" : "0.00"), 11, Palette.Muted), left + width + 7, y - 8);
            }
            int intervals = Math.Min(bins.Length - 1, Math.Max(1, (int)(width / 88)));
            for (int j = 0; j <= intervals; j++)
            {
                int i = (int)Math.Round(j * (bins.Length - 1d) / Math.Max(1, intervals));
                var text = T(label(i), 11, Palette.Muted);
                text.TextAlignment = TextAlignment.Center;
                text.Width = 88;
                At(text, Math.Min(X(i) - 44, plot.ActualWidth - 88), height + top + 6);
            }
            void Series(int index, Func<int,double> value, double scale)
            {
                var line = new System.Windows.Shapes.Polyline { Stroke = C(UsageColors[index]),
                    StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
                for (int i = 0; i < bins.Length; i++)
                    line.Points.Add(new Point(X(i), top + height * (1 - value(i) / scale)));
                plot.Children.Add(line);
                var last = line.Points[^1];
                At(new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = line.Stroke }, last.X - 3, last.Y - 3);
            }
            Series(0, i => bins[i].Input, max);
            Series(1, i => bins[i].Cached, max);
            Series(2, i => bins[i].Output, max);
            if (cost != null) Series(3, i => cost[i], dollars);
            At(guide, left, top);
        };
        return new StackPanel { Children = { plot, legend } };
    }

    static void UsageDetails(StackPanel body, List<UsageEvent> rows, Tokens sum, Func<IEnumerable<UsageEvent>,string> price)
    {
        var sources = new StackPanel { Children = { T("来源", 15, bold: true) } };

        void Pair(StackPanel host, string name, string value)
        {
            var panel = new DockPanel { Margin = new(0, 9, 0, 0) };
            var right = T(value, 12);
            DockPanel.SetDock(right, Dock.Right);
            panel.Children.Add(right);
            var title = T(name, 12, Palette.Muted);
            title.ToolTip = name;
            panel.Children.Add(title);
            host.Children.Add(panel);
        }
        foreach (var group in rows.GroupBy(e => e.Provider).OrderByDescending(g => SumUsage(g).Total))
        {
            long total = SumUsage(group).Total;
            double share = total / (double)sum.Total;
            Pair(sources, group.Key, $"{share:P1}");
            var track = new Grid { Height = 5, Margin = new(0, 6, 0, 4), Background = C(Palette.Subtle) };
            track.ColumnDefinitions.Add(new() { Width = new(share, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new() { Width = new(1-share, GridUnitType.Star) });
            track.Children.Add(new Border { Background = C(UsageColors[0]) });
            sources.Children.Add(track);
            sources.Children.Add(T($"{Compact(total)} Tokens    ·    {group.Count():N0} 次请求    ·    {price(group)}", 11, Palette.Muted));
        }
        if (rows.Count == 0) sources.Children.Add(T("暂无用量", 12, Palette.Muted));
        var sourceCard = UsagePanel(sources);
        sourceCard.Margin = new(0, 0, 0, 12);
        body.Children.Add(sourceCard);
        var table = new Grid { Margin = new(0, 8, 0, 0) };
        foreach (int weight in new[] { 17, 17, 7, 10, 10, 9, 10, 10, 13 })
            table.ColumnDefinitions.Add(new() { Width = new(weight, GridUnitType.Star) });
        void Line(params string[] cells)
        {
            int row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new() { Height = new(34) });
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = T(cells[i], 12, row == 0 ? Palette.Muted : Palette.Text);
                cell.ToolTip = cells[i];
                cell.TextAlignment = i < 2 ? TextAlignment.Left : TextAlignment.Right;
                cell.Margin = new(0, 0, 4, 0);
                Grid.SetColumn(cell, i);
                Grid.SetRow(cell, row);
                table.Children.Add(cell);
            }
        }
        Line("来源", "模型", "请求", "输入", "缓存", "命中率", "输出", "合计", "估算费用");
        foreach (var g in rows.GroupBy(e => (e.Provider, e.Model)).OrderByDescending(g => SumUsage(g).Total))
        {
            var t = SumUsage(g);
            Line(g.Key.Provider, g.Key.Model, $"{g.Count():N0}", Compact(t.Input), Compact(t.Cached),
                $"{t.Cached/(double)Math.Max(t.Input,1):P1}", Compact(t.Output), Compact(t.Total), price(g));
        }
        body.Children.Add(UsagePanel(new StackPanel { Children = { T("模型明细", 15, bold: true),
            table } }));
    }
}
