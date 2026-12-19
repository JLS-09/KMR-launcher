using System;
using System.IO;
using System.Linq;

namespace KMRLauncherMvvm.Services;

public static class KspProcess
{
    public const string ExeName = "KSP_x64.exe";

    public static bool IsRunning(string procRoot = "/proc")
    {
        if (!Directory.Exists(procRoot)) return false;

        foreach (var dir in Directory.EnumerateDirectories(procRoot))
        {
            if (!Path.GetFileName(dir).All(char.IsAsciiDigit)) continue;
            try
            {
                var commandLine = File.ReadAllText(Path.Combine(dir, "cmdline"));
                if (IsKsp(commandLine.Split('\0')[0])) return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return false;
    }

    public static bool IsKsp(string program) =>
        program.Contains('\\') && program.EndsWith(ExeName, StringComparison.OrdinalIgnoreCase);
}
