# 解图 1.1.0 构建与自检

本地 Windows x64 图片解混淆程序。正式版只有一个 EXE，界面、图标、示例图片和第三方许可都已内嵌。源代码使用 C#、WPF、Windows 图像组件和 .NET Framework 4.7.2。运行不需要 .NET SDK、Java、Python、Node.js 或网络。

## 构建

在安装了 .NET SDK 和 .NET Framework 4.7.2 开发者包的 Windows x64 电脑上打开 PowerShell，进入仓库根目录。本次验证使用 .NET SDK 10.0.401 和 PowerShell 7。编译直接使用系统提供的 Roslyn 和框架引用程序集，不依赖在线还原。

~~~powershell
.\build.ps1
~~~

应用生成在 `bin\解图.exe`。默认使用已包含的图标和山湖示例。`.\build.ps1 -Assets` 可用绘图源代码重新生成素材并编译应用。第三方声明见 `resources\Notices.txt` 及软件中的“使用说明 → 开源许可”。

## 一键自检

在仓库根目录运行。每次会在 `QA` 下新建独立目录，不需要准备外部样本。只有测试命令会写测试图片、日志与截图。常规检查包含核心、写入、界面与混合队列测试。加 `-Full` 运行两组共 768 个识别案例，加 `-Large` 测试 1080p 至约 1200 万像素的图片。全项检查请预留 1 GB 磁盘空间。

~~~powershell
.\tools\Verify.ps1 -Full -Large
~~~

## 单项检查

~~~powershell
.\build.ps1 -Test
.\bin\Check.exe self .\qa\self
.\bin\Check.exe ui .\qa\ui
.\bin\Check.exe privacy .\qa\privacy
.\bin\Check.exe big .\qa\large
~~~

请对测试使用新建的空目录。自检会在指定测试目录中构造文件、设置测试文件时间、生成结果和截图。`self` 检查 3100 种曲线尺寸、RGBA 往返、文件变化、暂停取消、重名和原图保护。`ui` 在屏幕外运行 WPF 队列、拖放、多选、主题、手动及自动处理。`big` 会创建大图，应预留数百 MB 磁盘空间。正式版 EXE 不包含测试代码。

自动识别单项测试可以指定随机种子。生成器会写入测试图片和 `cases.tsv`，评测后可逐项查看自动保存、待确认、跳过及误判。`evaluate` 仅输出统计与明细，完整自检脚本另行检查误保存和样本数。更多方法见[识别与性能实测](TESTS.md)。

~~~powershell
.\bin\Check.exe cases .\qa\cases589 589
.\bin\Check.exe evaluate .\qa\cases589 .\qa\result589.tsv
.\bin\Check.exe mixed .\qa\mixed .\qa\large
~~~

## 缓存与中断测试

- `privacy` 检查同名并发、其他任务临时文件的保护、兼容保存、读写句柄释放和系统选择器标记。它直接读取两个 Windows 对话框的配置，并用真实 Shell 项目数组验证多选路径。不会显示系统选择窗口。`ui` 另检查 320 张队列的预览上限和清空行为。
- `tests\compat\CheckSave.cs` 可单独编译为测试程序。在测试进程中加载正式 EXE 的保存函数，写入随机生成的 2048 × 2048 测试图。三种模式需要三个独立的空目录。`exit` 会主动终止测试进程，跳过保存函数的 finally。支持关闭时删除的系统上，取消或中断后目标目录应为空。保存成功时应只留下一个 PNG。

~~~powershell
.\tools\BuildProbes.ps1
.\bin\CheckSave.exe .\bin\解图.exe .\qa\complete save
.\bin\CheckSave.exe .\bin\解图.exe .\qa\stopped cancel
.\bin\CheckSave.exe .\bin\解图.exe .\qa\abrupt exit
# exit 模式的预期返回值为 74
Get-ChildItem -Force -LiteralPath .\qa\complete,.\qa\stopped,.\qa\abrupt
~~~

