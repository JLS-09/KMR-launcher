using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KMRLauncherMvvm.Services;

public record ProtonBuild(string Value, string Name, string Detail);

public static class ProtonBuilds
{
    public const string GeLatest = "GE-Proton";
    public const string UmuLatest = "UMU-Proton";

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static readonly string UmuFolder = Path.Combine(Home, ".local", "share", "Steam", "compatibilitytools.d");

    public static readonly string[] Folders =
    [
        UmuFolder,
        Path.Combine(Home, ".steam", "root", "compatibilitytools.d"),
        "/usr/share/steam/compatibilitytools.d"
    ];

    public static List<ProtonBuild> Choices(IEnumerable<string>? folders = null) =>
    [
        new(GeLatest, Describe(GeLatest), "downloaded and kept up to date by umu-run"),
        new(UmuLatest, Describe(UmuLatest), "umu-run's default, downloaded by umu-run"),
        .. Installed(folders ?? Folders)
    ];

    public static List<ProtonBuild> Installed(IEnumerable<string> folders)
    {
        var seen = new HashSet<string>();
        var builds = new List<ProtonBuild>();

        foreach (var folder in folders.Where(Directory.Exists))
        foreach (var dir in Directory.GetDirectories(folder))
        {
            if (!IsBuild(dir)) continue;
            var real = RealPath(dir);
            if (!seen.Add(real)) continue;
            builds.Add(new ProtonBuild(dir, Path.GetFileName(dir), Shorten(folder)));
        }

        return builds.OrderByDescending(b => b.Name, Comparer<string>.Create(CkanVersion.Compare)).ToList();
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

        var path = Path.Combine(build, "files", "bin", "wineserver");
        return File.Exists(path) ? path : null;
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
