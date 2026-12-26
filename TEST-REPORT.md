# OmniBox 本地功能检查 · 2026-12-13

Release 构建，40 项通过。通过 WPF 控件事件、队列和本地样片验证。下方每一行代表一项检查，不代表覆盖了所有参数组合。

## 输出复核

- ICO 用一张横图和一张竖图测试。合并输出 2 个文件，WPF 解码每个均有 7 帧。拆分输出 14 个文件，逐一解码并比对文件名与实际像素。FFprobe 独立确认合并图标的边长为 16、24、32、48、64、128、256。
- 7 秒音视频的 4–6、1–2、1.5–3 秒三个区间乱序输入后，保留输出 4 秒，删除输出 3 秒。GIF 取 1–3 秒，实测 240 × 520、2 秒。
- FFmpeg 测得视频音量 50% 后平均电平从 -21.1 dB 降至 -27.1 dB。裁剪测试从 320 × 180 得到 160 × 90。
- 图片压缩样例由 18,388 字节压到 WebP 4,116 字节、JPEG 8,614 字节。压缩效果取决于输入。
- Word 导出后重新打开 PDF 检查页数。图片合成时先调换横竖图顺序，转回 PNG 与 JPG 都得到 2 页，验证了页面方向和次序。
- 二维码另用 ZXing.Net 解码，得到原文「OmniBox 中文」。
- 人为制造目标文件冲突和坏图，验证重命名失败回滚、原文件哈希、临时文件清理及队列继续执行。

## 覆盖边界

遵照不下载 ASR 模型的要求，语音识别只测无模型提示和型号入口，没有重新转写。系统文件选择、资源管理器打开目录、剪贴板和外部链接未逐一手动操作。重命名用临时文件调用实际执行逻辑，不点击用户文件的确认框。

JSON 树行内编辑测试使用模拟剪贴板和控件事件，验证占位行、字段重名、数组新增、悬停按钮、粘贴确认与取消、删除撤销和示例隐藏。已有节点编辑通过 F2 进入，未模拟物理鼠标双击。

裁剪测试通过控件坐标调用拖动逻辑，覆盖反向框选、移动、四边、四角、边界、重置和批量导出。横图实际输出 240 × 120，竖图实际输出 135 × 213。文件选择页验证了批量预览切换、移除后源文件仍存在、音视频播放、DOCX 正文和 PDF 首页显示。

导航测试模拟 WPF XButton1 和 XButton2 鼠标事件，未使用实体鼠标。检查前进与后退、任务刷新、分支切换、预览文件、裁剪、JSON 草稿和剪辑状态恢复。

文本对比覆盖重复字开头的中文删减、多行替换、表情、换行、空文本、2000 行文档、跳转、左右交换、文件导入回调与忽略选项。

## 检查记录
- [x] ICO 合并 2 张 → 2 个文件，每个 7 帧
- [x] ICO 分开 2 张 → 14 个文件
- [x] 视频剪辑
- [x] 音频删除区间
- [x] 音频提取 mp3
- [x] 音频提取 wav
- [x] 音频提取 flac
- [x] 音频提取 m4a
- [x] 图片转格式 png
- [x] 图片转格式 jpg
- [x] 图片转格式 webp
- [x] 图片转格式 bmp
- [x] 图片压缩 webp
- [x] 图片压缩 jpg
- [x] Word 转 PDF
- [x] ASR 无模型提示及四个型号入口
- [x] 按文件类型分组和卡片跳转
- [x] 文件预览、批量切换和移除
- [x] 视频、音频、DOCX 预览
- [x] 裁剪新框、移动、四边、四角、预览和批量导出
- [x] GIF 默认 5 秒
- [x] 音量调整 50%
- [x] 图片合成 PDF，逐页转 PNG / JPG
- [x] 行内编辑、悬停、示例、删除撤销
- [x] JSON 格式化、压缩、树、转义、Unicode、错误校验
- [x] 文本对比 · 中文、表情、换行和长文
- [x] 文本对比 · 实时高亮、交换、跳转和清空
- [x] Base64 编解码
- [x] 时间戳转换
- [x] 正则测试
- [x] 文件哈希
- [x] 二维码生成
- [x] 批量重命名
- [x] 任务记录和输出目录
- [x] 文件工具拖入 JSON
- [x] 源目录、重名保护、损坏文件与队列恢复
- [x] 批量重命名、冲突和失败回滚
- [x] 鼠标侧键后退、前进、分支与任务刷新
- [x] 侧键保留预览文件、裁剪区域和 JSON 草稿
- [x] 剪辑页侧键恢复与暂停

## Qwen3-ASR integration · 2026-12-13

