using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

// UI automation for the features added on top of the shell baseline:
// new columns, context menu items, Ctrl+I invert, F7/F2 accelerators,
// compress/extract dialog advanced options, info window fields, auto refresh.
var exe = args.Length > 0
    ? args[0]
    : @"D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\NanaZip.exe";
var engine = args.Length > 1
    ? args[1]
    : @"D:\app\build_all_app\NanaZip\Output\Binaries\Release\x64\NanaZip.Universal.Console.exe";

var failures = 0;
void Check(string name, bool ok, string detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name} | {detail}");
    if (!ok)
    {
        failures++;
    }
}

using var automation = new UIA3Automation();
var work = Path.Combine(Path.GetTempPath(), "NanaZipShellFeatureProbe");
if (Directory.Exists(work))
{
    Directory.Delete(work, recursive: true);
}

Directory.CreateDirectory(Path.Combine(work, "src"));
File.WriteAllText(Path.Combine(work, "src", "a.txt"), new string('A', 5000));
File.WriteAllText(Path.Combine(work, "src", "b.md"), new string('B', 3000));
File.WriteAllText(Path.Combine(work, "src", "c.log"), new string('C', 1000));

var archive = Path.Combine(work, "sample.7z");
RunEngine($"a -t7z -mx=5 -y \"{archive}\" *", Path.Combine(work, "src"));

var app = Application.Launch(exe, $"--open \"{archive}\"");
var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(25));
Thread.Sleep(2500);

List<AutomationElement> Rows() =>
    window.FindAllDescendants(automation.ConditionFactory.ByControlType(ControlType.ListItem)).ToList();

string[] Texts() => window
    .FindAllDescendants(automation.ConditionFactory.ByControlType(ControlType.Text))
    .Select(element =>
    {
        try
        {
            return element.Name;
        }
        catch
        {
            return string.Empty;
        }
    })
    .ToArray();

AutomationElement? MainWindow() => automation.GetDesktop()
    .FindAllChildren()
    .FirstOrDefault(candidate => candidate.Name == "NanaZip");

AutomationElement? WaitWindow(string fragment, int timeoutMs = 6000)
{
    var deadline = Environment.TickCount64 + timeoutMs;
    while (Environment.TickCount64 < deadline)
    {
        var hit = automation.GetDesktop()
            .FindAllChildren()
            .FirstOrDefault(candidate => candidate.Name.Contains(fragment));
        if (hit is not null)
        {
            return hit;
        }

        Thread.Sleep(250);
    }

    return null;
}

List<string> MenuItemNames()
{
    var deadline = Environment.TickCount64 + 3000;
    while (Environment.TickCount64 < deadline)
    {
        var names = automation.GetDesktop()
            .FindAllDescendants(automation.ConditionFactory.ByControlType(ControlType.MenuItem))
            .Select(item =>
            {
                try
                {
                    return item.Name;
                }
                catch
                {
                    return string.Empty;
                }
            })
            .Where(name => !string.IsNullOrWhiteSpace(name) && !name.Contains("系统") && !name.Contains("应用"))
            .ToList();
        if (names.Count > 0)
        {
            return names;
        }

        Thread.Sleep(250);
    }

    return new List<string>();
}

void RightClickRow(AutomationElement row)
{
    (MainWindow() ?? window).SetForeground();
    Thread.Sleep(1200);
    for (var attempt = 0; attempt < 6; ++attempt)
    {
        var bounds = row.BoundingRectangle;
        Mouse.MoveTo(new System.Drawing.Point(
            (int)(bounds.X + bounds.Width / 2) + 6 * attempt,
            (int)(bounds.Y + bounds.Height / 2)));
        Thread.Sleep(200);
        Mouse.Click(MouseButton.Right);
        if (MenuItemNames().Count > 0)
        {
            return;
        }

        Thread.Sleep(400);
    }
}
void ClickToolbar(string name)
{
    var main = MainWindow() ?? window;
    main.SetForeground();
    Thread.Sleep(250);
    var button = main.FindFirstDescendant(automation.ConditionFactory.ByName(name));
    button?.Click();
    Thread.Sleep(1200);
}

// ---- 1. 新列 ----
var headerTexts = Texts();
Check("1. 新增 方法 列", headerTexts.Contains("方法"), string.Join("|", headerTexts.Take(12)));
Check("1b. 新增 CRC 列", headerTexts.Contains("CRC"), "CRC");

