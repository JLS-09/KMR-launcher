using System;

namespace KMRLauncherMvvm.Services;

public static class UmuStatus
{
    public const string StartingKsp = "Starting KSP";
    public const string StartingUmu = "Starting umu-run";

    public static string? Error(string line) => After(line, "ERROR: ")?.Trim();

    public static string? Step(string line)
    {
        if (After(line, "INFO: ") is not { } message) return null;
        message = message.Trim();

        if (message.StartsWith("Setting up Unified Launcher", StringComparison.Ordinal))
            return "Setting up umu-launcher (first launch)";
        if (message.StartsWith("Downloading ", StringComparison.Ordinal))
        {
            var file = FileName(message["Downloading ".Length..]);
            return file.EndsWith(".sha512sum", StringComparison.Ordinal) ? null : $"Downloading {Pretty(file)}";
        }
        if (message.StartsWith("Found '", StringComparison.Ordinal))
            return $"Resuming the download of {Pretty(message[7..].Split('\'')[0])}";
        if (message.StartsWith("Connection broken", StringComparison.Ordinal))
            return "Connection lost, resuming the download";
        if (message.StartsWith("Verifying integrity of ", StringComparison.Ordinal))
            return $"Checking {Pretty(FileName(message["Verifying integrity of ".Length..]))}";
        if (message.StartsWith("Extracting ", StringComparison.Ordinal))
            return $"Unpacking {Pretty(FileName(message["Extracting ".Length..]))}";
        if (message.StartsWith("Updating ", StringComparison.Ordinal))
            return $"Updating {Pretty(message["Updating ".Length..].Split(' ')[0])}";
        if (message.StartsWith("Restoring Runtime Platform", StringComparison.Ordinal))
            return "Repairing the Steam Runtime";
        if (message.Contains("applying partial update", StringComparison.Ordinal))
            return "Updating Proton";
        if (message.EndsWith(" is up to date", StringComparison.Ordinal) ||
            message.StartsWith("Using ", StringComparison.Ordinal) ||
            message.EndsWith("mtree is OK", StringComparison.Ordinal) ||
            message.Contains(" -> ", StringComparison.Ordinal))
            return StartingKsp;

        return null;
    }

    private static string? After(string line, string marker)
    {
        var index = line.IndexOf(marker, StringComparison.Ordinal);
        return index < 0 ? null : line[(index + marker.Length)..];
    }

    private static string FileName(string text)
    {
        var end = text.Length;
        foreach (var stop in new[] { "...", " (" })
        {
            var index = text.IndexOf(stop, StringComparison.Ordinal);
            if (index >= 0 && index < end) end = index;
        }

        var name = text[..end].Trim().Trim('\'');
        return name[(name.LastIndexOf('/') + 1)..];
    }

    private static string Pretty(string file)
    {
        foreach (var extension in new[] { ".tar.gz", ".tar.xz", ".tar.zst", ".tar" })
            if (file.EndsWith(extension, StringComparison.Ordinal))
                file = file[..^extension.Length];

        return file.StartsWith("SteamLinuxRuntime", StringComparison.Ordinal) ? "the Steam Runtime" : file;
    }
}
