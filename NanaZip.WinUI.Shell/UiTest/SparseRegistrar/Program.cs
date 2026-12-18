using Windows.Management.Deployment;

// Minimal sparse-package registrar used to diagnose/replace the PowerShell path.
// Usage: NanaZip.SparseRegistrar <app-folder> [external|unsigned|externalonly|default]
var folder = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
var manifest = Path.Combine(folder, "AppxManifest.xml");
Console.WriteLine($"folder    = {folder}");
Console.WriteLine($"manifest  = {manifest} exists={File.Exists(manifest)}");
if (!File.Exists(manifest))
{
    return 2;
}

var mode = args.Length > 1 ? args[1] : "external";
var externalLocation = new Uri(Path.GetFullPath(folder) + Path.DirectorySeparatorChar);
var packageUri = new Uri(manifest);
Console.WriteLine($"mode      = {mode}");
Console.WriteLine($"packageUri= {packageUri}");
Console.WriteLine($"extUri    = {externalLocation}");

try
{
    var manager = new PackageManager();
    AddPackageOptions? options = mode switch
    {
        "external" => new AddPackageOptions
        {
            AllowUnsigned = true,
            ExternalLocationUri = externalLocation,
        },
        "unsigned" => new AddPackageOptions { AllowUnsigned = true },
        "externalonly" => new AddPackageOptions { ExternalLocationUri = externalLocation },
        _ => new AddPackageOptions(),
    };

    var operation = manager.AddPackageByUriAsync(packageUri, options!);
    var result = await operation;
    Console.WriteLine($"IsRegistered = {result.IsRegistered}");
    Console.WriteLine($"ErrorText    = {result.ErrorText}");
    if (result.ExtendedErrorCode is { } error)
    {
        Console.WriteLine($"Extended     = 0x{error.HResult:X8} {error.Message}");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"EXCEPTION: {ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message.Split('\n')[0]}");
    return 1;
}

return 0;