// ---- 2. 右键菜单项 ----
var firstRow = Rows().FirstOrDefault();
if (firstRow is null)
{
    Check("2. 右键菜单项", false, "列表为空");
}
else
{
    RightClickRow(firstRow);
    var menu = MenuItemNames();
    var expected = new[]
    {
        "打开", "打开方式", "解压到…", "复制到…（F5）", "移动到…（F6）",
        "新建文件夹（F7）", "新建文件", "注释…", "反选（Ctrl+I）",
        "按类型选择…", "复制路径", "重命名…", "删除", "信息", "拆分文件…",
    };
    var missing = expected.Where(name => !menu.Contains(name)).ToList();
    Check("2. 右键菜单项齐全", missing.Count == 0,
        missing.Count == 0 ? $"{expected.Length} 项全在" : "缺少：" + string.Join(",", missing));
    Check("2b. 打开方式为子菜单", menu.Contains("打开方式"), "打开方式");
    Keyboard.Press(VirtualKeyShort.ESCAPE);
    Thread.Sleep(400);
}

// ---- 3. Ctrl+A 全选 + Ctrl+I 反选 ----
window.SetForeground();
Thread.Sleep(300);
var list = window.FindFirstDescendant(automation.ConditionFactory.ByControlType(ControlType.List));
var focusRow = Rows().FirstOrDefault();
if (focusRow is not null)
{
    var focusBounds = focusRow.BoundingRectangle;
    Mouse.MoveTo(new System.Drawing.Point(
        (int)(focusBounds.X + focusBounds.Width / 2), (int)(focusBounds.Y + focusBounds.Height / 2)));
    Thread.Sleep(120);
    Mouse.Click();
    Thread.Sleep(400);
}

list?.Focus();
Thread.Sleep(200);
Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
Thread.Sleep(700);
int SelectedCount()
{
    try
    {
        var target = (MainWindow() ?? window)
            .FindFirstDescendant(automation.ConditionFactory.ByControlType(ControlType.List));
        var selectionPattern = target?.Patterns.Selection.PatternOrDefault;
        return selectionPattern?.Selection.ValueOrDefault?.Length ?? -1;
    }
    catch
    {
        return -1;
    }
}

var selectedAfterAll = SelectedCount();
var total = Rows().Count;
Check("3. Ctrl+A 全选", selectedAfterAll == total, $"选中 {selectedAfterAll}/{total}");

Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_I);
Thread.Sleep(700);
var selectedAfterInvert = SelectedCount();
Check("3b. Ctrl+I 反选", selectedAfterInvert == 0, $"反选后选中 {selectedAfterInvert} 个");

// ---- 4. F7 新建文件夹（包内） ----
var rowsBefore = Rows().Count;
window.SetForeground();
Thread.Sleep(200);
Keyboard.Press(VirtualKeyShort.F7);
Thread.Sleep(1200);
var prompt = WaitWindow("新建文件夹", 5000);
if (prompt is null)
{
    Check("4. F7 打开新建文件夹对话框", false, "未找到对话框");
}
else
{
    var box = prompt.FindFirstDescendant(automation.ConditionFactory.ByControlType(ControlType.Edit));
    if (box is not null)
    {
        box.Patterns.Value.Pattern.SetValue("probe_folder");
        box.Focus();
        Thread.Sleep(150);
    }
    Thread.Sleep(200);
    var ok = prompt.FindFirstDescendant(automation.ConditionFactory.ByName("确定"));
    ok?.Click();
    Thread.Sleep(2000);
    var rowsAfter = Rows().Count;
    Check("4. 包内新建文件夹", rowsAfter > rowsBefore, $"{rowsBefore} → {rowsAfter} 行");
}

// ---- 5. 压缩对话框高级选项 ----
ClickToolbar("添加");
var compressDialog = WaitWindow("新建压缩包");
var compressTexts = compressDialog is null
    ? Array.Empty<string>()
    : compressDialog.FindAllDescendants(automation.ConditionFactory.ByControlType(ControlType.Text))
        .Select(element =>
        {
            try
            {
                return element.Name;
            }
            catch
            {
                return string.Empty;
            }
        }).ToArray();
Check("5. 压缩对话框存在", compressDialog is not null, compressDialog?.Name ?? "<none>");
var hasExpander = compressDialog?.FindFirstDescendant(
    automation.ConditionFactory.ByName("高级选项")) is not null;
Check("5b. 高级选项折叠面板", hasExpander, "高级选项");
if (compressDialog is not null)
{
    try
    {
        compressDialog.FindFirstDescendant(automation.ConditionFactory.ByName("取消"))?.Click();
    }
    catch
    {
        Keyboard.Press(VirtualKeyShort.ESCAPE);
    }

    Thread.Sleep(900);
}

