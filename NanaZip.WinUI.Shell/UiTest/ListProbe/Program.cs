using System.Diagnostics;
using System.Text;

// Mirrors EngineLauncher.ListArchiveEntries + ArchiveNavigation.ChildrenOf so we can
// see exactly what the shell would render at the archive root.
var engine = args.Length > 0
    ? args[0]
    : @"D:\app\build_all_app\NanaZip\Deploy\NanaZipShell\NanaZip.Universal.Console.exe";
var archivePath = args.Length > 1
    ? args[1]
    : @"C:\Users\heguoxing\Desktop\FDLP扫描引擎测试报告-20261215.zip";

var psi = new ProcessStartInfo
{
    FileName = engine,
    Arguments = $"l -slt -y -sccUTF-8 \"{archivePath}\"",
    WorkingDirectory = Path.GetDirectoryName(archivePath)!,
    UseShellExecute = false,
    CreateNoWindow = true,
    RedirectStandardOutput = true,
    StandardOutputEncoding = new UTF8Encoding(false),
};

using var process = Process.Start(psi)!;
var blocks = new List<Dictionary<string, string>>();
var current = new Dictionary<string, string>(StringComparer.Ordinal);
string? line;
while ((line = process.StandardOutput.ReadLine()) is not null)
{
    if (string.IsNullOrWhiteSpace(line))
    {
        if (current.Count > 0)
        {
            blocks.Add(current);
            current = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        continue;
    }

    var separator = line.IndexOf(" = ", StringComparison.Ordinal);
    if (separator > 0)
    {
        current[line[..separator]] = line[(separator + 3)..];
    }
}

if (current.Count > 0)
{
    blocks.Add(current);
}

process.WaitForExit();

var entries = new List<(string Name, bool IsFolder)>();
for (var i = 1; i < blocks.Count; ++i)
{
    if (!blocks[i].TryGetValue("Path", out var path))
    {
        continue;
    }

    var attributes = blocks[i].GetValueOrDefault("Attributes") ?? string.Empty;
    entries.Add((path, attributes.Contains('D')));
}

static string ToSlash(string p) => p.Replace('\\', '/');
static string Normalize(string p) => ToSlash(p).Trim().Trim('/');
static string ParentOf(string p)
{
    p = Normalize(p);
    var index = p.LastIndexOf('/');
    return index < 0 ? string.Empty : p[..index];
}

Console.WriteLine($"entries = {entries.Count}");
foreach (var entry in entries.Take(6))
{
    Console.WriteLine($"  [{(entry.IsFolder ? "D" : "F")}] {entry.Name}   parent=[{ParentOf(entry.Name)}]");
}

var known = new HashSet<string>(
    entries.Where(e => e.IsFolder).Select(e => Normalize(e.Name)), StringComparer.OrdinalIgnoreCase);
var synthesized = new List<string>();
foreach (var entry in entries)
{
    var path = Normalize(entry.Name);
    var index = path.LastIndexOf('/');
    while (index > 0)
    {
        var candidate = path[..index];
        if (known.Add(candidate))
        {
            synthesized.Add(candidate);
        }

        index = candidate.LastIndexOf('/');
    }
}

Console.WriteLine($"synthesized folders = {synthesized.Count}");
foreach (var folder in synthesized.Take(6))
{
    Console.WriteLine("  + " + folder);
}

var all = entries.Select(e => e.Name).Concat(synthesized).ToList();
var rootRows = all.Where(name => ParentOf(name) == string.Empty).ToList();
Console.WriteLine($"ROOT ROWS = {rootRows.Count}");
foreach (var row in rootRows.Take(10))
{
    Console.WriteLine("  > " + row);
}