using System;
using System.Diagnostics;
using System.IO;
using KMRLauncherMvvm.Models;

namespace KMRLauncherMvvm.Services;

public static class WineLauncher
{
    private const UnixFileMode Executable =
        UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    private static string WinePath => FindOnPath("wine") ?? "/usr/bin/wine";
    private static string WineServerPath => FindOnPath("wineserver") ?? "/usr/bin/wineserver";

    public static string? FindOnPath(string name, string? path = null)
    {
        var folders = (path ?? Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(':', StringSplitOptions.RemoveEmptyEntries);
        foreach (var folder in folders)
        {
            var candidate = Path.Combine(folder, name);
            if (!File.Exists(candidate)) continue;
            if (OperatingSystem.IsWindows() || (File.GetUnixFileMode(candidate) & Executable) != 0) return candidate;
        }

        return null;
    }

    public static string? DebugValue(WineDebugLevel level) => level switch
    {
        WineDebugLevel.Off => "-all",
        WineDebugLevel.ErrorsOnly => "-all,err+all",
        _ => null
    };

    public const string GameId = "umu-220200";

    public static Process Launch(string prefixDir, string exePath,
        string[]? gameArgs = null, WineDebugLevel debug = WineDebugLevel.Off)
    {
        var psi = StartInfo(WinePath, prefixDir, exePath, gameArgs, debug);
        psi.Environment["WINEARCH"] = "win64";
        return Process.Start(psi)!;
    }

    public static Process LaunchProton(string prefixDir, string exePath, string protonVersion,
        string[]? gameArgs = null, WineDebugLevel debug = WineDebugLevel.Off)
    {
        var umuRun = FindOnPath("umu-run")
                     ?? throw new InvalidOperationException(
                         "umu-run wasn't found on your PATH. Install umu-launcher to run with Proton.");
        if (ProtonBuilds.IsMissing(protonVersion))
            throw new InvalidOperationException(
                $"the Proton build in {protonVersion} isn't there anymore. Pick another one in the instance's settings.");

        var psi = StartInfo(umuRun, prefixDir, exePath, gameArgs, debug);
        psi.Environment["GAMEID"] = GameId;
        if (ProtonBuilds.ProtonPath(protonVersion) is { } protonPath) psi.Environment["PROTONPATH"] = protonPath;
        else psi.Environment.Remove("PROTONPATH");
        return Process.Start(psi)!;
    }

    private static ProcessStartInfo StartInfo(string fileName, string prefixDir, string exePath,
        string[]? gameArgs, WineDebugLevel debug)
    {
        Directory.CreateDirectory(prefixDir);

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(exePath)!,
            Environment = { ["WINEPREFIX"] = prefixDir }
        };

        if (DebugValue(debug) is { } value) psi.Environment["WINEDEBUG"] = value;
        else psi.Environment.Remove("WINEDEBUG");

        psi.ArgumentList.Add(exePath);
        foreach (var arg in gameArgs ?? []) psi.ArgumentList.Add(arg);

        return psi;
    }

    public static void Stop(Process process, string prefixDir, string? wineServer = null)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }

        wineServer ??= WineServerPath;
        if (!File.Exists(wineServer) || !Directory.Exists(prefixDir)) return;

        var psi = new ProcessStartInfo { FileName = wineServer, UseShellExecute = false };
        psi.ArgumentList.Add("-k");
        psi.Environment["WINEPREFIX"] = prefixDir;
        Process.Start(psi)?.WaitForExit(5000);
    }
}