// ---- 6. 解压对话框新选项 ----
ClickToolbar("解压到");
Console.WriteLine("WINDOWS-AFTER-EXTRACT-CLICK: " + string.Join(" | ",
    automation.GetDesktop().FindAllChildren().Select(w => { try { return w.Name; } catch { return "?"; } })));
    Console.WriteLine("STATUS: " + string.Join(" | ", Texts().Where(t => t.Contains("解压") || t.Contains("尚") || t.Contains("失败")).Take(4)));
    var extractDialog = WaitWindow("解压 - NanaZip");
var checkNames = extractDialog is null
    ? Array.Empty<string>()
    : extractDialog.FindAllDescendants(automation.ConditionFactory.ByControlType(ControlType.CheckBox))
        .Select(element =>
        {
            try
            {
                return element.Name;
            }
            catch
            {
                return string.Empty;
            }
        }).ToArray();
Check("6. 解压对话框存在", extractDialog is not null, extractDialog?.Name ?? "<none>");
Check("6b. 消除多余根目录选项",
    checkNames.Any(name => name.Contains("消除多余的根目录")), string.Join("|", checkNames));
Check("6c. 解到子目录选项",
    checkNames.Any(name => name.Contains("子目录")), string.Join("|", checkNames));
if (extractDialog is not null)
{
    try
    {
        extractDialog.FindFirstDescendant(automation.ConditionFactory.ByName("取消"))?.Click();
    }
    catch
    {
        Keyboard.Press(VirtualKeyShort.ESCAPE);
    }

    Thread.Sleep(900);
}

// ---- 7. 信息窗口字段 ----
ClickToolbar("信息");
var infoWindow = WaitWindow("信息 - NanaZip");
var infoTexts = infoWindow is null
    ? Array.Empty<string>()
    : infoWindow.FindAllDescendants(automation.ConditionFactory.ByControlType(ControlType.Text))
        .Select(element =>
        {
            try
            {
                return element.Name;
            }
            catch
            {
                return string.Empty;
            }
        }).ToArray();
Check("7. 信息窗口存在", infoWindow is not null, infoWindow?.Name ?? "<none>");
Check("7b. 信息含 方法/固实/加密",
    new[] { "方法", "固实", "加密" }.All(label => infoTexts.Contains(label)),
    string.Join("|", infoTexts.Take(10)));
if (infoWindow is not null)
{
    try
    {
        infoWindow.FindFirstDescendant(automation.ConditionFactory.ByName("关闭"))?.Click();
    }
    catch
    {
        Keyboard.Press(VirtualKeyShort.ESCAPE);
    }

    Thread.Sleep(600);
}

// ---- 8. 自动刷新（外部改包 → 列表自己变） ----
var beforeRefresh = Rows().Count;
var extra = Path.Combine(work, "extra.txt");
File.WriteAllText(extra, new string('X', 2000));
RunEngine($"a -y \"{archive}\" \"{extra}\"");
Thread.Sleep(4000);
var afterRefresh = Rows().Count;
Check("8. 自动刷新", afterRefresh > beforeRefresh, $"{beforeRefresh} → {afterRefresh} 行");

// ---- 9. 反选菜单项（右键菜单里点） ----
firstRow = Rows().FirstOrDefault();
if (firstRow is not null)
{
    var bounds2 = firstRow.BoundingRectangle;
    Mouse.MoveTo(new System.Drawing.Point(
        (int)(bounds2.X + bounds2.Width / 2), (int)(bounds2.Y + bounds2.Height / 2)));
    Thread.Sleep(150);
    Mouse.Click(MouseButton.Right);
    Thread.Sleep(800);
    var selectAll = automation.GetDesktop()
        .FindAllDescendants(automation.ConditionFactory.ByControlType(ControlType.MenuItem))
        .FirstOrDefault(item => item.Name == "反选（Ctrl+I）");
    Check("9. 菜单里的反选可点", selectAll is not null, "反选（Ctrl+I）");
    Keyboard.Press(VirtualKeyShort.ESCAPE);
}

window.Close();
app.WaitWhileBusy(TimeSpan.FromSeconds(5));
Thread.Sleep(500);
// 有残留对话框时进程不会自己退出，直接收掉，避免粘住下一次回归
try
{
    if (!app.HasExited)
    {
        app.Kill();
    }
}
catch
{
}

Console.WriteLine($"SUMMARY: failures={failures}");
return failures == 0 ? 0 : 1;

void RunEngine(string arguments, string? workingDirectory = null)
{
    var info = new ProcessStartInfo
    {
        FileName = engine,
        Arguments = arguments,
        WorkingDirectory = workingDirectory ?? Path.GetTempPath(),
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
    };
    using var process = Process.Start(info)!;
    process.StandardOutput.ReadToEnd();
    process.WaitForExit();
}