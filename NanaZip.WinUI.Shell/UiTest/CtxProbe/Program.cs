using System.Diagnostics;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

// ============================================================
// NanaZip shell probe (FlaUI/UIA3). Three modes:
//
//   --spy <exe> [args...] [--click <buttonName>]
//       Launches the shell with a command contract and records every window
//       it shows, so we can assert "one operation window, no main window".
//
//   --ctx <path> --menu <textPrefix> [--shot]
//       Right-clicks a real file in File Explorer, walks the NanaZip group of
//       the Windows 11 context menu and invokes the matching command - the
//       exact path a user takes - then spies on the shell process it starts.
//
//   (default)
//       Right-click dump of the context menu UIA tree.
// ============================================================

var mode = args.Length > 0 && args[0].StartsWith("--", StringComparison.Ordinal)
    ? args[0]
    : "dump";

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

if (mode == "--spy")
{
    return Spy.Run(args[1], BuildLaunchArguments(args, 2), Option("--click"), args.Contains("--shot"));
}

if (mode == "--ctx")
{
    return Ctx.Run(Option("--ctx") ?? throw new ArgumentException("--ctx <path> required"),
        Option("--menu") ?? throw new ArgumentException("--menu <text> required"),
        args.Contains("--shot"));
}

return Dump.Run();

static List<string> BuildLaunchArguments(string[] argv, int start)
{
    var result = new List<string>();
    for (var i = start; i < argv.Length; ++i)
    {
        if (argv[i] is "--shot" or "--click")
        {
            ++i;
            continue;
        }

        result.Add(argv[i]);
    }

    return result;
}

/// <summary>Window recorder for one shell process.</summary>
static class Spy
{
    public static int Run(string exe, IReadOnlyList<string> arguments, string? clickName, bool shots)
    {
        var startInfo = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var result = Watch(process, clickName, shots);
        result.Print();
        return 0;
    }

    public sealed record SpyResult(
        int ExitCode,
        int MaxParallel,
        List<string> Windows,
        List<string> Percents,
        List<string> Statuses,
        List<string> Timeline)
    {
        public void Print()
        {
            Console.WriteLine($"EXITCODE: {this.ExitCode}");
            Console.WriteLine($"MAX-PARALLEL-WINDOWS: {this.MaxParallel}");
            Console.WriteLine($"DISTINCT-WINDOWS: {this.Windows.Count}");
            foreach (var window in this.Windows)
            {
                Console.WriteLine($"  WINDOW: '{window}'");
            }

            Console.WriteLine($"PERCENTS: {string.Join(", ", this.Percents)}");
            Console.WriteLine($"STATUS-TEXTS: {string.Join(" | ", this.Statuses)}");
            Console.WriteLine("TIMELINE:");
            foreach (var line in this.Timeline)
            {
                Console.WriteLine("  " + line);
            }
        }
    }

    /// <summary>Records windows of the given process until it exits.</summary>
    public static SpyResult Watch(Process process, string? clickName, bool shots)
    {
        using var automation = new UIA3Automation();
        var windows = new List<string>();
        var percents = new List<string>();
        var statuses = new List<string>();
        var timeline = new List<string>();
        var maxParallel = 0;
        var clicked = false;
        var clock = Stopwatch.StartNew();
        while (!process.HasExited && clock.Elapsed < TimeSpan.FromMinutes(3))
        {
            var visible = new List<string>();
            AutomationElement? tracked = null;
            foreach (var candidate in automation.GetDesktop().FindAllChildren())
            {
                try
                {
                    if (candidate.Properties.ProcessId.ValueOrDefault != process.Id)
                    {
                        continue;
                    }

                    visible.Add(candidate.Name);
                    tracked ??= candidate;
                }
                catch
                {
                    // window vanished while enumerating
                }
            }

            maxParallel = Math.Max(maxParallel, visible.Count);
            foreach (var name in visible)
            {
                var entry = $"{clock.Elapsed.TotalSeconds,5:0.0}s  {name}";
                if (!timeline.Contains(entry))
                {
                    timeline.Add(entry);
                }

                if (!windows.Contains(name))
                {
                    windows.Add(name);
                }
            }

            if (tracked is not null)
            {
                ReadTexts(tracked, percents, statuses);
                if (clickName is not null && !clicked)
                {
                    clicked = TryClick(tracked, clickName);
                }

                if (shots && visible.Count > 0 && clock.Elapsed.TotalSeconds > 1.5)
                {
                    try
                    {
                        tracked.Capture().Save(
                            Path.Combine(Path.GetTempPath(), $"spy_shot{(int)(clock.Elapsed.TotalSeconds * 2):000}.png"));
                    }
                    catch
                    {
                        // best effort
                    }
                }
            }

            Thread.Sleep(120);
        }

        if (!process.HasExited)
        {
            Console.WriteLine("TIMEOUT: window still open, closing it");
            try { process.Kill(true); } catch { /* already gone */ }
            process.WaitForExit(5000);
        }

        var exitCode = -1;
        try
        {
            exitCode = process.HasExited ? process.ExitCode : -1;
        }
        catch
        {
            // process was not started by us; exit code unavailable
        }

        return new SpyResult(
            exitCode,
            maxParallel,
            windows,
            percents,
            statuses,
            timeline);
    }

