using System.Diagnostics;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

// Probe: does the Windows 11 context menu for packaged apps show the NanaZip group?
// Opens Explorer on a temp folder, right-clicks a file and dumps the UIA tree.
var folderArg = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
var folder = folderArg ?? Path.Combine(Path.GetTempPath(), "nanazip_ctxprobe");
Directory.CreateDirectory(folder);
File.WriteAllText(Path.Combine(folder, "nanazip_probe.txt"), "probe");
File.WriteAllText(Path.Combine(folder, "nanazip_probe.zip"), "probe");

var title = Path.GetFileName(folder.TrimEnd('\\'));
Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });

using var automation = new UIA3Automation();
AutomationElement? window = null;
for (var i = 0; i < 40 && window is null; i++)
{
    Thread.Sleep(500);
    window = automation.GetDesktop().FindAllChildren()
        .FirstOrDefault(w => w.Name.Contains(title, StringComparison.OrdinalIgnoreCase)
                             && w.ControlType == ControlType.Window);
}
if (window is null)
{
    Console.WriteLine("FAIL: explorer window not found; top-level windows:");
    foreach (var w in automation.GetDesktop().FindAllChildren())
    {
        Console.WriteLine($"  {w.ControlType} | {w.Name} | {w.ClassName}");
    }
    return 1;
}
Console.WriteLine($"window: {window.Name} {window.BoundingRectangle}");
window.SetForeground();
Thread.Sleep(500);

AutomationElement? item = null;
for (var i = 0; i < 20 && item is null; i++)
{
    var matches = window.FindAllDescendants(cf => cf.ByName("nanazip_probe.txt"));
    foreach (var m in matches)
    {
        Console.WriteLine($"match: type={m.ControlType} name={m.Name} rect={m.BoundingRectangle}");
    }
    item = matches.FirstOrDefault(m => m.ControlType == ControlType.ListItem || m.ControlType == ControlType.DataItem)
           ?? matches.FirstOrDefault();
    if (item is null)
    {
        Thread.Sleep(500);
    }
}
if (item is null)
{
    Console.WriteLine("FAIL: file item not found");
    return 1;
}

var point = item.GetClickablePoint();
Console.WriteLine($"right-click at {point}");
Mouse.MoveTo(point);
Mouse.RightClick(point);
Thread.Sleep(1500);

var shot = Path.Combine(Path.GetTempPath(), "ctxprobe_menu.png");
try
{
    window.Capture().Save(shot);
    Console.WriteLine("shot: " + shot);
}
catch (Exception ex)
{
    Console.WriteLine("shot fail: " + ex.Message);
}

var desktop = automation.GetDesktop();
foreach (var child in desktop.FindAllChildren())
{
    Console.WriteLine($"top: {child.ControlType} | {child.Name} | {child.ClassName} | {child.BoundingRectangle}");
}

var all = desktop.FindAllDescendants();
Console.WriteLine("total descendants: " + all.Length);
var sb = new StringBuilder();
foreach (var e in all)
{
    try
    {
        var name = e.Name;
        if (name.Length == 0)
        {
            continue;
        }
        sb.AppendLine($"{e.ControlType}\t{name.Replace('\n', ' ')}\t{e.ClassName}");
        if (name.Contains("NanaZip", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"HIT: {e.ControlType} | {name} | {e.ClassName}");
        }
    }
    catch
    {
        // element vanished
    }
}

File.WriteAllText(Path.Combine(Path.GetTempPath(), "ctxprobe_tree.txt"), sb.ToString());
Console.WriteLine("tree: " + Path.Combine(Path.GetTempPath(), "ctxprobe_tree.txt"));

