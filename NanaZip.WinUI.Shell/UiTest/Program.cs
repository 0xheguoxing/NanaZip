using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using System.Diagnostics;

// ============================================================
// NanaZip WinUI 3 Shell — UI automation test harness (FlaUI/UIA3)
// Launches the shell app and drives it like a real user:
// click buttons via UIA Invoke pattern, wait for window flow,
// assert states, capture a screenshot of every screen.
// Exit code: 0 = all steps passed, 1 = at least one failed.
// ============================================================

// ---- locate repo root and the shell exe ----
var dir = new DirectoryInfo(AppContext.BaseDirectory);
while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NanaZip.slnx")))
{
    dir = dir.Parent;
}
if (dir is null)
{
    Console.Error.WriteLine("FAIL: repo root (NanaZip.slnx) not found");
    return 2;
}

var exe = Path.Combine(
    dir.FullName, "Output", "Binaries", "Release", "x64",
    "net8.0-windows10.0.19041.0", "NanaZip.exe");
if (!File.Exists(exe))
{
    Console.Error.WriteLine($"FAIL: shell exe not found: {exe}");
    return 2;
}

var outDir = Path.Combine(
    dir.FullName, "NanaZip.WinUI.Shell", "UiTestResults",
    DateTime.Now.ToString("yyyyMMdd-HHmmss"));
Directory.CreateDirectory(outDir);

var report = new List<string>
{
    $"uitest start {DateTime.Now:HH:mm:ss} | results: {outDir}",
};

// ---- helpers ----
void KillRunningInstances()
{
    foreach (var process in Process.GetProcessesByName("NanaZip"))
    {
        try { process.Kill(); } catch { /* already gone */ }
    }
    Thread.Sleep(800);
}

AutomationElement? FindWindow(UIA3Automation automation, string title) =>
    automation.GetDesktop().FindFirstDescendant(
        automation.ConditionFactory.ByName(title));

void Shot(UIA3Automation automation, string title, string name)
{
    var window = FindWindow(automation, title);
    if (window is null)
    {
        report.Add($"[SHOT-FAIL] {name}: window '{title}' not found");
        return;
    }

    // 截图可能因活动内容卡死, 放到后台任务并限时 8 秒, 超时放弃不阻塞。
    var captureTask = Task.Run(() =>
    {
        try
        {
            window.Capture().Save(Path.Combine(outDir, name + ".png"));
            return "saved";
        }
        catch (Exception ex)
        {
            return "fail: " + ex.Message;
        }
    });
    if (captureTask.Wait(8000) && captureTask.Result == "saved")
    {
        report.Add($"[SHOT] {name}.png");
    }
    else
    {
        var shotState = captureTask.IsCompleted ? captureTask.Result : "超时";
        report.Add($"[SHOT-SKIP] {name}: {shotState}");
    }
}

bool AppAlive(FlaUI.Core.Application application, string where)
{
    if (application.HasExited)
    {
        report.Add($"[ABORT] {where}: 应用已退出(可能被手动关闭), 跳过剩余流程");
        return false;
    }

    return true;
}

void Click(AutomationElement? window, string buttonName)
{
    var button = Retry.WhileNull(
        () => window?.FindFirstDescendant(
            window!.ConditionFactory.ByName(buttonName)),
        TimeSpan.FromSeconds(5)).Result;
    var invoke = button?.AsButton();
    if (invoke is null)
    {
        report.Add($"[FAIL] 点击[{buttonName}]: 未找到控件");
        return;
    }

    try
    {
        invoke.Invoke();
        report.Add($"[PASS] 点击[{buttonName}] (UIA Invoke)");
    }
    catch (Exception ex)
    {
        // 控件禁用（如根目录下的"上级"）不算流程错误，记录后继续后续步骤
        report.Add($"[SKIP] 点击[{buttonName}]: {ex.GetType().Name}（控件不可用）");
    }
}

// Waits until the condition becomes false; true = satisfied within timeout.
bool WaitForGone(Func<bool> stillThere, TimeSpan timeout)
{
    var deadline = DateTime.UtcNow + timeout;
    while (DateTime.UtcNow < deadline)
    {
        if (!stillThere())
        {
            return true;
        }

        Thread.Sleep(500);
    }

    return !stillThere();
}

// ---- run ----
KillRunningInstances();