    private static void ReadTexts(
        AutomationElement window,
        List<string> percents,
        List<string> statuses)
    {
        try
        {
            foreach (var text in window.FindAllDescendants())
            {
                string name;
                try
                {
                    name = text.Name;
                }
                catch
                {
                    continue;
                }

                if (name.Length == 0)
                {
                    continue;
                }

                if (name.EndsWith('%') && int.TryParse(name.TrimEnd('%'), out _))
                {
                    if (!percents.Contains(name))
                    {
                        percents.Add(name);
                    }
                }
                else if (!statuses.Contains(name))
                {
                    statuses.Add(name);
                }
            }
        }
        catch
        {
            // tree changed under us
        }
    }

    private static bool TryClick(AutomationElement window, string clickName)
    {
        try
        {
            var button = window.FindFirstDescendant(cf => cf.ByName(clickName));
            if (button is null)
            {
                return false;
            }

            Console.WriteLine($"CLICK: '{clickName}' type={button.ControlType}");
            var invoke = button.Patterns.Invoke.PatternOrDefault;
            if (invoke is not null)
            {
                invoke.Invoke();
                return true;
            }

            Mouse.LeftClick(button.GetClickablePoint());
            return true;
        }
        catch (Exception error)
        {
            Console.WriteLine("CLICK-ERROR: " + error.Message);
            return false;
        }
    }
}

/// <summary>Drives the real Explorer context menu end to end.</summary>
static class Ctx
{
    public static int Run(string targetPath, string menuPrefix, bool shots)
    {
        var full = Path.GetFullPath(targetPath);
        if (!File.Exists(full) && !Directory.Exists(full))
        {
            Console.Error.WriteLine($"FAIL: target not found: {full}");
            return 2;
        }

        var folder = File.Exists(full)
            ? Path.GetDirectoryName(full)!
            : Path.GetDirectoryName(full.TrimEnd('\\'))!;
        var leaf = Path.GetFileName(full.TrimEnd('\\'));
        var folderName = Path.GetFileName(folder);

        // 关掉同一目录下已存在的资源管理器窗口，避免命中过期窗口。
        try
        {
            var shellWindows = (dynamic)Activator.CreateInstance(
                Type.GetTypeFromProgID("Shell.Application")!)!;
            foreach (var existing in shellWindows.Windows())
            {
                try
                {
                    string url = existing.LocationURL;
                    if (!string.IsNullOrEmpty(url)
                        && url.Replace('/', '\\').Contains(folder.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase))
                    {
                        existing.Quit();
                    }
                }
                catch
                {
                    // window already closed
                }
            }
        }
        catch
        {
            // no shell automation available; ignore
        }

        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });

        using var automation = new UIA3Automation();
        AutomationElement? window = null;
        for (var i = 0; i < 40 && window is null; i++)
        {
            Thread.Sleep(400);
            window = automation.GetDesktop().FindAllChildren()
                .FirstOrDefault(candidate =>
                {
                    try
                    {
                        return candidate.ControlType == ControlType.Window
                               && candidate.ClassName == "CabinetWClass"
                               && candidate.Name.Contains(folderName, StringComparison.OrdinalIgnoreCase);
                    }
                    catch
                    {
                        return false;
                    }
                });
        }

        if (window is null)
        {
            Console.Error.WriteLine("FAIL: explorer window not found");
            return 2;
        }

        window.SetForeground();
        Thread.Sleep(600);

        AutomationElement? item = null;
        for (var i = 0; i < 25 && item is null; i++)
        {
            var matches = window.FindAllDescendants(cf => cf.ByName(leaf));
            item = matches.FirstOrDefault(m => m.ControlType is ControlType.ListItem or ControlType.DataItem);
            Thread.Sleep(matches.Length == 0 ? 400 : 100);
        }

        if (item is null)
        {
            Console.Error.WriteLine("FAIL: item not found in Explorer: " + leaf);
            return 2;
        }

        var point = item.GetClickablePoint();
        Mouse.MoveTo(point);
        Mouse.RightClick(point);
        Thread.Sleep(1400);

        var desktop = automation.GetDesktop();
        var root = desktop.FindAllDescendants()
            .FirstOrDefault(e =>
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
        if (root is null)
        {
            Console.Error.WriteLine("FAIL: NanaZip group missing from the context menu");
            Console.Error.WriteLine("MENU-ITEMS-DUMP:");
            foreach (var element in desktop.FindAllDescendants())
            {
                try
                {
                    if (element.ControlType == ControlType.MenuItem)
                    {
                        Console.Error.WriteLine($"  [{element.ClassName}] {element.Name}");
                    }
                }
                catch
                {
                    // vanished
                }
            }

            Keyboard.Press(VirtualKeyShort.ESCAPE);
            return 1;
        }

        root.Patterns.ExpandCollapse.PatternOrDefault?.Expand();
        Thread.Sleep(1200);

        var candidates = desktop.FindAllDescendants()
            .Where(e =>
            {
                try
                {
                    return e.ControlType == ControlType.MenuItem
                           && e.Name.StartsWith(menuPrefix, StringComparison.Ordinal)
                           && !e.Name.Contains("NanaZip", StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return false;
                }
            })
            .ToList();
        var command = candidates.FirstOrDefault(e => e.Name == menuPrefix) ?? candidates.FirstOrDefault();
        if (command is null)
        {
            Console.Error.WriteLine($"FAIL: menu command '{menuPrefix}' not found");
            Console.Error.WriteLine("SUBMENU-DUMP:");
            foreach (var element in desktop.FindAllDescendants())
            {
                try
                {
                    if (element.ControlType == ControlType.MenuItem)
                    {
                        Console.Error.WriteLine($"  [{element.ClassName}] {element.Name}");
                    }
                }
                catch
                {
                    // vanished
                }
            }

            Keyboard.Press(VirtualKeyShort.ESCAPE);
            return 1;
        }

        Console.WriteLine($"INVOKE: {command.Name}");
        command.Patterns.Invoke.PatternOrDefault?.Invoke();

        // Wait for the shell the shell extension starts, then follow it to exit.
        Process? shell = null;
        for (var i = 0; i < 40 && shell is null; i++)
        {
            Thread.Sleep(250);
            shell = Process.GetProcessesByName("NanaZip.WinUI.Shell")
                .OrderByDescending(candidate => candidate.StartTime)
                .FirstOrDefault();
        }

        if (shell is null)
        {
            Console.Error.WriteLine("FAIL: shell process never started (classic fallback?)");
            return 1;
        }

        Console.WriteLine($"SHELL: pid={shell.Id}");
        var result = Spy.Watch(shell, null, shots);
        result.Print();
        return result.ExitCode == 0 ? 0 : 1;
    }
}

