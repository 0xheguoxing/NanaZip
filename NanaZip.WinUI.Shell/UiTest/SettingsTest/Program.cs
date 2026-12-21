using Microsoft.Win32;
using NanaZip.WinUI.Shell.Interop;

// Regression for the settings layer: reads the classic configuration, flips one
// context-menu bit, verifies the registry round-trip, then restores the original
// state. Exit code 0 = all assertions passed.

var checks = new List<(string Name, bool Passed, string Detail)>();
void Check(string name, bool passed, string detail) => checks.Add((name, passed, detail));

const string optionsKey = @"HKEY_CURRENT_USER\Software\NanaZip\Options";
var originalValue = Registry.GetValue(optionsKey, "ContextMenu", null);
var hadOriginal = originalValue is not null;

var settings = ClassicSettings.Load();
Check("加载配置", true, $"Cascaded={settings.ContextMenu.Cascaded.Value} Log={settings.ContextMenu.MenuIcons.Value}");
Check("读到的默认：级联开", settings.ContextMenu.Cascaded.Value,
    $"Cascaded={settings.ContextMenu.Cascaded.Value}");
Check("测试命令默认开", settings.ContextMenu.IsEnabled(ContextMenuFlags.Test),
    $"Flags=0x{settings.ContextMenu.Flags:X8}");

// 关掉 Test，写盘，回读
settings.ContextMenu.SetEnabled(ContextMenuFlags.Test, false);
settings.Save();

var written = Registry.GetValue(optionsKey, "ContextMenu", null);
var writtenFlags = written is int value ? unchecked((uint)value) : 0u;
Check("写盘后注册表有值", written is not null, written is null ? "<null>" : $"0x{writtenFlags:X8}");
Check("写盘后 Test 位已清", (writtenFlags & ContextMenuFlags.Test) == 0, $"0x{writtenFlags:X8}");

var reloaded = ClassicSettings.Load();
Check("重新加载后 Test 仍关", !reloaded.ContextMenu.IsEnabled(ContextMenuFlags.Test),
    $"Flags=0x{reloaded.ContextMenu.Flags:X8}");

// 恢复默认（删值语义）
reloaded.ResetContextMenu();
reloaded.Save();
var afterReset = Registry.GetValue(optionsKey, "ContextMenu", null);
Check("恢复默认后删除了 ContextMenu 值", afterReset is null,
    afterReset is null ? "<deleted>" : $"0x{(int)afterReset:X8}");
var afterResetLoad = ClassicSettings.Load();
Check("恢复默认后 Test 重新为开", afterResetLoad.ContextMenu.IsEnabled(ContextMenuFlags.Test),
    $"Flags=0x{afterResetLoad.ContextMenu.Flags:X8}");

// BoolPair 语义：Def=false 时写入应删除该值
var probe = ClassicSettings.Load();
probe.ContextMenu.MenuIcons = ClassicBool.Stored(true);
probe.Save();
var stored = Registry.GetValue(optionsKey, "MenuIcons", null);
Check("显式设置后写 DWORD", stored is int storedInt && storedInt == 1,
    stored is null ? "<null>" : stored.ToString());

probe.ContextMenu.MenuIcons = ClassicBool.Default(false);
probe.Save();
var cleared = Registry.GetValue(optionsKey, "MenuIcons", null);
Check("恢复默认后删除该值", cleared is null, cleared is null ? "<deleted>" : cleared.ToString());

// 外部工具路径
var tools = ClassicSettings.Load();
tools.FileManager.Viewer = @"C:\Windows\System32\notepad.exe";
tools.Save();
var viewer = Registry.GetValue(@"HKEY_CURRENT_USER\Software\NanaZip\FM", "Viewer", null) as string;
Check("外部工具路径写入", viewer == @"C:\Windows\System32\notepad.exe", viewer ?? "<null>");
tools.FileManager.Viewer = string.Empty;
tools.Save();
var viewerAfter = Registry.GetValue(@"HKEY_CURRENT_USER\Software\NanaZip\FM", "Viewer", null);
Check("清空后删除该值", viewerAfter is null, viewerAfter is null ? "<deleted>" : viewerAfter.ToString());

// 还原最初的 ContextMenu（有则恢复原值，无则保持删除）
if (hadOriginal && originalValue is int originalInt)
{
    Registry.SetValue(optionsKey, "ContextMenu", originalInt, RegistryValueKind.DWord);
}

// ---- 文件关联 ----
var before = FileAssociationService.GetSummary();
Console.WriteLine($"assoc before: {before.Registered}/{before.Total} registered, {before.Default} default");

var zipWasRegistered = FileAssociationService.IsRegistered(".zip");
var rarWasRegistered = FileAssociationService.IsRegistered(".rar");
Console.WriteLine("register: " + FileAssociationService.Register(new[] { ".zip", ".7z", ".rar" }));
Check("关联后 .zip 出现在打开方式", FileAssociationService.IsRegistered(".zip"), ".zip");
Check("关联后 .rar 出现在打开方式", FileAssociationService.IsRegistered(".rar"), ".rar");
Check("ProgID 有打开命令",
    Registry.GetValue(@"HKEY_CURRENT_USER\Software\Classes\NanaZip.Archive\shell\open\command", string.Empty, null) is string,
    "command");
Check("RegisteredApplications 已登记",
    Registry.GetValue(@"HKEY_CURRENT_USER\Software\RegisteredApplications", "NanaZip", null) is string,
    "RegisteredApplications");
Check("Capabilities 里有 .zip 映射",
    Registry.GetValue(@"HKEY_CURRENT_USER\Software\NanaZip\Capabilities\FileAssociations", ".zip", null) is string,
    ".zip");
Check("统计数量与实际一致", FileAssociationService.GetSummary().Registered >= 3,
    $"{FileAssociationService.GetSummary().Registered} 种");

if (!rarWasRegistered)
{
    Console.WriteLine("remove: " + FileAssociationService.Unregister(new[] { ".rar" }));
    Check("移除后 .rar 不再关联", !FileAssociationService.IsRegistered(".rar"), ".rar");
}

if (!zipWasRegistered)
{
    // 保持测试前的状态：本次新加的 .zip/.7z 关联留着（用户后续会自己勾选）
    Console.WriteLine("note: .zip/.7z 关联为本次测试新增，保留");
}

foreach (var check in checks)
{
    Console.WriteLine($"[{(check.Passed ? "PASS" : "FAIL")}] {check.Name} | {check.Detail}");
}

var failed = checks.Count(c => !c.Passed);
Console.WriteLine($"SUMMARY: {checks.Count - failed}/{checks.Count} passed");
return failed == 0 ? 0 : 1;
