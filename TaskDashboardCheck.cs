using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
partial class Box
{
    async Task CheckTaskDashboard(string directory)
    {
        Directory.CreateDirectory(directory);
        try {
            var original = history; history = [new("12-13 20:15   语音转文字 · Qwen   ·   访谈录音.mp4", "已完成", Path.Combine(directory,"访谈录音.txt"), 92), new("12-13 20:10   图片压缩   ·   样例.png", "失败", "测试示例 · 文件格式无法识别", 2)];
            current = new Job(6, "Screenrecording_20261212_183908_中文长文件名.mp4", directory, "txt", QwenPython: "example");
            queue.Enqueue(new Job(6, "会议记录_第二部分.mp4", directory, "txt")); taskWatch.Restart();
            taskProgress = new("语音识别", .42, "NVIDIA GeForce RTX 5060 Ti · 已完成 3 段 · 280 / 667 秒"); Home(5);
            await Task.Delay(3500); UpdateLayout();
            void Shot(string file) {
                var image = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight,96,96,PixelFormats.Pbgra32); image.Render(this);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using var output = File.Create(Path.Combine(directory,file)); png.Save(output);
            }
            Shot("tasks-wide.png"); Width = 850; await Task.Delay(200); UpdateLayout(); Shot("tasks-narrow.png");
            taskProgress = new("加载 Qwen 模型"); RefreshTaskProgress();
            if (!taskBar!.IsIndeterminate) throw new Exception("加载阶段应使用不确定进度");
            current = null; queue.Clear(); history = []; Home(5); UpdateLayout(); Shot("tasks-empty.png"); history = original;
            var stages = new List<TaskProgress>();
            var sample = Path.Combine(directory,"audio.wav");
            await Engine.ExecuteTracked(new Job(2,Path.GetFullPath("obj/q16.wav"),directory,"wav"),p=>stages.Add(p));
            if (!stages.Any(p=>p.Fraction != null)) throw new Exception("FFmpeg 缺少真实进度");
            File.WriteAllText(Path.Combine(directory,"check.txt"),"PASS dashboard states, narrow layout, indeterminate load, FFmpeg progress\n"+SystemMetrics.Read()+"\n"+(await SystemMetrics.Gpu()).text);
        } catch(Exception e) { File.WriteAllText(Path.Combine(directory,"check.txt"),e.ToString()); }
        finally { current = null; Application.Current.Shutdown(); }
    }
}
