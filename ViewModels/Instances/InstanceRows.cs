using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;

namespace KMRLauncherMvvm.ViewModels.Instances;

public class InstanceListItemViewModel(Instance instance)
{
    public Instance Instance { get; } = instance;
    public string Name => Instance.Name;
    public string Version => Instance.Version;
    public bool IsPrimary => Instance.IsPrimary;
    public string ModsText => $"{Instance.Mods.Count} mods";
    public string LastPlayedText => InstanceTexts.LastPlayed(Instance);
    public bool IsMissing => Instance.IsMissing;
}

public partial class InstalledModRowViewModel : ObservableObject
{
    public ModVersion Version { get; }
    public string Name { get; }
    public string Reason { get; }
    public bool IsDependency { get; }
    public ModVersion? NextVersion { get; }
    public bool HasUpdate => NextVersion is not null;
    public ModVersion? Replacement { get; }
    public bool HasReplacement => Replacement is not null;
    public bool HasUpdateOrReplacement => HasUpdate || HasReplacement;

    public string ReplacementTip => Replacement is null
        ? ""
        : $"Replaced by {Replacement.Identifier} {Replacement.Version}. Replacing installs it and removes {Version.Identifier}.";

    public string ReplaceHeader => Replacement is null ? "" : $"Replace with {Replacement.Identifier}";
    public string NextText { get; }
    public bool IsNotListed { get; }
    public string NotListedText { get; }

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string _sizeText = "";

    public event Action? SelectionChanged;

    public InstalledModRowViewModel(Instance instance, ModCheck check)
    {
        Replacement = check.Replacement;
        Version = check.Installed;
        Name = check.Mod?.Name ?? Version.Identifier;
        Reason = InstalledMods.ReasonText(instance, Version);
        IsDependency = !InstalledMods.IsUserRequested(instance, Version.Identifier);
        NextVersion = check.Update;
        NextText = NextVersion is null ? "" : InstalledMods.ShortNextVersion(Version.Version, NextVersion.Version);
        IsNotListed = check.IsNotListed;
        NotListedText = $"Not listed for {instance.Version}";
    }

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke();
}

public static class InstanceTexts
{
    public static string LastPlayed(Instance instance)
    {
        if (instance.PlayTime <= 0 || instance.LastPlayed == default) return "Never";

        var ago = DateTime.Now - instance.LastPlayed;
        if (ago.TotalMinutes < 1) return "Just now";
        if (ago.TotalHours < 1) return $"{(int)ago.TotalMinutes} min ago";
        if (instance.LastPlayed.Date == DateTime.Today) return $"{(int)ago.TotalHours} h ago";
        if (instance.LastPlayed.Date == DateTime.Today.AddDays(-1)) return "Yesterday";
        if (ago.TotalDays < 7) return $"{(int)Math.Ceiling(ago.TotalDays)} days ago";
        return instance.LastPlayed.ToString("d MMM", CultureInfo.InvariantCulture);
    }

    public static string LastPlayedDetail(Instance instance)
    {
        if (instance.PlayTime <= 0 || instance.LastPlayed == default) return "Not played yet";

        return DayAndTime(instance.LastPlayed);
    }

    public static string DayAndTime(DateTime time)
    {
        var day = time.Date == DateTime.Today ? "Today"
            : time.Date == DateTime.Today.AddDays(-1) ? "Yesterday"
            : time.ToString("d MMM", CultureInfo.InvariantCulture);
        return $"{day}, {time:HH:mm}";
    }

    public static string PlayTime(Instance instance)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, instance.PlayTime));
        var hours = (int)time.TotalHours;
        return hours > 0 ? $"{hours}h {time.Minutes}m" : $"{time.Minutes}m";
    }

    public static string ShortPath(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return !string.IsNullOrEmpty(home) && path.StartsWith(home) ? "~" + path[home.Length..] : path;
    }

    public static string Compatible(Instance instance)
    {
        var summary = KspVersions.DescribeCompatible(instance);
        var separator = summary.IndexOf(" · ", StringComparison.Ordinal);
        return separator < 0 ? $"Compatible: {instance.Version} only" : $"Compatible: {summary[(separator + 3)..]}";
    }

    public static string Runner(Instance instance) => instance.Runner == Models.Runner.Proton
        ? $"Proton · {ProtonBuilds.ShortName(instance.ProtonVersion)}"
        : "Wine";
}
public sealed class InstanceSummary(Instance instance)
{
    public string Name { get; } = instance.Name;
    public bool IsPrimary { get; } = instance.IsPrimary;
    public string KspText { get; } = $"KSP {instance.Version}";
    public string CompatibleText { get; } = InstanceTexts.Compatible(instance);
    public string RunnerText { get; } = InstanceTexts.Runner(instance);
    public string PathText { get; } = InstanceTexts.ShortPath(instance.RootPath);
    public string PlayTime { get; } = InstanceTexts.PlayTime(instance);
    public string LastPlayed { get; } = InstanceTexts.LastPlayed(instance);
    public string LastPlayedDetail { get; } = InstanceTexts.LastPlayedDetail(instance);
}
