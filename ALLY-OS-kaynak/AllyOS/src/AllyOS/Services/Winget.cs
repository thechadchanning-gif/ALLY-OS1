using System.Diagnostics;
using System.Text;

namespace AllyOS.Services;

public record Package(string Name, string Id);

public static class Winget
{
    /// <summary>Fixed allow-list: the only packages the app can install.</summary>
    public static readonly Package[] Catalog =
    {
        new("Steam", "Valve.Steam"),
        new("Epic Games Launcher", "EpicGames.EpicGamesLauncher"),
        new("GOG Galaxy", "GOG.Galaxy"),
        new("Ubisoft Connect", "Ubisoft.Connect"),
        new("EA app", "ElectronicArts.EADesktop"),
        new("Discord", "Discord.Discord"),
        new("VLC", "VideoLAN.VLC"),
        new("7-Zip", "7zip.7zip"),
    };

    public static async Task<bool> InstallAsync(Package package, Action<string> status)
    {
        try
        {
            var info = new ProcessStartInfo("winget")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
            };
            foreach (var a in new[] { "install", "--id", package.Id, "--exact", "--source", "winget",
                                      "--accept-source-agreements", "--accept-package-agreements" })
                info.ArgumentList.Add(a);

            using var process = Process.Start(info)!;
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                var text = line.Trim();
                if (text.Length > 3) status(text);      // skips spinner characters
            }
            await process.WaitForExitAsync();
            Log.Info($"winget {package.Id} exit {process.ExitCode}");
            return process.ExitCode == 0;
        }
        catch (Exception ex) { Log.Error("winget", ex); status(ex.Message); return false; }
    }
}
