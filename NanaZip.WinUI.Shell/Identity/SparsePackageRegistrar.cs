using System.IO;
using Windows.Foundation.Metadata;

namespace NanaZip.WinUI.Shell.Identity;

/// <summary>
/// Registers the sparse MSIX package that gives this unpackaged app a package
/// identity. Identity is what keeps the Win11 modern context menu (the existing
/// IExplorerCommand shell extension) working without an MSIX install.
/// The app files stay loose in their folder; only the identity is registered.
/// </summary>
public static class SparsePackageRegistrar
{
    private const string ManifestRelativePath = @"NanaZip.Pkg.appxmanifest";

    public static async Task<string> TryRegisterAsync()
    {
        try
        {
            if (!ApiInformation.IsTypePresent(
                "Windows.Management.Deployment.PackageManager"))
            {
                return "不可用（缺 PackageManager API）";
            }

            var manifestPath = Path.Combine(
                AppContext.BaseDirectory, ManifestRelativePath);
            if (!File.Exists(manifestPath))
            {
                return $"未注册（缺少清单：{ManifestRelativePath}）";
            }

            var manager = new Windows.Management.Deployment.PackageManager();

            var options = new Windows.Management.Deployment.AddPackageOptions
            {
                AllowUnsigned = true,
                ExternalLocationUri = new Uri(AppContext.BaseDirectory),
            };
            var result = await manager.AddPackageByUriAsync(
                new Uri(manifestPath),
                options);

            if (result.IsRegistered)
            {
                return "注册成功（NanaZip.Pkg，Win11 新式菜单可用）";
            }

            return $"注册未确认：{result.ErrorText}";
        }
        catch (Exception ex)
        {
            return $"注册失败：{ex.Message}";
        }
    }
}
