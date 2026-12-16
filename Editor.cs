using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;
using Microsoft.Win32;

partial class Box
{
    Action<KeyEventArgs>? shortcut;
    static string Clock(double value)
    {
        var t = TimeSpan.FromSeconds(Math.Round(value, 3));
        return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds:000}";
    }

    static async Task<(int LongCount, double Longest, int Unknown)> GifLengths(
        Job[] jobs, double firstDuration, Func<string, Task<(double duration, bool audio)>> probe)
    {
        int count = 0, unknown = 0;
        double longest = 0;
        for (int i = 0; i < jobs.Length; i++)
        {
            var job = jobs[i];
            // End == 0 means this file's own end, even when the preview was very short.
            if (job.End > 0 && job.End - job.Start <= 30) continue;
            double duration;
            try { duration = i == 0 ? firstDuration : (await probe(job.File)).duration; }
            catch (Exception e) when (e is not OperationCanceledException) { unknown++; continue; }
            if (!double.IsFinite(duration) || duration <= 0) { unknown++; continue; }
            double seconds = (job.End == 0 ? duration : Math.Min(job.End, duration)) - job.Start;
            if (seconds <= 30) continue;
            count++;
            longest = Math.Max(longest, seconds);
        }
        return (count, longest, unknown);
    }
    async Task Edit(int id, string[] files)
    {
        var src = files[0];
        var header = new DockPanel();
        var pick = B("更换文件", () => Pick(id)); DockPanel.SetDock(pick, Dock.Right); header.Children.Add(pick);
        var title = ToolHeading(id); title.Margin = new(0, 0, 16, 0); header.Children.Add(title);
        var name = T((files.Length > 1 ? $"{files.Length} 项 · 预览首项  " : "") + Path.GetFileName(src), 13, Palette.Muted); name.ToolTip = string.Join("\n", files); header.Children.Add(name); Add(header, 0);
        var token = timer;
        var data = await Engine.Probe(src);
        if (timer != token) return;
        double total = data.duration;
        if (!double.IsFinite(total) || total <= 0) throw new Exception("无法读取文件时长");
        bool gif = id == 11, audio = id == 1;
        double a = 0, b = gif ? Math.Min(total, 5) : total, pos = 0, span = total, left = 0;
        bool playing = false, preview = false, editing = false, failed = false;
        var layout = new Grid(); layout.ColumnDefinitions.Add(new()); layout.ColumnDefinitions.Add(new() { Width = new(238) });
        var stage = new Grid { Background = C(audio ? Palette.Panel : "#101420"), ClipToBounds = true };
        var media = player = new MediaElement { LoadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Stretch = Stretch.Uniform };
        stage.Children.Add(media);
        var fallback = T(audio ? "♫  音频预览" : "", 17, audio ? Palette.Accent : "OnPrimary"); fallback.HorizontalAlignment = HorizontalAlignment.Center;
        stage.Children.Add(fallback);
        layout.Children.Add(new Border { Background = stage.Background, Child = stage, CornerRadius = new(10), Padding = new(5) });
        var panel = new StackPanel { Margin = new(16, 0, 0, 0) }; Grid.SetColumn(panel, 1); layout.Children.Add(panel);
        void Side(FrameworkElement el, int top = 9) { el.Margin = new(0, top, 0, 0); panel.Children.Add(el); }
        var mode = Choice("保留区间 删除区间");
        var fmt = Choice(formats[id].ToUpperInvariant()); fmt.MinWidth = 70;
        var width = Choice("480 320 640 800 960"); var fps = Choice("12 8 15 20 24"); width.MinWidth = fps.MinWidth = 68;
        if (gif) Side(Row(T("宽"), width, T("帧率"), fps), 0);
        else Side(Row(mode, fmt), 0);
        var start = Field(Clock(a), 124); var end = Field(Clock(b), 124);
        var summary = T("", 13, Palette.Accent); var result = T("", 13, Palette.Muted);
        var track = new Canvas { Height = 56, Background = C(Palette.Subtle), ClipToBounds = true };
        var selected = new Rectangle { Height = 36 }; var head = new Rectangle { Width = 2, Height = 56, Fill = C(Palette.Text) };
        var l = new Border { Width = 12, Height = 44, CornerRadius = new(4), Cursor = Cursors.SizeWE };
        var r = new Border { Width = 12, Height = 44, CornerRadius = new(4), Cursor = Cursors.SizeWE };
        for (int i = 0; i <= 40; i++)
        {
            var tick = new Rectangle { Width = 1, Height = i % 5 == 0 ? 22 : 9, Fill = C("#66728A") }; track.Children.Add(tick); Canvas.SetTop(tick, 28 - tick.Height / 2);
        }
        var saved = new Canvas { IsHitTestVisible = false }; track.Children.Add(saved);
        foreach (var el in new FrameworkElement[] { selected, l, r, head }) track.Children.Add(el);
        Canvas.SetTop(selected, 10); Canvas.SetTop(l, 6); Canvas.SetTop(r, 6);

        var ruler = new Canvas { Height = 17 }; var stamps = Enumerable.Range(0, 5).Select(_ => T("", 11, Palette.Muted)).ToArray(); foreach (var stamp in stamps) { stamp.FontFamily = new("Consolas"); ruler.Children.Add(stamp); }
        var times = T("", 13, Palette.Secondary); times.FontFamily = new("Consolas");
        var zoom = T("1×", 12);
        Button play = null!;
        List<(double a, double b)> ranges = [(a, b)];
        int active = 0;

        var picker = new ComboBox { Width = 266 };
        bool refreshing = false;
        List<(double a, double b)> playback = [];
        int segment = 0;
        List<(double a, double b)> Output() => Engine.Plan(ranges, total, mode.SelectedIndex == 1);
        void RefreshPicker()
        {
            refreshing = true;
            picker.ItemsSource = ranges.Select((v, i) => $"{i + 1} / {ranges.Count}    {Clock(v.a)} – {Clock(v.b)}").ToArray();
            picker.SelectedIndex = active; refreshing = false;
        }
        void SelectRange(int i)
        {
            active = i; (a, b) = ranges[i]; Sync(); Seek(a);
        }
        void NewRange()
        {
            if (!Valid()) return;
            var gaps = Engine.Plan(ranges, total, true).Where(g => g.b - g.a >= .002).ToList();
            if (gaps.Count == 0) { Note("当前已选满全片。请先缩短已有区间，再添加下一段。"); return; }
            var gap = gaps.FirstOrDefault(g => pos >= g.a && pos < g.b - .001);
            if (gap == default) gap = gaps.FirstOrDefault(g => g.a >= pos, gaps[0]);
            var x = pos >= gap.a && pos < gap.b - .001 ? pos : gap.a;
            ranges.Add((x, Math.Min(x + 5, gap.b))); SelectRange(ranges.Count - 1);
        }
        void PreviewOutput()
        {
            if (!Valid()) return;
            playback = Output(); segment = 0;
            if (playback.Count == 0) { Note("删除后没有剩余内容"); return; }
            Seek(playback[0].a); Play(true, true);
        }
        play = B("播放", () => Play(!playing), "Primary");
        Side(T("起点    I", 12, Palette.Muted), 14);
        Side(Row(start, B("设为起点", () => Mark(true), "Default", 9)), 4);
        Side(T("终点    O", 12, Palette.Muted));
        Side(Row(end, B("设为终点", () => Mark(false), "Default", 9)), 4);
        Side(summary, 15); Side(result, 5);
        Side(Row(B("预览选区", () => { if (Valid()) { playback = [(a, b)]; segment = 0; Seek(a); Play(true, true); } }, Palette.Tint), B("全部重置", () => { ranges = [(0, total)]; active = 0; RefreshPicker(); a = 0; b = total; left = 0; span = total; Sync(); Seek(0); })), 14);
        var dest = T("", 12, Palette.Muted);
        void Destination() { dest.Text = dir == "" ? "源文件目录" : dir; dest.ToolTip = dir == "" ? Path.GetDirectoryName(src) : dir; }
        Destination();
        Side(Row(B("输出位置", () =>
        {
            var d = new OpenFolderDialog(); if (d.ShowDialog() == true) { dir = d.FolderName; File.WriteAllText(store + "/dir", dir); Destination(); }
        }), B("恢复默认", () => { dir = ""; File.WriteAllText(store + "/dir", dir); Destination(); })), 15); Side(dest, 5);
        void Resize() => layout.Height = Math.Clamp(ActualHeight - (gif ? 368 : 416), 365, 820);
        TrackSize(layout, Resize);
        Add(layout, 13);
        if (!gif)
        {
            picker.SelectionChanged += (_, _) => { if (!refreshing && picker.SelectedIndex >= 0) { SelectRange(picker.SelectedIndex); track.Focusable = true; track.Focus(); } };
            Add(Row(picker, B("＋ 添加区间", NewRange, Palette.Tint, 9), B("移除", () =>
            {
                if (ranges.Count == 1) { Note("至少保留一个区间"); return; }
                ranges.RemoveAt(active); SelectRange(Math.Min(active, ranges.Count - 1));
            }, "Default", 9), B("预览成片", PreviewOutput, "Default", 9)), 7);
        }
        Add(ruler, 8); Add(track, 3);
        var bar = new DockPanel();
        var zoomBar = Row(B("−", () => Zoom(0.5)), zoom, B("+", () => Zoom(2)));
        DockPanel.SetDock(zoomBar, Dock.Right); bar.Children.Add(zoomBar);
        bar.Children.Add(Row(play, B("−1 秒", () => Seek(pos - 1)), B("+1 秒", () => Seek(pos + 1)), times)); Add(bar, 9);
        var bottom = new DockPanel();
        var export = B(gif ? "导出 GIF" : "导出文件", async () =>
        {
            if (!Valid()) return;
            if (Output().Count == 0) { Note("请先选择要删除的部分"); return; }
            var cuts = ranges.Select(v => (v.a, v.b == total ? 0 : v.b)).ToArray();
            var batch = files.Select(file => new Job(id, file, dir, fmt.SelectedItem.ToString()!.ToLowerInvariant(),
                a, b == total ? 0 : b, mode.SelectedIndex == 1, Width: int.Parse(width.SelectedItem.ToString()!),
                Fps: int.Parse(fps.SelectedItem.ToString()!), Ranges: cuts)).ToArray();
            if (gif)
            {
                int version = navigationVersion;
                var view = page;
                var previous = result.Text;
                view.IsEnabled = false;
                result.Text = "正在检查 GIF 时长…";
                try
                {
                    bool Current() => IsEnabled && navigationVersion == version && timer == token;
                    var lengths = await GifLengths(batch, total, file =>
                        Current() ? Engine.Probe(file) : throw new OperationCanceledException());
                    if (!Current()) return;
                    if (lengths.LongCount > 0 || lengths.Unknown > 0)
                    {
                        string warning = lengths.LongCount > 0 ? $"有 {lengths.LongCount} 个 GIF 超过 30 秒，最长 {lengths.Longest:0.###} 秒。\n" : "";
                        if (lengths.Unknown > 0) warning += $"有 {lengths.Unknown} 个文件无法预先确认时长。\n";
                        if (MessageBox.Show(this, warning + "较长的 GIF 会占用较多内存和磁盘空间，继续导出？",
                            "OmniBox", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    }
                }
                catch (OperationCanceledException) { return; }
                finally { view.IsEnabled = true; result.Text = previous; }
            }
            foreach (var job in batch) queue.Enqueue(job);
            Home(5); ProcessQueue();
        }, "Primary", 24);
        DockPanel.SetDock(export, Dock.Right); bottom.Children.Add(export);
        bottom.Children.Add(T("拖动两端选区  ·  空格播放  ·  ← → 微调 0.1 秒  ·  I / O 标记起止", 12, Palette.Muted)); Add(bottom, 11);
        double W() => Math.Max(1, track.ActualWidth - 16);
        double X(double t) => 8 + (t - left) / span * W();
        void Draw()
        {
            var color = mode.SelectedIndex == 1 ? Palette.Negative : Palette.Accent;
            for (int i = 0; i <= 40; i++) Canvas.SetLeft(track.Children[i], 8 + W() * i / 40);
            for (int i = 0; i < 5; i++) { var stamp = stamps[i]; stamp.Text = Clock(left + i * span / 4); stamp.Measure(new Size(double.PositiveInfinity, 20)); Canvas.SetLeft(stamp, (W() + 16 - stamp.DesiredSize.Width) * i / 4); }
            l.Background = r.Background = C(color); selected.Fill = C(color); selected.Opacity = .35;
            Canvas.SetLeft(l, X(a) - 6); Canvas.SetLeft(r, X(b) - 6); Canvas.SetLeft(head, X(pos) - 1);
            Canvas.SetLeft(selected, X(a)); selected.Width = Math.Max(0, X(b) - X(a));
            times.Text = Clock(pos) + " / " + Clock(total);
            summary.Text = (mode.SelectedIndex == 1 ? "删除  " : "选中  ") + Clock(b - a);
            if (a >= b || b > total) return;
            var changed = ranges[active] != (a, b);
            ranges[active] = (a, b);
            if (changed || picker.Items.Count != ranges.Count || picker.SelectedIndex != active) RefreshPicker();
            saved.Children.Clear();
            for (int i = 0; i < ranges.Count; i++)
            {
                if (i == active) continue;
                var v = ranges[i]; var block = new Rectangle { Width = (v.b - v.a) / span * W(), Height = 36, Fill = C(color).CloneCurrentValue(), Stroke = C(color) };
                block.Fill.Opacity = .21;
                Canvas.SetLeft(block, X(v.a)); Canvas.SetTop(block, 10); saved.Children.Add(block);
            }
            result.Text = "导出 " + Clock(Output().Sum(x => x.b - x.a)) + (Engine.Plan(ranges, total, false).Count < ranges.Count ? "  ·  已合并" : "");
            zoom.Text = $"{total / span:0.#}×";
        }
        void Sync() { editing = true; start.Text = Clock(a); end.Text = Clock(b); editing = false; Draw(); }
        bool Valid()
        {
            try
            {
                double x = Seconds(start.Text), y = Seconds(end.Text);
                if (!double.IsFinite(x + y) || x >= y || x >= total || y > total + .001) throw new Exception();
                a = x; b = y >= total || Math.Abs(y - total) < .0006 ? total : y; Draw(); return true;
            }
            catch { summary.Text = "请检查起止时间"; result.Text = "可输入秒数或 时:分:秒"; return false; }
        }
        void Play(bool on, bool range = false)
        {
            if (failed) return;
            if (on && pos >= total) Seek(0);
            playing = on; preview = range; play.Content = on ? "暂停" : "播放";
            if (on) media.Play(); else media.Pause();
        }
        void Locate(double t)
        {
            pos = Math.Clamp(t, 0, total);
            if (pos < left || pos > left + span) left = Math.Clamp(pos - span / 2, 0, total - span);
            Canvas.SetLeft(head, X(pos) - 1); times.Text = Clock(pos) + " / " + Clock(total);
        }
        void Seek(double t) { Play(false); Locate(t); if (!failed) media.Position = TimeSpan.FromSeconds(pos); Draw(); }
        void Mark(bool first)
        {
            if (first && pos >= b || !first && pos <= a) { summary.Text = "起点必须早于终点"; return; }
            if (first) a = pos; else b = pos; Sync();
        }
        void Zoom(double k) { span = Math.Clamp(span / k, Math.Min(1, total), total); left = Math.Clamp(pos - span / 2, 0, total - span); Draw(); }
        start.TextChanged += (_, _) => { if (!editing && Valid()) Seek(a); }; end.TextChanged += (_, _) => { if (!editing && Valid()) Seek(b); };
        mode.SelectionChanged += (_, _) => Draw(); track.SizeChanged += (_, _) => Draw();
        int drag = 0;
        void Move(double x)
        {
            var t = Math.Clamp(left + (x - 8) / W() * span, 0, total);
            if (drag == 1) { a = Math.Clamp(t, 0, Math.Max(0, b - .001)); t = a; Sync(); }
            if (drag == 2) { b = Math.Clamp(t, Math.Min(total, a + .001), total); t = b; Sync(); }
            Seek(t);
        }
        track.MouseLeftButtonDown += (_, e) =>
        {
            var x = e.GetPosition(track).X; drag = Math.Abs(x - X(a)) < 8 && x <= (X(a) + X(b)) / 2 ? 1 : Math.Abs(x - X(b)) < 8 ? 2 : 3;
            if (drag == 3)
            {
                var hit = ranges.FindIndex(v => x >= X(v.a) && x <= X(v.b));
                if (hit >= 0 && hit != active && (x < X(a) || x > X(b))) SelectRange(hit);
            }
            track.Focusable = true; track.Focus(); track.CaptureMouse(); Move(x);
        };
        track.MouseWheel += (_, e) => { Zoom(e.Delta > 0 ? 2 : 0.5); e.Handled = true; }; track.MouseMove += (_, e) => { if (track.IsMouseCaptured) Move(e.GetPosition(track).X); };
        track.MouseLeftButtonUp += (_, _) => track.ReleaseMouseCapture();
        shortcut = e =>
        {
            if (!page.IsEnabled || Keyboard.FocusedElement is TextBox or ComboBox || Keyboard.Modifiers != ModifierKeys.None) return;
            switch (e.Key) { case Key.Space: Play(!playing); break; case Key.I: Mark(true); break; case Key.O: Mark(false); break; case Key.Left: Seek(pos - .1); break; case Key.Right: Seek(pos + .1); break; default: return; }
            e.Handled = true;
        };
        media.MediaFailed += (_, _) => { failed = true; playing = false; fallback.Text = "无法预览，可手动选取区间"; };
        media.MediaEnded += (_, _) => { Play(false); Locate(total); };
        media.Source = new Uri(src); media.Pause();
        token.Interval = TimeSpan.FromMilliseconds(45);
        token.Tick += (_, _) =>
        {
            if (!playing) return;
            var t = media.Position.TotalSeconds;
            if (preview && t >= playback[segment].b)
            {
                if (segment + 1 == playback.Count) { Seek(playback[segment].b); return; }
                Seek(playback[++segment].a); Play(true, true); return;
            }
            var old = left; Locate(t); if (old != left) Draw();
        };
        void PauseEditor() => Play(false);
        resumeView = () =>
        {
            player = media; leaveView = PauseEditor;
            Destination(); media.Source = new Uri(src); Seek(pos); token.Start();
        };
        leaveView = PauseEditor;
        token.Start(); Draw();
    }
}







