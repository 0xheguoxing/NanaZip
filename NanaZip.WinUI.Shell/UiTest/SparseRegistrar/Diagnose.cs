using Windows.Management.Deployment;

// Try alternate deployment APIs to find one that accepts a sparse (external location) package.
var folder = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
var manifest = Path.Combine(folder, "AppxManifest.xml");
var externalUri = new Uri(Path.GetFullPath(folder) + Path.DirectorySeparatorChar);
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

await Try("add-empty-options", () => manager.AddPackageByUriAsync(
    new Uri(manifest), new AddPackageOptions()));

await Try("add-unsigned-only", () => manager.AddPackageByUriAsync(
    new Uri(manifest), new AddPackageOptions { AllowUnsigned = true }));

await Try("add-with-external", () => manager.AddPackageByUriAsync(
    new Uri(manifest), new AddPackageOptions
    {
        AllowUnsigned = true,
        ExternalLocationUri = externalUri,
    }));

await Try("stage-with-external", () => manager.StagePackageByUriAsync(
    new Uri(manifest), new StagePackageOptions
    {
        AllowUnsigned = true,
        ExternalLocationUri = externalUri,
    }));

await Try("add-null-options", () => manager.AddPackageByUriAsync(
    new Uri(manifest), null!));

return 0;