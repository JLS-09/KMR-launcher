using System;
using KMRLauncherMvvm.Services;

namespace KMRLauncherMvvm.ViewModels;

public record OfflineNoteText(string Start, string When = "", string Middle = "", string Commit = "", string End = "")
{
    public string Full => Start + When + Middle + Commit + End;
}

public static class OfflineTexts
{
    public const string CantInstall = "Mods that aren't downloaded yet can't be installed until you're back online.";

    public static OfflineNoteText ListFrom(string lead, DateTimeOffset? lastFetch, string? commit, DateTimeOffset now)
    {
        var (start, when) = lastFetch is { } time
            ? ($"{lead} the list from ", SyncStatusService.When(time, now))
            : ($"{lead} the cached list", "");
        return commit is { Length: >= 7 }
            ? new OfflineNoteText(start, when, " (", commit[..7], $"). {CantInstall}")
            : new OfflineNoteText(start, when, End: $". {CantInstall}");
    }
}
