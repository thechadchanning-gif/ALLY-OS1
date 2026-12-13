using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;
using Windows.Management.Deployment;

namespace AllyOS.Services;

public record Game(string Id, string Name, string Store, string Target, string? Args = null,
                   string? Cover = null, string? Hero = null);

public record Download(string Name, long Done, long Total);

public static class Games
{
    public static async Task<List<Game>> ScanAsync(Settings settings)
    {
        var custom = settings.CustomGames
            .Select(c => new Game("custom:" + c.Path, c.Name, "Eklenen", c.Path)).ToList();

        var all = await Task.Run(async () =>
        {
            var list = new List<Game>();
            Try("steam", () => list.AddRange(Steam()));
            Try("epic", () => list.AddRange(Epic()));
            Try("gog", () => list.AddRange(Gog()));
            try { list.AddRange(await XboxAsync()); }
            catch (Exception ex) { Log.Error("xbox", ex); }
            return list;
        });

        all.AddRange(custom);
        return all.GroupBy(g => g.Id).Select(g => g.First())
                  .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void Try(string what, Action action)
    {
        try { action(); } catch (Exception ex) { Log.Error(what, ex); }
    }

    // ---------- Steam ----------
    private static string? SteamRoot() =>
        (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string)?
        .Replace('/', '\\');

    private static IEnumerable<Dictionary<string, string>> SteamManifests()
    {
        var root = SteamRoot();
        if (root is null || !Directory.Exists(root)) yield break;

        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));

        foreach (var library in libraries)
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var file in Directory.GetFiles(apps, "appmanifest_*.acf"))
            {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(\\w+)\"\\s+\"([^\"]*)\""))
                        values.TryAdd(m.Groups[1].Value, m.Groups[2].Value);
                }
                catch (IOException ex) { Log.Error("acf", ex); continue; }
                if (values.ContainsKey("appid") && values.ContainsKey("name")) yield return values;
            }
        }
    }

    private static IEnumerable<Game> Steam()
    {
        var cache = Path.Combine(SteamRoot() ?? "", "appcache", "librarycache");
        foreach (var v in SteamManifests())
        {
            var id = v["appid"];
            var name = v["name"];
            // Redistributables and Proton runtimes are not games.
            if (id == "228980" || name.StartsWith("Proton") || name.StartsWith("Steam Linux Runtime")) continue;
            yield return new Game("steam:" + id, name, "Steam", "steam://rungameid/" + id,
                Cover: SteamArt(cache, id, "library_600x900.jpg"),
                Hero: SteamArt(cache, id, "library_hero.jpg"));
        }
    }

    private static string? SteamArt(string cache, string id, string file)
    {
        var flat = Path.Combine(cache, $"{id}_{file}");
        if (File.Exists(flat)) return flat;
        var dir = Path.Combine(cache, id);
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, file, SearchOption.AllDirectories).FirstOrDefault()
            : null;
    }

    public static List<Download> SteamDownloads()
    {
        var result = new List<Download>();
        foreach (var v in SteamManifests())
        {
            if (v.TryGetValue("BytesToDownload", out var t) && long.TryParse(t, out var total) &&
                v.TryGetValue("BytesDownloaded", out var d) && long.TryParse(d, out var done) &&
                total > 0 && done < total)
                result.Add(new Download(v["name"], done, total));
        }
        return result;
    }

    // ---------- Epic ----------
    private static IEnumerable<Game> Epic()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                               "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) yield break;

        foreach (var file in Directory.GetFiles(dir, "*.item"))
        {
            Game? game = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var r = doc.RootElement;
                string S(string key) => r.TryGetProperty(key, out var e) ? e.GetString() ?? "" : "";
                var isGame = r.TryGetProperty("AppCategories", out var c) &&
                             c.EnumerateArray().Any(x => x.GetString() == "games");
                var incomplete = r.TryGetProperty("bIsIncompleteInstall", out var i) && i.GetBoolean();
                if (isGame && !incomplete)
                {
                    var key = string.Join("%3A", S("CatalogNamespace"), S("CatalogItemId"), S("AppName"));
                    game = new Game("epic:" + S("AppName"), S("DisplayName"), "Epic",
                        $"com.epicgames.launcher://apps/{key}?action=launch&silent=true");
                }
            }
            catch (Exception ex) { Log.Error("epic manifest", ex); }
            if (game is not null) yield return game;
        }
    }

    // ---------- GOG ----------
    private static IEnumerable<Game> Gog()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        if (root is null) yield break;
        foreach (var id in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(id);
            var name = key?.GetValue("gameName") as string;
            var exe = key?.GetValue("exe") as string;
            if (name is not null && exe is not null && File.Exists(exe))
                yield return new Game("gog:" + id, name, "GOG", exe);
        }
    }

    // ---------- Xbox / Microsoft Store games ----------
    private static async Task<List<Game>> XboxAsync()
    {
        var result = new List<Game>();
        foreach (var package in new PackageManager().FindPackagesForUser(""))
        {
            try
            {
                if (package.IsFramework) continue;
                var folder = package.InstalledLocation.Path;
                var config = Path.Combine(folder, "MicrosoftGame.config");
                if (!File.Exists(config)) continue;   // only GDK games ship this file

                var entries = await package.GetAppListEntriesAsync();
                if (entries.Count == 0) continue;

                var visuals = XDocument.Load(config).Descendants("ShellVisuals").FirstOrDefault();
                string? Art(string attribute)
                {
                    var rel = visuals?.Attribute(attribute)?.Value;
                    if (rel is null) return null;
                    var full = Path.Combine(folder, rel);
                    return File.Exists(full) ? full : null;
                }

                result.Add(new Game("xbox:" + package.Id.FamilyName, package.DisplayName, "Xbox",
                    "explorer.exe", @"shell:AppsFolder\" + entries[0].AppUserModelId,
                    Art("Square480x480Logo") ?? Art("Square150x150Logo"), Art("SplashScreenImage")));
            }
            catch (Exception ex) { Log.Error("package", ex); }
        }
        return result;
    }
}
