using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Input;
using FlaUI.UIA3;

// Verifies the three list behaviours added today, driven through real input:
//   1. a ZIP whose entries carry no folder records still lists its root folder
//   2. double-clicking a nested archive opens it as an archive (list changes)
//   3. right-clicking a row shows the new context menu
var exe = args.Length > 0 ? args[0] : @"D:\app\build_all_app\NanaZip\Deploy\NanaZipShell\NanaZip.exe";
var outerZip = args.Length > 1 ? args[1] : @"C:\Users\heguoxing\Desktop\1210.zip";
var flatZip = args.Length > 2 ? args[2] : @"C:\Users\heguoxing\Desktop\FDLP扫描引擎测试报告-20261215.zip";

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

Window OpenArchive(string path)
{
    var app = Application.Launch(exe, $"--open \"{path}\"");
    var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(20));
    Thread.Sleep(1500);
    return window;
}

List<string> RowNames(Window window)
{
    var list = window.FindFirstDescendant(automation.ConditionFactory.ByControlType(FlaUI.Core.Definitions.ControlType.List));
    if (list is null)
    {
        return new List<string>();
    }

    return list.FindAllDescendants(automation.ConditionFactory.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem))
        .Select(item => item.Name)
        .ToList();
}

void DoubleClickRow(Window window, string name)
{
    window.SetForeground();
    Thread.Sleep(300);
    var list = window.FindFirstDescendant(automation.ConditionFactory.ByControlType(FlaUI.Core.Definitions.ControlType.List));
    var item = list?.FindFirstDescendant(automation.ConditionFactory.ByName(name));
    if (item is null)
    {
        Console.WriteLine($"  (row not found: {name})");
        return;
    }

    var rect = item.BoundingRectangle;
    Mouse.MoveTo(new System.Drawing.Point((int)(rect.X + rect.Width / 2), (int)(rect.Y + rect.Height / 2)));
    Thread.Sleep(150);
    Mouse.DoubleClick(MouseButton.Left);
    Thread.Sleep(1200);
    Console.WriteLine("  process alive: " + (System.Diagnostics.Process.GetProcessesByName("NanaZip").Length > 0));
}

string Address(Window window)
{
    var edit = window.FindFirstDescendant(automation.ConditionFactory.ByControlType(FlaUI.Core.Definitions.ControlType.Edit));
    if (edit is null)
    {
        return string.Empty;
    }

    var pattern = edit.Patterns.Value.PatternOrDefault;
    return pattern?.Value.ValueOrDefault ?? string.Empty;
}

// ---- 1. 无目录条目的 ZIP 也能列出根目录 ----
var flatWindow = OpenArchive(flatZip);
var flatRows = RowNames(flatWindow);
Check("1. 根目录有行", flatRows.Count == 1, $"{flatRows.Count} 行：{string.Join(" | ", flatRows)}");
Check("1b. 名称无乱码", flatRows.Count > 0 && flatRows[0].Contains("FDLP扫描引擎"), flatRows.FirstOrDefault() ?? "<空>");

Thread.Sleep(800);
DoubleClickRow(flatWindow, flatRows.FirstOrDefault() ?? string.Empty);
if (RowNames(flatWindow).Count == flatRows.Count)
{
    Console.WriteLine("  (retry double-click)");
    DoubleClickRow(flatWindow, flatRows.FirstOrDefault() ?? string.Empty);
}

var status = flatWindow.FindAllDescendants(automation.ConditionFactory.ByControlType(FlaUI.Core.Definitions.ControlType.Text))
    .Select(t => { try { return t.Name; } catch { return string.Empty; } })
    .Where(n => n.Contains("共 ") || n.Contains("失败") || n.Contains("正在")).ToList();
Console.WriteLine("status after double-click: " + string.Join(" | ", status));
var insideRows = RowNames(flatWindow);
Check("1c. 双击目录进入后有内容", insideRows.Count > 3, $"{insideRows.Count} 行：{string.Join(" | ", insideRows.Take(4))}");

flatWindow.Close();
Thread.Sleep(500);

// ---- 2. 内层压缩包按压缩包打开 ----
var outerWindow = OpenArchive(outerZip);
var outerRows = RowNames(outerWindow);
Console.WriteLine($"outer rows: {string.Join(" | ", outerRows)}");
if (outerRows.Count == 1)
{
    DoubleClickRow(outerWindow, outerRows[0]);
}

var insideOuter = RowNames(outerWindow);
Console.WriteLine($"inside outer: {string.Join(" | ", insideOuter)}");
var innerArchive = insideOuter.FirstOrDefault(row => row.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
if (innerArchive is null)
{
    Check("2. 内层压缩包按压缩包打开", false, "外层压缩包里没有 .zip，跳过");
}
else
{
    DoubleClickRow(outerWindow, innerArchive);
    Thread.Sleep(1500);
    var afterRows = RowNames(outerWindow);
    var address = Address(outerWindow);
    Check("2. 内层压缩包按压缩包打开",
        address.Contains(innerArchive, StringComparison.OrdinalIgnoreCase) || afterRows.Count != insideOuter.Count,
        $"地址：{address}；行数 {insideOuter.Count} → {afterRows.Count}");
    Check("2b. 内层列表非空", afterRows.Count > 0, $"{afterRows.Count} 行：{string.Join(" | ", afterRows.Take(4))}");
}

// ---- 3. 右键菜单 ----
outerWindow.SetForeground();
Thread.Sleep(300);
var anyRow = RowNames(outerWindow).FirstOrDefault();
var rowList = outerWindow.FindFirstDescendant(automation.ConditionFactory.ByControlType(FlaUI.Core.Definitions.ControlType.List));
var target = rowList?.FindFirstDescendant(automation.ConditionFactory.ByName(anyRow ?? string.Empty));
if (target is not null)
{
    target.RightClick();
    Thread.Sleep(900);
    var menuItems = automation.GetDesktop()
        .FindAllDescendants(automation.ConditionFactory.ByControlType(FlaUI.Core.Definitions.ControlType.MenuItem))
        .Select(item => item.Name)
        .ToList();
    var expected = new[] { "打开", "解压到当前位置", "解压到…", "删除", "重命名…", "复制路径" };
    var hits = expected.Count(name => menuItems.Contains(name));
    Check("3. 右键菜单出现", menuItems.Count > 0, string.Join(" | ", menuItems));
    Check("3b. 关键项齐全", hits >= 4, $"命中 {hits}/{expected.Length}: {string.Join(",", expected.Where(menuItems.Contains))}");
    Keyboard.Press(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);
}
else
{
    Check("3. 右键菜单出现", false, "找不到可右键的行");
}

outerWindow.Close();

Console.WriteLine($"SUMMARY: failures={failures}");
return failures == 0 ? 0 : 1;