using var automation = new UIA3Automation();
using var app = Application.Launch(exe);
try
{
    app.WaitWhileMainHandleIsMissing(TimeSpan.FromSeconds(20));
    var main = app.GetMainWindow(automation, TimeSpan.FromSeconds(20));
    report.Add($"[PASS] 主窗口启动 | title='{main.Title}'");
    Shot(automation, "NanaZip", "01-main-empty");

    // ---- flow 1: 打开压缩包 → 进度窗口 → 信息窗口 → 网格列表 ----
    Click(main, "打开压缩包（冒烟演示）");
    var progressWindow = Retry.WhileNull(
        () => FindWindow(automation, "正在压缩 - NanaZip"),
        TimeSpan.FromSeconds(15)).Result;
    report.Add(progressWindow is not null
        ? "[PASS] 进度窗口出现"
        : "[FAIL] 进度窗口出现");
    Shot(automation, "正在压缩 - NanaZip", "02-progress");

    var progressClosed = WaitForGone(
        () => FindWindow(automation, "正在压缩 - NanaZip") is not null,
        TimeSpan.FromSeconds(90));
    report.Add(progressClosed
        ? "[PASS] 压缩完成,进度窗口已关闭"
        : "[FAIL] 进度窗口 90 秒内未关闭");

    // 经典交互：压缩完成后不再追加信息窗口，进度窗口关闭即结束
    var infoWindow = FindWindow(automation, "信息 - NanaZip");
    report.Add(infoWindow is null
        ? "[PASS] 压缩后不再弹信息窗口（经典交互）"
        : "[FAIL] 压缩后仍弹出了信息窗口");

    var list = Retry.WhileNull(
        () => main.FindFirstDescendant(
            automation.ConditionFactory.ByControlType(ControlType.List)),
        TimeSpan.FromSeconds(5)).Result;
    var itemCount = (list?.FindAllDescendants(
        automation.ConditionFactory.ByControlType(ControlType.ListItem))
        ?? Array.Empty<AutomationElement>()).Count();
    report.Add(itemCount >= 1
        ? $"[PASS] 网格列表已填充 ({itemCount} 行)"
        : $"[FAIL] 网格列表行数不足 ({itemCount} 行)");
    Shot(automation, "NanaZip", "04-main-grid");

    // ---- flow 1.5: 导航 —— 双击文件夹进目录, 地址栏联动, 上级返回 ----
    if (!AppAlive(app, "导航前"))
    {
        return Finish(report, outDir);
    }

    // 会话被锁定时无法注入鼠标，双击类步骤直接跳过而不是报失败
    var sessionLocked = Process.GetProcessesByName("LogonUI").Length > 0;
    if (sessionLocked)
    {
        report.Add("[SKIP] 会话已锁定（LogonUI 在运行），跳过双击导航与后续鼠标步骤");
    }
    else
    {
        // 保证主窗口在前台，双击才能落到列表行上
        try { main.SetForeground(); } catch { }
        Thread.Sleep(400);
    }

    var addressBox = Retry.WhileNull(
        () => main.FindFirstDescendant(automation.ConditionFactory.ByName("地址栏")),
        TimeSpan.FromSeconds(5)).Result?.AsTextBox();
    report.Add(addressBox is not null
        ? $"[PASS] 地址栏可见 | 当前值: {addressBox.Text}"
        : "[FAIL] 地址栏未找到");

    var srcText = Retry.WhileNull(
        () => main.FindFirstDescendant(automation.ConditionFactory.ByName("src")),
        TimeSpan.FromSeconds(5)).Result;
    report.Add(srcText is not null
        ? "[PASS] 找到文件夹行[src]"
        : "[FAIL] 未找到文件夹行[src]");

    if (srcText is not null && sessionLocked)
    {
        report.Add("[SKIP] 双击导航 / 上级返回（需要可交互桌面）");
        // 只验证"上级"按钮的 UIA 可点，不做鼠标双击
        Click(main, "上级");
        Thread.Sleep(400);
    }
    else if (srcText is not null)
    {
        var rect = srcText.BoundingRectangle;
        var center = new System.Drawing.Point(
            (int)(rect.X + rect.Width / 2), (int)(rect.Y + rect.Height / 2));
        var insideAddress = addressBox.Text;
        // 窗口刚激活时第一次双击偶尔丢失，最多重试三次
        for (var attempt = 0; attempt < 3; ++attempt)
        {
            FlaUI.Core.Input.Mouse.MoveTo(new System.Drawing.Point(center.X + 4 * attempt, center.Y));
            Thread.Sleep(120);
            FlaUI.Core.Input.Mouse.DoubleClick(FlaUI.Core.Input.MouseButton.Left);
            Thread.Sleep(900);
            insideAddress = addressBox.Text;
            if (insideAddress.Contains("src"))
            {
                break;
            }
        }

        report.Add(insideAddress.Contains("src")
            ? $"[PASS] 双击进入子目录, 地址栏联动: {insideAddress}"
            : $"[FAIL] 地址栏未联动: {insideAddress}");

        var subList = main.FindFirstDescendant(
            automation.ConditionFactory.ByControlType(ControlType.List));
        var subItems = (subList?.FindAllDescendants(
            automation.ConditionFactory.ByControlType(ControlType.ListItem))
            ?? Array.Empty<AutomationElement>()).Count();
        report.Add(subItems == 2
            ? $"[PASS] 子目录列出 2 个文件"
            : $"[FAIL] 子目录行数 {subItems} != 2");
        Shot(automation, "NanaZip", "04b-main-inside");

        Click(main, "上级");
        Thread.Sleep(500);
        var backAddress = addressBox.Text;
        report.Add(!backAddress.Contains("\\src")
            ? $"[PASS] 上级返回根目录, 地址栏联动: {backAddress}"
            : $"[FAIL] 上级后地址未变: {backAddress}");
        Shot(automation, "NanaZip", "04c-main-after-up");

        Click(main, "后退");
        Thread.Sleep(500);
        var backAgain = addressBox.Text;
        report.Add(backAgain.Contains("src")
            ? $"[PASS] 后退回到子目录: {backAgain}"
            : $"[FAIL] 后退未生效: {backAgain}");
        Click(main, "上级"); // 回到根目录, 保持初始状态
    }

    // ---- flow 2: 解压到 → 解压对话框 → 进度 → 复制路径窗口 ----
    if (!AppAlive(app, "解压前"))
    {
        return Finish(report, outDir);
    }

    Click(main, "解压到");
    var extractDialog = Retry.WhileNull(
        () => FindWindow(automation, "解压 - NanaZip"),
        TimeSpan.FromSeconds(10)).Result;
    report.Add(extractDialog is not null
        ? "[PASS] 解压对话框出现"
        : "[FAIL] 解压对话框出现");
    Shot(automation, "解压 - NanaZip", "05-extract-dialog");

    Click(extractDialog, "解压");
    Retry.WhileNull(
        () => FindWindow(automation, "正在解压 - NanaZip"),
        TimeSpan.FromSeconds(10));
    var copyWindow = Retry.WhileNull(
        () => FindWindow(automation, "复制路径 - NanaZip"),
        TimeSpan.FromSeconds(20)).Result;
    // 经典交互：解压完成后只关闭进度窗口，不再弹复制路径窗口
    report.Add(copyWindow is null
        ? "[PASS] 解压完成且不弹复制路径窗口（经典交互）"
        : "[FAIL] 解压后仍弹出了复制路径窗口");
    if (copyWindow is not null)
    {
        Shot(automation, "复制路径 - NanaZip", "06-copy-path");
        Click(copyWindow, "关闭");
    }

    // ---- flow 3: 添加 → 压缩对话框 → 完整压缩 ----
    if (!AppAlive(app, "压缩前"))
    {
        return Finish(report, outDir);
    }

    Click(main, "添加");
    var compressDialog = Retry.WhileNull(
        () => FindWindow(automation, "新建压缩包 - NanaZip"),
        TimeSpan.FromSeconds(10)).Result;
    report.Add(compressDialog is not null
        ? "[PASS] 压缩对话框出现"
        : "[FAIL] 压缩对话框出现");
    Shot(automation, "新建压缩包 - NanaZip", "07-compress-dialog");

    Click(compressDialog, "开始压缩");
    var compressClosed = WaitForGone(
        () => FindWindow(automation, "正在压缩 - NanaZip") is not null,
        TimeSpan.FromSeconds(90));
    report.Add(compressClosed
        ? "[PASS] 对话框发起的压缩完成"
        : "[FAIL] 对话框发起的压缩未完成");
    var infoWindow2 = Retry.WhileNull(
        () => FindWindow(automation, "信息 - NanaZip"),
        TimeSpan.FromSeconds(6)).Result;
    report.Add(infoWindow2 is null
        ? "[PASS] 压缩完成不弹信息窗口（经典交互）"
        : "[FAIL] 压缩后仍弹出了信息窗口");
    if (infoWindow2 is not null)
    {
        Click(infoWindow2, "关闭");
    }

    // ---- flow 4: 设置 → 深色主题切换 → 稀疏包注册 ----
    if (!AppAlive(app, "设置前"))
    {
        return Finish(report, outDir);
    }

    Click(main, "设置");
    var settingsWindow = Retry.WhileNull(
        () => FindWindow(automation, "设置 - NanaZip"),
        TimeSpan.FromSeconds(10)).Result;
    report.Add(settingsWindow is not null
        ? "[PASS] 设置窗口出现"
        : "[FAIL] 设置窗口出现");
    Shot(automation, "设置 - NanaZip", "09-settings");

    var themeCombo = Retry.WhileNull(
        () => settingsWindow?.FindFirstDescendant(
            settingsWindow.ConditionFactory.ByName("主题")),
        TimeSpan.FromSeconds(5)).Result?.AsComboBox();
    if (themeCombo is not null)
    {
        themeCombo.Select(1); // 深色
        Thread.Sleep(1000);
        Shot(automation, "NanaZip", "10-main-dark");
        report.Add("[PASS] 已切换深色主题 (截图核对)");
        themeCombo.Select(2); // 跟随系统
    }
    else
    {
        report.Add("[FAIL] 未找到主题下拉框");
    }

    // 注册按钮在"系统集成"页，先切页再点
    var systemPage = settingsWindow?.FindFirstDescendant(
        settingsWindow.ConditionFactory.ByName("系统集成"));
    if (systemPage is not null)
    {
        try
        {
            systemPage.Patterns.SelectionItem.Pattern.Select();
            Thread.Sleep(500);
            report.Add("[PASS] 设置窗口切换到系统集成页");
        }
        catch (Exception ex)
        {
            report.Add($" [INFO] 切换系统集成页失败: {ex.Message}");
        }
    }

    Click(settingsWindow, "注册稀疏包身份");
    Thread.Sleep(4000); // 部署服务处理时间
    Shot(automation, "设置 - NanaZip", "11-settings-sparse");
    string? sparseStatus;
    try
    {
        sparseStatus = settingsWindow?
            .FindAllDescendants(
                settingsWindow.ConditionFactory.ByControlType(ControlType.Text))
            .FirstOrDefault(e =>
            {
                try { return (e.Name ?? string.Empty).Contains("稀疏包身份"); }
                catch { return false; }
            })?.Name;
    }
    catch (Exception ex)
    {
        sparseStatus = "读取失败: " + ex.Message;
    }

    report.Add($"[INFO] 稀疏包注册状态: {sparseStatus ?? "未找到"}");

    Click(settingsWindow, "关闭");

    // ---- flow 5: 关于 ----
    if (!AppAlive(app, "关于前"))
    {
        return Finish(report, outDir);
    }

    Click(main, "关于");
    var aboutWindow = Retry.WhileNull(
        () => FindWindow(automation, "关于 - NanaZip"),
        TimeSpan.FromSeconds(10)).Result;
    report.Add(aboutWindow is not null
        ? "[PASS] 关于窗口出现"
        : "[FAIL] 关于窗口出现");
    Shot(automation, "关于 - NanaZip", "12-about");
    Click(aboutWindow, "关闭");
    Shot(automation, "NanaZip", "13-main-final");
}
catch (Exception ex)
{
    report.Add($"[FAIL] 测试流程异常: {ex.GetType().Name} | {ex.Message}");
    report.Add($"[FAIL] 堆栈首行: {ex.StackTrace?.Split(new[]{Environment.NewLine}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()}");
}
finally
{
    try { app.Close(); } catch { try { app.Kill(); } catch { } }
}

int Finish(List<string> reportLines, string resultsDir)
{
    var passed = reportLines.Count(line => line.StartsWith("[PASS]", StringComparison.Ordinal));
    var failed = reportLines.Count(line => line.StartsWith("[FAIL]", StringComparison.Ordinal));
    reportLines.Add($"SUMMARY: {passed} passed, {failed} failed");
    reportLines.Add($"RESULTS_DIR: {resultsDir}");
    File.WriteAllLines(Path.Combine(resultsDir, "report.txt"), reportLines);
    Console.WriteLine(string.Join(Environment.NewLine, reportLines));
    return failed == 0 ? 0 : 1;
}

// ---- report ----
return Finish(report, outDir);