// Hover the NanaZip root item and inspect the submenu it exposes.
var nz = all.FirstOrDefault(e =>
{
    try
    {
        return e.ControlType == ControlType.MenuItem
               && e.Name.Contains("NanaZip", StringComparison.OrdinalIgnoreCase);
    }
    catch
    {
        return false;
    }
});
if (nz is not null)
{
    var r = nz.BoundingRectangle;
    Console.WriteLine($"nz item: {nz.Name} rect={r}");
    var expanded = false;
    try
    {
        var ec = nz.Patterns.ExpandCollapse.PatternOrDefault;
        Console.WriteLine("ExpandCollapse supported: " + (ec is not null));
        if (ec is not null)
        {
            ec.Expand();
            expanded = true;
            Console.WriteLine("expanded via ExpandCollapse pattern");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("expand pattern fail: " + ex.Message);
    }
    if (!expanded)
    {
        var inv = nz.Patterns.Invoke.PatternOrDefault;
        Console.WriteLine("Invoke supported: " + (inv is not null));
        if (inv is not null)
        {
            try
            {
                inv.Invoke();
                expanded = true;
                Console.WriteLine("invoked via Invoke pattern");
            }
            catch (Exception ex)
            {
                Console.WriteLine("invoke fail: " + ex.Message);
            }
        }
    }
    if (!expanded)
    {
        Mouse.MoveTo((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        Thread.Sleep(300);
        Mouse.LeftClick(new System.Drawing.Point((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2)));
        Console.WriteLine("clicked nz item via mouse");
    }
    Thread.Sleep(1800);

    try
    {
        Capture.MainScreen().ToFile(Path.Combine(Path.GetTempPath(), "ctxprobe_submenu.png"));
        Console.WriteLine("shot2: " + Path.Combine(Path.GetTempPath(), "ctxprobe_submenu.png"));
    }
    catch (Exception ex)
    {
        Console.WriteLine("shot2 fail: " + ex.Message);
    }

    var all2 = desktop.FindAllDescendants();
    Console.WriteLine("after hover descendants: " + all2.Length);
    var sb2 = new StringBuilder();
    foreach (var e in all2)
    {
        try
        {
            var name = e.Name;
            if (name.Length == 0)
            {
                continue;
            }
            sb2.AppendLine($"{e.ControlType}\t{name.Replace('\n', ' ')}\t{e.ClassName}");
            if (e.ControlType == ControlType.MenuItem)
            {
                Console.WriteLine($"MI: {name}");
            }
        }
        catch
        {
            // element vanished
        }
    }

    File.WriteAllText(Path.Combine(Path.GetTempPath(), "ctxprobe_tree_sub.txt"), sb2.ToString());
    Console.WriteLine("tree2: " + Path.Combine(Path.GetTempPath(), "ctxprobe_tree_sub.txt"));

    if (args.Contains("--invoke"))
    {
        var addItem = all2.FirstOrDefault(e =>
        {
            try
            {
                return e.ControlType == ControlType.MenuItem
                       && e.Name.StartsWith("Add to archive", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        });
        if (addItem is not null)
        {
            Console.WriteLine("invoking: " + addItem.Name);
            var invPattern = addItem.Patterns.Invoke.PatternOrDefault;
            if (invPattern is not null)
            {
                invPattern.Invoke();
            }
            else
            {
                var p = addItem.GetClickablePoint();
                Mouse.LeftClick(p);
            }
            Thread.Sleep(4000);
            foreach (var proc in Process.GetProcessesByName("NanaZip.WinUI.Shell"))
            {
                Console.WriteLine($"SHELLPROC {proc.Id} title='{proc.MainWindowTitle}' responding={proc.Responding}");
            }
            try
            {
                Capture.MainScreen().ToFile(Path.Combine(Path.GetTempPath(), "ctxprobe_invoked.png"));
                Console.WriteLine("shot3: " + Path.Combine(Path.GetTempPath(), "ctxprobe_invoked.png"));
            }
            catch (Exception ex)
            {
                Console.WriteLine("shot3 fail: " + ex.Message);
            }
        }
        else
        {
            Console.WriteLine("addItem not found");
        }
    }
}

Keyboard.Press(VirtualKeyShort.ESCAPE);
Thread.Sleep(300);
try
{
    window.Patterns.Window.Pattern.Close();
}
catch
{
    // best effort
}
return 0;
