using System.Security.Cryptography;
using System.Text;

namespace NanaZip.WinUI.Shell.Interop;

/// <summary>
/// Session password cache (classic FM keeps a password per archive so you do not
/// have to retype it for every entry/progress retry). Passwords are kept in
/// memory only and keyed by archive path + a hash of the address, never on disk.
/// </summary>
public static class PasswordCache
{
    private static readonly Dictionary<string, string> s_entries =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>上次成功使用的密码（用于对话框预填）。</summary>
    public static string? LastUsed { get; private set; }

    public static void Remember(string archivePath, string password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return;
        }

        s_entries[Key(archivePath)] = password;
        LastUsed = password;
    }

    public static string? TryGet(string archivePath) =>
        s_entries.TryGetValue(Key(archivePath), out var password) ? password : null;

    public static void Forget(string archivePath) => s_entries.Remove(Key(archivePath));

    public static void Clear()
    {
        s_entries.Clear();
        LastUsed = null;
    }

    public static int Count => s_entries.Count;

    /// <summary>同一个压缩包换名字后仍能命中，因此只取文件名 + 目录哈希。</summary>
    private static string Key(string archivePath)
    {
        try
        {
            var full = Path.GetFullPath(archivePath);
            var bytes = SHA256.HashData(Encoding.Unicode.GetBytes(full));
            return Path.GetFileName(full).ToLowerInvariant() + "|" + Convert.ToHexString(bytes)[..16];
        }
        catch
        {
            return archivePath;
        }
    }
}