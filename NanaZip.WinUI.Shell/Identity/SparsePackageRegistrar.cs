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
    private const string ManifestRelativePath = @"AppxManifest.xml";

    public static async Task<string> TryRegisterAsync()
    {
        try
        {
            // 已经注册过：直接确认状态（松散清单 API 在部分 Insider 版本上
            // 会返回 0x80070057，重复调用没有意义）
            var registered = Windows.ApplicationModel.Package.Current;
            if (registered is not null)
            {
                return $"已注册：{registered.Id.FullName}";
            }
        }
        catch
        {
            // 没有包身份，继续尝试注册
        }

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
            var hr = $"0x{ex.HResult:X8}";
            var hint = ex.HResult switch
            {
                unchecked((int)0x80070057) =>
                    "（松散清单 API 在此系统版本不可用，请运行 NanaZip.WinUI.Shell\\tools\\fix-menu.ps1 走签名路径）",
                unchecked((int)0x80073D2E) => "（清单缺少 uap10:AllowExternalContent）",
                unchecked((int)0x80073D2C) => "（包未签名，需先信任开发证书）",
                _ => string.Empty,
            };
            return $"注册失败：{hr} {ex.Message.Trim()}{hint}";
        }
    }
}
