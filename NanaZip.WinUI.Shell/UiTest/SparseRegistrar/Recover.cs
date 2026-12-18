using Windows.Management.Deployment;

// Last-resort registration attempts: try the Register API family (needs a signed
// package) instead of the Add family, which is the path that is currently wedged.
var folder = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
var msix = args.Length > 1 ? args[1] : Path.Combine(folder, "NanaZip.Pkg.msix");
var externalUri = new Uri(Path.GetFullPath(folder) + Path.DirectorySeparatorChar);
var packageUri = new Uri(msix);

Console.WriteLine($"package : {packageUri} exists={File.Exists(msix)}");
Console.WriteLine($"external: {externalUri}");

var manager = new PackageManager();

async Task Try(string label, Func<Windows.Foundation.IAsyncOperationWithProgress<DeploymentResult, DeploymentProgress>> action)
{
    try
    {
        var result = await action();
        Console.WriteLine($"[{label}] IsRegistered={result.IsRegistered} text={result.ErrorText}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[{label}] {ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message.Split('\n')[0]}");
    }
}

await Try("register-external", () => manager.RegisterPackageByUriAsync(
    packageUri, new RegisterPackageOptions
    {
        ExternalLocationUri = externalUri,
        DeveloperMode = true,
    }));

await Try("register-plain", () => manager.RegisterPackageByUriAsync(
    packageUri, new RegisterPackageOptions()));

await Try("stage-msix", () => manager.StagePackageByUriAsync(
    packageUri, new StagePackageOptions
    {
        ExternalLocationUri = externalUri,
        DeveloperMode = true,
    }));

return 0;