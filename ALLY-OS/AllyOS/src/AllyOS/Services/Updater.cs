using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace AllyOS.Services;

public record Release(Version Version, string Url, string Sha256);
public record UpdateCheck(Release? Release, string Message);

/// <summary>Looks at the latest GitHub release of the repository this build came from.</summary>
public static class Updater
{
    private const string Asset = "ALLY-OS-SETUP.exe";

    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version is { } v
        ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);

    private static string Repository => Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "UpdateRepo")?.Value ?? "";

    private static HttpClient Client()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AllyOS", Current.ToString()));
        return client;
    }

    public static async Task<UpdateCheck> CheckAsync()
    {
        if (Repository.Length == 0) return new(null, "Bu kurulumda güncelleme kaynağı ayarlı değil.");
        try
        {
            using var client = Client();
            using var doc = JsonDocument.Parse(await client.GetStringAsync(
                $"https://api.github.com/repos/{Repository}/releases/latest"));
            var root = doc.RootElement;
            if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version))
                return new(null, "Sürüm bilgisi okunamadı.");
            if (version <= Current) return new(null, "ALLY OS güncel.");

            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != Asset) continue;
                var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
                if (!digest.StartsWith("sha256:")) break;   // never install something we cannot verify
                return new(new Release(version, asset.GetProperty("browser_download_url").GetString()!,
                                       digest["sha256:".Length..]), "");
            }
            return new(null, "Yeni sürümün doğrulanabilir kurulum dosyası yok.");
        }
        catch (Exception ex)
        {
            Log.Error("update check", ex);
            return new(null, "Güncelleme denetlenemedi. İnternet bağlantısını kontrol et.");
        }
    }

    public static async Task<bool> InstallAsync(Release release)
    {
        try
        {
            using var client = Client();
            var bytes = await client.GetByteArrayAsync(release.Url);
            if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256 uyuşmuyor");

            var file = Path.Combine(Path.GetTempPath(), Asset);
            await File.WriteAllBytesAsync(file, bytes);
            Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /CLOSEAPPLICATIONS /RELAUNCH") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) { Log.Error("update install", ex); return false; }
    }
}
