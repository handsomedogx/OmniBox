using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Box
{
    static readonly HttpClient ExchangeClient = new()
    {
        Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 512_000
    };
    static readonly string[] CurrencyNames =
    [
        "USD  美元", "CNY  人民币", "EUR  欧元", "JPY  日元", "HKD  港币", "GBP  英镑",
        "TWD  新台币", "KRW  韩元", "SGD  新加坡元", "AUD  澳元", "CAD  加拿大元", "CHF  瑞士法郎",
        "NZD  新西兰元", "MOP  澳门元", "THB  泰铢", "MYR  马来西亚林吉特", "VND  越南盾",
        "IDR  印尼盾", "PHP  菲律宾比索", "INR  印度卢比", "RUB  俄罗斯卢布", "TRY  土耳其里拉",
        "AED  阿联酋迪拉姆", "SAR  沙特里亚尔", "BRL  巴西雷亚尔", "MXN  墨西哥比索",
        "ZAR  南非兰特", "SEK  瑞典克朗", "NOK  挪威克朗", "DKK  丹麦克朗", "PLN  波兰兹罗提"
    ];
    record ExchangeQuote(DateOnly Date, string Base, string Quote, decimal Rate);

    static Dictionary<string, ExchangeQuote> ReadExchangeRates(byte[] bytes)
    {
        var rows = JsonSerializer.Deserialize<ExchangeQuote[]>(bytes, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("汇率表为空");
        var rates = new Dictionary<string, ExchangeQuote>();
        foreach (var q in rows)
        {
            if (q == null || !CurrencyNames.Any(name => name[..3] == q.Quote)) continue;
            if (q.Base != "USD" || q.Date == default ||
                q.Rate <= 0 || !rates.TryAdd(q.Quote, q)) throw new InvalidDataException("汇率数据异常");
        }
        if (!rates.ContainsKey("CNY") || !rates.ContainsKey("EUR")) throw new InvalidDataException("汇率表不完整");
        return rates;
    }

    void CurrencyPage()
    {
        var cache = Path.Combine(store, "exchange-rates.json");
        Dictionary<string, ExchangeQuote> quotes = [];
        try { if (File.Exists(cache)) quotes = ReadExchangeRates(File.ReadAllBytes(cache)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { }

        var amount = Field("100", 160);
        amount.FontSize = 22;
        amount.Width = double.NaN;
        amount.VerticalContentAlignment = VerticalAlignment.Center;
        var result = T("—", 26, Palette.Positive, true);
        var caption = T("", 13, Palette.Secondary);
        var state = T("", 12, Palette.Muted);
        var input = Field("", 135);
        var manual = new CheckBox { Content = "手动汇率", VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetHelpText(amount, "输入金额");
        System.Windows.Automation.AutomationProperties.SetHelpText(input, "输入汇率");
        manual.SetResourceReference(StyleProperty, "Switch");
        (string From, string To, string Title)[] shortcuts =
        [
            ("CNY", "USD", "人民币 → 美元"),
            ("USD", "CNY", "美元 → 人民币"),
            ("TWD", "CNY", "台币 → 人民币"),
            ("HKD", "CNY", "港币 → 人民币"),
            ("JPY", "CNY", "日元 → 人民币")
        ];
        var quick = new UniformGrid { Columns = shortcuts.Length };
        ComboBox Currency(int index) => new()
        {
            ItemsSource = CurrencyNames, SelectedIndex = index, IsTextSearchEnabled = true,
            MaxDropDownHeight = 340,
            HorizontalContentAlignment = HorizontalAlignment.Left
        };
        var from = Currency(0);
        var to = Currency(1);
        string Code(ComboBox box) => CurrencyNames[box.SelectedIndex][..3];
        string? converted = null;
        bool swapping = false;
        ToolSnapshot? pending = null;
        bool waitingForRate = false;
        var delay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        void Flush()
        {
            delay.Stop();
            waitingForRate = false;
            if (pending != null) RememberTool(CurrencyTool, pending);
            pending = null;
        }
        delay.Tick += (_, _) => Flush();
        amount.Unloaded += (_, _) => Flush();
        var copy = B("复制结果", () =>
        {
            if (converted == null) return;
            Flush();
            try { Clipboard.SetText(converted); }
            catch (Exception ex) { Note(ex.Message); }
        });
        var unit = T("", 13, Palette.Muted);
        var target = T("", 13, Palette.Muted);
        Button refresh = null!;
        refresh = B("更新汇率", RefreshRates, "Primary");
        HistoryHeader(CurrencyTool, () =>
        {
            Flush();
            ShowToolLog(CurrencyTool, entry =>
            {
                swapping = true;
                try
                {
                    from.SelectedIndex = Array.FindIndex(CurrencyNames, name => name[..3] == entry.Action[..3]);
                    to.SelectedIndex = Array.FindIndex(CurrencyNames, name => name[..3] == entry.Action[^3..]);
                    amount.Text = entry.Input;
                    manual.IsChecked = from.SelectedIndex != to.SelectedIndex;
                    input.Text = entry.Extra;
                }
                finally { swapping = false; }
                Calculate(false);
            });
        }, refresh);
        Add(state, 7);

        var form = new StackPanel { Margin = new(4, 6, 4, 6) };
        var pair = new Grid();
        pair.ColumnDefinitions.Add(new());
        pair.ColumnDefinitions.Add(new() { Width = new(72) });
        pair.ColumnDefinitions.Add(new());
        void Side(int column, string title, ComboBox box, FrameworkElement value)
        {
            box.Margin = new(0, 7, 0, 10);
            value.Height = 47;
            var side = new StackPanel { Children = { T(title, 12, Palette.Muted), box, value } };
            Grid.SetColumn(side, column);
            pair.Children.Add(side);
        }
        Side(0, "原始金额", from, amount);
        Side(2, "换算结果", to, result);
        var swap = B("⇄", Swap, Palette.Tint, 8);
        swap.FontSize = 21;
        swap.Padding = new(0);
        swap.Width = swap.Height = 39;
        swap.HorizontalContentAlignment = HorizontalAlignment.Center;
        swap.ToolTip = "互换币种，保留输入金额";
        Grid.SetColumn(swap, 1);
        pair.Children.Add(swap);
        form.Children.Add(pair);
        var lower = new DockPanel { Margin = new(0, 14, 0, 4) };
        DockPanel.SetDock(copy, Dock.Right);
        lower.Children.Add(copy);
        lower.Children.Add(caption);
        form.Children.Add(lower);

        var overrideRow = Row(manual, unit, input, target);
        input.ToolTip = "输入每 1 单位原币对应的目标币金额";
        overrideRow.Margin = new(0, 8, 0, 0);
        form.Children.Add(overrideRow);
        Add(UsagePanel(form), 18);
        Add(T("快捷换算", 15, bold: true), 22);
        foreach (var pairChoice in shortcuts)
        {
            var button = B(pairChoice.Title, () =>
            {
                if (Code(from) == pairChoice.From && Code(to) == pairChoice.To) return;
                swapping = true;
                from.SelectedIndex = Array.FindIndex(CurrencyNames, name => name[..3] == pairChoice.From);
                to.SelectedIndex = Array.FindIndex(CurrencyNames, name => name[..3] == pairChoice.To);
                swapping = false;
                ChangePair();
            }, pad: 4);
            button.Margin = new(3);
            button.FontSize = 13;
            button.FontWeight = FontWeights.SemiBold;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            quick.Children.Add(button);
        }
        Add(quick);
        quick.Margin = new(-3, 7, -3, 0);
        Add(T("切换方向时保留金额并恢复参考汇率。参考汇率不含手续费或银行点差。", 12, Palette.Muted));

        decimal? Rate(string code) => code == "USD" ? 1 : quotes.GetValueOrDefault(code)?.Rate;
        decimal? Cross(string a, string b) => a == b ? 1 : Rate(b) / Rate(a);
        static bool Number(string s, out decimal n) => decimal.TryParse(s.Trim(),
            NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n);
        static string Display(decimal n) => n is > 0 and < .01m ? n.ToString("0.00########") : n.ToString("N2");
        void Swap()
        {
            bool custom = manual.IsChecked == true;
            if (!Number(input.Text, out var rate) || rate <= 0) rate = 0;
            swapping = true;
            (from.SelectedIndex, to.SelectedIndex) = (to.SelectedIndex, from.SelectedIndex);
            if (custom) input.Text = rate == 0 ? "" : (1m / rate).ToString("0.############################", CultureInfo.InvariantCulture);
            swapping = false;
            Calculate();
        }
        void ChangePair()
        {
            if (swapping) return;
            manual.IsChecked = false;
            Calculate();
        }
        void Calculate(bool save = true)
        {
            if (swapping) return;
            if (save) { delay.Stop(); pending = null; waitingForRate = false; }
            string a = Code(from), b = Code(to);
            manual.IsEnabled = a != b;
            bool custom = manual.IsEnabled && manual.IsChecked == true;
            unit.Text = $"1 {a} =";
            target.Text = b;
            input.IsEnabled = custom;
            if (!custom) input.Text = Cross(a, b)?.ToString("0.############", CultureInfo.InvariantCulture) ?? "";
            for (int i = 0; i < shortcuts.Length; i++)
            {
                var button = (Button)quick.Children[i];
                bool active = shortcuts[i].From == a && shortcuts[i].To == b;
                button.Background = C(active ? Palette.Tint : Palette.Panel);
                button.BorderBrush = C(active ? Palette.Focus : Palette.Outline);
                button.Foreground = C(active ? Palette.Accent : Palette.Secondary);
            }

            copy.IsEnabled = false;
            copy.Opacity = .45;
            converted = null;
            result.ToolTip = result.Text = "—";
            if (!Number(amount.Text, out var n))
            {
                caption.Text = "请输入非负金额，小数点请用 .";
                return;
            }
            decimal? value = Cross(a, b);
            if (custom) value = Number(input.Text, out var v) && v > 0 ? v : null;
            if (value == null)
            {
                waitingForRate = !custom && (save || waitingForRate);
                caption.Text = custom ? "请输入大于 0 的汇率。" : "暂无参考汇率，可勾选手动汇率。";
                return;
            }
            try
            {
                decimal total = n * value.Value;
                converted = total.ToString(total is > 0 and < .01m ? "0.00########" : "0.00", CultureInfo.InvariantCulture);
                result.ToolTip = result.Text = Display(total) + " " + b;
                if (save || pending != null || waitingForRate)
                {
                    waitingForRate = false;
                    pending = new(DateTimeOffset.Now, $"{a} → {b}", amount.Text,
                        value.Value.ToString("0.############################", CultureInfo.InvariantCulture), converted);
                    delay.Start();
                }
                copy.IsEnabled = true;
                copy.Opacity = 1;
                var dates = new[] { a, b }.Where(quotes.ContainsKey).Select(k => quotes[k].Date.ToString("yyyy-MM-dd")).Distinct();
                caption.Text = custom ? "已使用手动汇率，仅适用于当前币种对。" :
                    a == b ? "相同币种，按 1:1 换算" : "参考汇率日期  ·  " + string.Join(" / ", dates);
            }
            catch (OverflowException) { caption.Text = "金额超出可计算范围。"; }
        }
        async void RefreshRates()
        {
            refresh.IsEnabled = false;
            state.ToolTip = null;
            state.Text = quotes.Count == 0 ? "正在获取 Frankfurter 参考汇率…" : "正在更新 Frankfurter 汇率，暂用本地缓存…";
            try
            {
                var bytes = await ExchangeClient.GetByteArrayAsync("https://api.frankfurter.dev/v2/rates?base=USD");
                quotes = ReadExchangeRates(bytes);
                state.Text = $"Frankfurter  ·  更新于 {DateTime.Now:HH:mm}  ·  每日参考汇率";
                try
                {
                    string temp = cache + "." + Guid.NewGuid().ToString("N");
                    try { await File.WriteAllBytesAsync(temp, bytes); File.Move(temp, cache, true); }
                    finally { File.Delete(temp); }
                }
                catch (Exception) { state.Text += "  ·  缓存保存失败"; }
            }
            catch (Exception ex)
            {
                state.Text = quotes.Count == 0 ? "汇率获取失败，可输入手动汇率。" : "汇率更新失败，正在使用本地缓存。";
                state.ToolTip = ex.Message;
            }
            finally { refresh.IsEnabled = true; Calculate(false); }
        }
        amount.TextChanged += (_, _) => Calculate();
        input.TextChanged += (_, _) => { if (input.IsEnabled) Calculate(); };
        from.SelectionChanged += (_, _) => ChangePair();
        to.SelectionChanged += (_, _) => ChangePair();
        manual.Click += (_, _) => Calculate();

        Calculate(false);
        if (!IsCheckRun) RefreshRates();
    }
}
