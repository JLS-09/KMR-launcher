using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace KMRLauncherMvvm.Services;

public record ProtonBuild(string Value, string Name, string Detail);

public static class ProtonBuilds
{
    public const string GeLatest = "GE-Proton";
    public const string UmuLatest = "UMU-Proton";

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string Steam = Path.Combine(Home, ".local", "share", "Steam");
    private static readonly string FlatpakSteam = Path.Combine(Home, ".var", "app", "com.valvesoftware.Steam", "data", "Steam");

    public static readonly string UmuFolder = Path.Combine(Steam, "compatibilitytools.d");

    public static List<string> SearchFolders(IEnumerable<string>? extra = null)
    {
        List<string> folders =
        [
            UmuFolder,
            Path.Combine(Home, ".steam", "root", "compatibilitytools.d"),
            Path.Combine(FlatpakSteam, "compatibilitytools.d"),
            "/usr/share/steam/compatibilitytools.d",
            Path.Combine(Home, ".local", "share", "umu", "compatibilitytools"),
            Path.Combine(Home, ".config", "heroic", "tools", "proton")
        ];
        foreach (var steam in new[] { Steam, FlatpakSteam })
            folders.AddRange(SteamLibraries(steam).Select(l => Path.Combine(l, "steamapps", "common")));
        folders.AddRange(extra ?? []);
        return folders;
    }

    public static List<string> SteamLibraries(string steamRoot)
    {
        var file = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(file)) return [steamRoot, .. ParseLibraryFolders(File.ReadAllText(file))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        return [steamRoot];
    }

    public static IEnumerable<string> ParseLibraryFolders(string vdf) =>
        Regex.Matches(vdf, "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"")
            .Select(m => m.Groups[1].Value.Replace("\\\\", "\\"));

    public static List<ProtonBuild> Choices(IEnumerable<string>? extraFolders = null) =>
    [
        new(GeLatest, Describe(GeLatest), "downloaded and kept up to date by umu-run"),
        new(UmuLatest, Describe(UmuLatest), "umu-run's default, downloaded by umu-run"),
        .. Installed(SearchFolders(extraFolders))
    ];

    public static List<ProtonBuild> Installed(IEnumerable<string> folders)
    {
        var seen = new HashSet<string>();
        var builds = new List<ProtonBuild>();
        var newestFirst = Comparer<string>.Create((a, b) => CkanVersion.Compare(b, a));

        foreach (var folder in folders.Where(Directory.Exists))
        {
            var isBuild = IsBuild(folder);
            var found = isBuild ? [folder] : SafeSubfolders(folder).Where(IsBuild);
            var detail = Shorten(isBuild ? Path.GetDirectoryName(folder.TrimEnd('/')) ?? folder : folder);
            foreach (var dir in found.OrderBy(d => Path.GetFileName(d.TrimEnd('/')), newestFirst))
            {
                if (!seen.Add(RealPath(dir))) continue;
                builds.Add(new ProtonBuild(dir, Path.GetFileName(dir.TrimEnd('/')), detail));
            }
        }

        return builds;
    }

    public static int CountIn(string folder) =>
        !Directory.Exists(folder) ? 0 : IsBuild(folder) ? 1 : SafeSubfolders(folder).Count(IsBuild);

    private static IEnumerable<string> SafeSubfolders(string folder)
    {
        try
        {
            return Directory.GetDirectories(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string Shorten(string path) =>
        path.StartsWith(Home + "/", StringComparison.Ordinal) ? "~" + path[Home.Length..] : path;

    public static bool IsLatest(string value) => value is GeLatest or UmuLatest;

    public static bool IsBuild(string dir) => File.Exists(Path.Combine(dir, "proton"));

    public static bool IsMissing(string value) => !IsLatest(value) && !IsBuild(value);

    public static string Describe(string value) => value switch
    {
        GeLatest => "GE-Proton (latest)",
        UmuLatest => "UMU-Proton (latest)",
        _ => ShortName(value)
    };

    public static string ShortName(string value) =>
        IsLatest(value) ? value : Path.GetFileName(value.TrimEnd('/'));

    public static string? ProtonPath(string value) => value == UmuLatest ? null : value;

    public static string? WineServer(string value, string? umuFolder = null)
    {
        var build = IsLatest(value) ? Newest(umuFolder ?? UmuFolder, value) : value;
        if (build is null) return null;

        return new[] { "files", "dist" }.Select(d => Path.Combine(build, d, "bin", "wineserver"))
            .FirstOrDefault(File.Exists);
    }

    private static string? Newest(string folder, string prefix) =>
        Installed([folder]).FirstOrDefault(b => b.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?.Value;

    public static string RealPath(string path)
    {
        var current = "/";
        foreach (var part in Path.GetFullPath(path).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            try
            {
                if (Directory.ResolveLinkTarget(current, true) is { } target) current = target.FullName;
            }
            catch (IOException)
            {
            }
        }

        return current;
    }
}
