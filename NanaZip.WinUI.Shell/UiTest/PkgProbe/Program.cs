using Windows.ApplicationModel;

// Prints what a process running with package identity sees, so we can verify the
// shell extension base directory resolution for a sparse (external location) package.
var log = Path.Combine(Path.GetTempPath(), "NanaZipPkgProbe.log");
var lines = new List<string> { $"probe start {DateTime.Now:HH:mm:ss}" };

try
{
    var package = Package.Current;
    lines.Add($"package       = {package.Id.Name}");
    lines.Add($"family        = {package.Id.FamilyName}");
    lines.Add($"installed     = {package.InstalledLocation.Path}");
    lines.Add($"installedPath = {package.InstalledPath}");

    try
    {
        var effective = package.EffectiveExternalLocation;
        lines.Add($"effectiveExt  = {(effective is null ? "<null>" : effective.Path)}");
        if (effective is not null)
        {
            var normalised = effective.Path.TrimStart('/').Replace('/', '\\');
            lines.Add($"effectiveWin  = {normalised}");
            lines.Add($"exe there     = {File.Exists(Path.Combine(normalised, "NanaZip.exe"))}");
            lines.Add($"ico there     = {File.Exists(Path.Combine(normalised, "Assets", "NanaZip.ico"))}");
            lines.Add($"dll there     = {File.Exists(Path.Combine(normalised, "NanaZip.ShellExtension.dll"))}");
        }
    }
    catch (Exception ex)
    {
        lines.Add($"effectiveExt  = EX {ex.GetType().Name} {ex.Message}");
    }
}
catch (Exception ex)
{
    lines.Add($"no identity   : {ex.GetType().Name} {ex.Message}");
}

File.WriteAllLines(log, lines);
Console.WriteLine(string.Join(Environment.NewLine, lines));