保存时在目标目录新建独占文件。支持 FileDispositionInfoEx 的文件系统使用 Windows 关闭时删除机制，在改名成功后才取消自动删除。不能使用该机制时采用兼容写法，完成后改名，取消或错误时尝试清理。强制停止、断电、外接盘掉线等情况下无法在所有设备上保证无残留。程序不会搜索并删除以前遗留的临时文件。

## 复核第三方兼容性

- `tests\Fixture.java` 可与上游 PicEncrypt 的 utils 目录一起用 JDK 21 编译。输入 TSV 为 UTF-8 无表头，每行依次是原图路径、测试图路径、模式编号、有符号次数、该图已知的参数。编号 1 到 6 对应 Gilbert、32 × 32 分块、行像素、逐像素、PicEncrypt 行和行列。负数代表用上游反向操作制样。可传入第二个参数，将 Java 实际读取的 ARGB 对照图写入独立目录，命名为原文件名再加 .png。评测 TSV 的第一列应指向这些对照图，尤其是灰度图。
- `Check.exe pairs 样本.tsv 记录.tsv` 依次验证手动处理与自动识别。`Check.exe analyze 测试图目录 记录.tsv` 可检测未混淆图片。`Check.exe corpus 样本.tsv 新目录` 和 `Check.exe stress 同一目录` 可测试 JPEG、缩放和错误参数等场景。`Check.exe thousand 样本.tsv 新目录` 会复用给定样本构造批量队列。
- `tests\compat` 存放 ObfuscationUtils、AI-Image-Toolbox 的制样工具和正式版 EXE 验证工具。兼容测试需要另外取得对应版本的上游源码，版本和地址在 `resources\Notices.txt`。第三方测试图片和上游仓库没有装入本压缩包。
- `PortableCheck.cs` 是供 .NET Framework 编译的 WPF 自动验证程序。参数为单独目录下的正式 EXE 和测试图片目录。该目录应含尺寸为 32 倍数的“原图.png”和 6 张同尺寸、默认设置的不同方式混淆图。它从正式入口和按钮验证自动处理、结果、切换主题与退出。第三个可选参数指定截图目录。

使用上面的 `BuildProbes.ps1` 同时编译 `PortableCheck.exe` 与 `CheckSave.exe`。在独立目录中放入单个正式版 EXE 后可按下列方式测试。输入目录应只包含对应的测试图片，输出使用空目录。大批量模式通过命令行把测试目录传给真实应用，等导入完成后触发开始按钮，计时至界面显示任务结束，并核对已还原和已跳过的数量。它不负责逐个核对批次的像素，需另行与参考结果对比。

~~~powershell
.\bin\PortableCheck.exe .\qa\app\解图.exe .\qa\seven .\qa\shots
.\bin\PortableCheck.exe .\qa\app\解图.exe .\qa\thousand --volume .\qa\results 900 100
~~~

## 核心结构

| 路径 | 内容 |
|---|---|
| src/Core.cs | 图像数据、参数和各兼容方式 |
| src/Recognition.cs、src/Repeated.cs | 采样、候选比较和多次操作 |
| src/Spatial.cs、src/PatchSearch.cs、src/Strokes.cs | 接缝、相邻区域和稀疏线条检查 |
| src/BatchResources.cs | 每批独立的位置表、并发上限和大图内存控制 |
| src/Toolbox.cs | 记录读取和分块参数适配 |
| src/PictureIO.cs、src/Batch.cs、src/PngOutput.cs | 文件扫描、像素读写、并发、关闭时删除和同名保护 |
| src/Shell.cs、src/Queue.cs、src/Preview.cs | 窗口、队列、进度和预览状态 |
| src/Comparison.cs、src/Dialogs.cs | 对比、缩放、参数、帮助与系统对话框 |
| resources/Shell.xaml、resources/Styles.xaml、src/Theme.cs | 界面与主题 |
| tools/Artwork.cs | 图标和内置示例绘图程序 |

自动识别只在当前指定的参数和受支持的格式内判断。应用不查找未知密钥，不将输入图或参数发送到远程服务。输出为新的普通 PNG，不提取外部文件中的隐藏附件。