- OmniBox 0.2.0 Release build passed with zero warnings and errors.
- Optional Python worker uses qwen-asr 0.0.6, PyTorch/torchaudio 2.8.0+cu128 and Python 3.12.
- Model and runtime are stored separately under %LOCALAPPDATA%\OmniBox\ai. No model weights are included in the installer.
- Downloaded the full official 1.7B model from ModelScope and verified every file against the published SHA-256 manifest.
- Real inference passed on CPU and RTX 5060 Ti 16 GB. Chinese synthetic audio transcribed exactly as expected.
- WPF test passed for engine selection, Qwen TXT format, Engine.Execute, UTF-8 output, Whisper switching, back navigation and temporary WAV cleanup.
- Installation script runtime-only mode passed and retained CUDA packages on a repeated invocation.
- Long audio worker test passed with 205 seconds of audio. Three chunks preserved all samples in order with no duplication. All-zero audio chunks were skipped.
- Qwen currently exports TXT only. Whisper remains available for SRT. No alignment model downloaded.
- Inference uses local-only model loading and disabled Hugging Face telemetry. Each task releases its process after completion.
- Limitations include no word timestamps and possible boundary transcription errors on long recordings. Quality was tested on a short synthetic Chinese sample, not a broad benchmark.

## 0.2.1 dashboard verification · 2026-12-13

- Release build passed without warnings/errors.
- Rendered task dashboard at 1030 px and 850 px widths, including active, queued, successful, failed and empty states. Preview data is isolated and never saved to task history.
- Confirmed model-loading progress is indeterminate and transcription-stage percentage is separate from elapsed time.
- Live CPU, RAM, NVIDIA GPU and VRAM readings passed on this workstation. Values cover the whole system and update every three seconds.
- Real GPU Qwen inference passed with local model at the user-configured D drive location, including loading and completed-audio progress events. UTF-8 stdout parsing verified.
- FFmpeg progress events passed using real WAV output. Operations without a measurable duration retain indeterminate progress.
- Previous task-history JSON remains supported. New history records include elapsed seconds.
- Limitations remain explicit. Qwen progress advances once each segment completes. Loading does not provide a percentage. GPU metrics support the first NVIDIA GPU only. Remaining time is not estimated.

## 0.3.0 · 2026-12-15

- Verified the AI category, prompt and usage cards, back/forward navigation and file-preview history.
- Checked Codex session and archive parsing, replay suppression, minute boundaries across midnight, source filters, refresh and reset.
- Tested SHA-256 verification and price cache reuse. Confirmed separate billing settings by provider and model, including automatic tiers, standard rates, custom prices and persistence.
- Checked quota estimation with 61% and $11.06, decimal percentages, invalid values and the filtered cost shortcut.
- Ran the packaged Windows x64 executable with --extras against local samples. Passed. Local packaging used the cached .NET 11.0.0 runtime.

## 0.4.0 · 2026-12-15

- Verified the currency page through the sidebar and the All Tools card. Tested automatic exchange rates, cached results offline, manual rates, reverse conversion, same-currency amounts and invalid inputs.
- Verified all five currency shortcuts with 123.45 as the unchanged input amount. Confirmed no keyboard shortcuts were assigned.
- Built Release with no warnings or errors. The packaged Windows x64 application passed --extras using the local .NET 11.0.0 runtime.

## 0.5.0 · 2026-12-16

- Built the Windows x64 installer and portable package from a clean export of the staged files using the cached .NET 11.0.0 runtime. Verified both SHA-256 files and the portable executable version. The installer was not run.
- Ran the extracted portable application against isolated fixtures. All 41 audit checks passed, as did the extra conversion checks and the workbench checks for navigation, appearance, editor retention and window corners.
- All six reliability checks passed, including history conflict and recovery, PDF page ordering, batch GIF warnings, case-only renaming, editor drafts, queue cancellation and timeout, and cancellation of a running FFmpeg process.


## 0.6.0 · 2026-12-16

- Built Release with zero warnings or errors. All 41 audit checks, six reliability checks, extra conversions and workbench checks passed against isolated local fixtures.
- Verified two-column layout at 850 × 580, image preview, prompt selection, and top-right history buttons on all nine supported tools, including file selection states.
- Checked time shortcuts, saved conversion inputs and results, QR regeneration, historical hash matching, rename rule preview and currency rate restoration.

## 0.7.0 · 2026-12-26

- Ran `--workbench-check`, `--quality-check` and `--extras` against the standalone Windows x64 EXE. The workbench, all six reliability checks and the conversion checks passed.
- Confirmed that dropping or reselecting files preserves the rename form and that history restores the random step option. Recomputing a preview kept the same numbers.
- Renamed two isolated test files using a fixed seed. Both names and contents matched the preview. The same test rejected an overflowing starting sequence before changing any files.
- Compared the installer payload with the previous release. Both contained the same 310 relative file paths, including the third-party notices, Qwen scripts and x64 Whisper libraries.
- Verified both local SHA-256 files, the installer archive and its uninstall manifest. The installer was not run.