/// <summary>Dumps the context menu UIA tree (diagnostics).</summary>
static class Dump
{
    public static int Run()
    {
        var folder = Path.Combine(Path.GetTempPath(), "nanazip_ctxprobe");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "nanazip_probe.txt"), "probe");
        if (!File.Exists(Path.Combine(folder, "nanazip_probe.zip"))) { File.WriteAllText(Path.Combine(folder, "nanazip_probe.zip"), "probe"); }
        var title = Path.GetFileName(folder);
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
            Console.WriteLine("FAIL: explorer window not found");
            return 1;
        }

        window.SetForeground();
        Thread.Sleep(500);
        AutomationElement? item = null;
        for (var i = 0; i < 20 && item is null; i++)
        {
            item = window.FindAllDescendants(cf => cf.ByName("nanazip_probe.zip"))
                .FirstOrDefault(m => m.ControlType is ControlType.ListItem or ControlType.DataItem);
            Thread.Sleep(200);
        }

        if (item is null)
        {
            Console.WriteLine("FAIL: file item not found");
            return 1;
        }

        var point = item.GetClickablePoint();
        Mouse.MoveTo(point);
        Mouse.RightClick(point);
        Thread.Sleep(1500);

        var desktop = automation.GetDesktop();
        var root = desktop.FindAllDescendants()
            .FirstOrDefault(e =>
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
        root?.Patterns.ExpandCollapse.PatternOrDefault?.Expand();
        Thread.Sleep(1200);

        var builder = new StringBuilder();
        foreach (var element in desktop.FindAllDescendants())
        {
            try
            {
                if (element.Name.Length == 0)
                {
                    continue;
                }

                builder.AppendLine($"{element.ControlType}\t{element.Name.Replace('\n', ' ')}\t{element.ClassName}");
            }
            catch
            {
                // vanished
            }
        }

        var treePath = Path.Combine(Path.GetTempPath(), "ctxprobe_tree.txt");
        File.WriteAllText(treePath, builder.ToString());
        Console.WriteLine("tree: " + treePath);
        Keyboard.Press(VirtualKeyShort.ESCAPE);
        return 0;
    }
}
