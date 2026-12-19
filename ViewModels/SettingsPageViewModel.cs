using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KMRLauncherMvvm.Data;
using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;
using KMRLauncherMvvm.Services.Api;
using KMRLauncherMvvm.ViewModels.Instances;
using KMRLauncherMvvm.ViewModels.Settings;

namespace KMRLauncherMvvm.ViewModels;

public enum SettingsSection
{
    Launching
}

public partial class SettingsPageViewModel : PageViewModel, INavigationTarget
{

    private readonly ZipService _zipService;
    private readonly IModApiService _api;
    private readonly SyncStatusService _syncStatus;
    private readonly DownloadCache _cache;
    private readonly StatusBarViewModel _statusBar;
    private readonly InstanceService _instances;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoZips))]
    private IReadOnlyList<KspZipRow> _kspZips = [];

    [ObservableProperty] private string? _addZipError;
    [ObservableProperty] private string _parallelDownloads = "";

    [ObservableProperty] private string _lastFetchText = "never";
    [ObservableProperty] private string _repoStateText = "Not fetched yet";
    [ObservableProperty] private string _repoStateHint = "";
    [ObservableProperty] private bool _isUpToDate;
    [ObservableProperty] private bool _isFetchFailed;
    [ObservableProperty] private string? _fetchError;
    [ObservableProperty] private string? _openError;
    [ObservableProperty] private bool _fetchOnStartup;

    [ObservableProperty] private string _inUseText = "–";
    [ObservableProperty] private string _unusedText = "–";
    [ObservableProperty] private string _archivesText = "";
    [ObservableProperty] private GridLength _inUseWidth = new(0, GridUnitType.Star);
    [ObservableProperty] private GridLength _unusedWidth = new(0, GridUnitType.Star);
    [ObservableProperty] private string _removeUnusedText = "";
    [ObservableProperty] private string _clearAllText = "";
    [ObservableProperty] private string? _cacheError;

    [ObservableProperty] private string _wineDebugText = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DefaultIsWine))] private bool _defaultIsProton;
    [ObservableProperty] private ProtonBuild? _defaultProton;
    [ObservableProperty] private string _defaultProtonText = "";
    [ObservableProperty] private IReadOnlyList<ProtonBuild> _protonChoices = [];
    [ObservableProperty] private IReadOnlyList<ProtonFolderRow> _protonFolders = [];
    [ObservableProperty] private string _protonFoundText = "";
    [ObservableProperty] private string? _protonFolderError;
    [ObservableProperty] private string _accentName = "";

    [ObservableProperty] private string? _aboutError;

    public string VersionText => AppInfo.VersionText;
    public string SourceText => AppInfo.SourceUrl.Replace("https://", "");
    public string DataFolderText => InstanceTexts.ShortPath(AppInfo.DataFolder);

    public IReadOnlyList<AccentSwatch> AccentSwatches { get; } =
        [.. ThemeService.AccentChoices.Select(c => new AccentSwatch(c.Name, c.Hex))];

    public string WinePathText { get; } = WineLauncher.FindOnPath("wine") ?? "not found";
    public bool WineFound => WinePathText != "not found";
    public string UmuPathText { get; } = WineLauncher.FindOnPath("umu-run") ?? "not found";
    public bool UmuFound => UmuPathText != "not found";
    public bool DefaultIsWine => !DefaultIsProton;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(RemoveUnusedCommand))]
    private bool _hasUnused;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ClearCacheCommand))]
    private bool _hasArchives;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(FetchNowCommand))]
    private bool _isFetching;

    public bool HasNoZips => KspZips.Count == 0;
    public string RepoUrlText => GitHelper.CkanMetaUrl.Replace("https://", "");
    public string BranchText => GitHelper.CkanMetaBranch;
    public string LocalCopyText => InstanceTexts.ShortPath(GitHelper.DefaultCkanMetaFolder);
    public string CacheFolderText => InstanceTexts.ShortPath(_cache.Folder);

    public SettingsPageViewModel(ZipService zipService, IModApiService api, SyncStatusService syncStatus,
        DownloadCache cache, StatusBarViewModel statusBar, InstanceService instances)
    {
        PageName = ApplicationPageNames.Settings;
        _instances = instances;
        _zipService = zipService;
        _api = api;
        _syncStatus = syncStatus;
        _cache = cache;
        _statusBar = statusBar;
        _ = MeasureCacheAsync();
        cache.Changed += () => Dispatcher.UIThread.Post(() => _ = MeasureCacheAsync());
        _syncStatus.Changed += OnSyncChanged;

        LoadZips();
        LoadRepoState();
        var settings = instances.Settings;
        ParallelDownloads = settings.MaxParallelDownloads.ToString(CultureInfo.InvariantCulture);
        FetchOnStartup = settings.FetchOnStartup;
        WineDebugText = DescribeWineDebug(settings.WineDebug);
        KeepLogsText = DescribeKeepLogs(settings.KeepLogs);
        _defaultIsProton = settings.DefaultRunner == Runner.Proton;
        LoadProtonBuilds();
        ShowAccent(settings.AccentColor);
    }

    private void OnSyncChanged() => Dispatcher.UIThread.Post(LoadRepoState);

    public void AddKspZip(string path)
    {
        (var zip, AddZipError) = _zipService.AddToSettings(_instances.Settings, path);
        if (zip is not null) _instances.Save();
        LoadZips();
    }

    [RelayCommand]
    private void RemoveKspZip(KspZipRow row)
    {
        AddZipError = null;
        _instances.Settings.KspZips.Remove(row.Zip);
        _instances.Save();
        LoadZips();
    }

    private bool CanFetchNow() => !IsFetching;

    [RelayCommand(CanExecute = nameof(CanFetchNow))]
    private async Task FetchNow()
    {
        try
        {
            await Task.Run(() => _api.GetAllModsAsync(null, true));
        }
        catch (Exception)
        {
        }
    }

    [RelayCommand]
    private void OpenLocalCopy()
    {
        try
        {
            Helpers.Open(GitHelper.DefaultCkanMetaFolder);
        }
        catch (Exception e)
        {
            OpenError = $"Couldn't open the folder: {e.Message}";
        }
    }

    [RelayCommand]
    private void OpenCacheFolder()
    {
        try
        {
            Directory.CreateDirectory(_cache.Folder);
            Helpers.Open(_cache.Folder);
        }
        catch (Exception e)
        {
            CacheError = $"Couldn't open the folder: {e.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(HasUnused))]
    private async Task RemoveUnused()
    {
        var instances = _instances.Instances.ToList();
        await Cleanup(() => _cache.RemoveUnused(instances));
    }

    [RelayCommand(CanExecute = nameof(HasArchives))]
    private async Task ClearCache()
    {
        await Cleanup(_cache.ClearAll);
    }

    private async Task Cleanup(Func<CacheCleanup> cleanup)
    {
        CacheError = null;
        var result = await Task.Run(cleanup);
        if (result.Failed > 0)
            CacheError = $"{result.Failed} {Plural(result.Failed, "archive")} couldn't be deleted.";

        await MeasureCacheAsync();
        await _statusBar.RefreshAsync();
    }

    private async Task MeasureCacheAsync()
    {
        var instances = _instances.Instances.ToList();
        var usage = await Task.Run(() => _cache.Measure(instances));

        InUseText = InstalledMods.FormatSize(usage.InUseBytes);
        UnusedText = InstalledMods.FormatSize(usage.UnusedBytes);
        ArchivesText = $"{usage.ArchiveCount:N0} {Plural(usage.ArchiveCount, "archive")}";
        InUseWidth = new GridLength(usage.InUseBytes, GridUnitType.Star);
        UnusedWidth = new GridLength(usage.UnusedBytes, GridUnitType.Star);
        HasUnused = usage.UnusedCount > 0;
        HasArchives = usage.ArchiveCount > 0;
        RemoveUnusedText = $"Deletes {usage.UnusedCount:N0} {Plural(usage.UnusedCount, "archive")} " +
                           $"({UnusedText}) that no instance has installed. They're downloaded again if an " +
                           "install needs them.";
        ClearAllText = $"Deletes all {usage.ArchiveCount:N0} {Plural(usage.ArchiveCount, "archive")} " +
                       $"({InstalledMods.FormatSize(usage.InUseBytes + usage.UnusedBytes)}). Installed mods stay; " +
                       "they're downloaded again when you update or reinstall them.";
    }

    [ObservableProperty] private string _keepLogsText = "";

    public event Action<SettingsSection>? SectionRequested;

    public void OnNavigatedTo(object? parameter)
    {
        if (parameter is SettingsSection section) SectionRequested?.Invoke(section);
    }

    [RelayCommand]
    private void SetKeepLogs(string value)
    {
        var keep = int.Parse(value, CultureInfo.InvariantCulture);
        var settings = _instances.Settings;
        KeepLogsText = DescribeKeepLogs(keep);
        if (settings.KeepLogs == keep) return;

        settings.KeepLogs = keep;
        _instances.Save();
    }

    public static string DescribeKeepLogs(int keep) => keep <= 0 ? "All launches" : $"Last {keep} launches";

    [RelayCommand]
    private void SetWineDebug(WineDebugLevel level)
    {
        var settings = _instances.Settings;
        WineDebugText = DescribeWineDebug(level);
        if (settings.WineDebug == level) return;

        settings.WineDebug = level;
        _instances.Save();
    }

    private void LoadProtonBuilds()
    {
        var settings = _instances.Settings;
        ProtonChoices = ProtonBuilds.Choices(settings.ProtonFolders);
        var installed = ProtonChoices.Count(c => !ProtonBuilds.IsLatest(c.Value));
        ProtonFoundText = installed == 1 ? "1 installed build found" : $"{installed} installed builds found";
        ProtonFolders = [.. settings.ProtonFolders.Select(f => new ProtonFolderRow(f))];
        DefaultProton = ProtonChoices.FirstOrDefault(c => c.Value == settings.DefaultProton);
        DefaultProtonText = DefaultProton?.Name ?? $"{ProtonBuilds.ShortName(settings.DefaultProton)} (missing)";
    }

    public void AddProtonFolder(string path)
    {
        ProtonFolderError = null;
        var folder = path.TrimEnd('/');
        var settings = _instances.Settings;
        if (settings.ProtonFolders.Any(f => WinePrefixes.SamePath(f, folder))) return;
        if (ProtonBuilds.CountIn(folder) == 0)
        {
            ProtonFolderError = $"No Proton build in {InstanceTexts.ShortPath(folder)}. Pick a Proton folder " +
                                "(it has a file named proton) or a folder that holds them.";
            return;
        }

        settings.ProtonFolders.Add(folder);
        _instances.Save();
        LoadProtonBuilds();
    }

    [RelayCommand]
    private void RemoveProtonFolder(ProtonFolderRow row)
    {
        ProtonFolderError = null;
        _instances.Settings.ProtonFolders.RemoveAll(f => f == row.Path);
        _instances.Save();
        LoadProtonBuilds();
    }

    partial void OnDefaultIsProtonChanged(bool value)
    {
        var runner = value ? Runner.Proton : Runner.Wine;
        if (_instances.Settings.DefaultRunner == runner) return;

        _instances.Settings.DefaultRunner = runner;
        _instances.Save();
    }

    partial void OnDefaultProtonChanged(ProtonBuild? value)
    {
        if (value is null) return;
        DefaultProtonText = value.Name;
        if (_instances.Settings.DefaultProton == value.Value) return;

        _instances.Settings.DefaultProton = value.Value;
        _instances.Save();
    }

    [RelayCommand]
    private void PickAccent(AccentSwatch swatch)
    {
        var settings = _instances.Settings;
        ShowAccent(swatch.Hex);
        if (string.Equals(settings.AccentColor, swatch.Hex, StringComparison.OrdinalIgnoreCase)) return;

        settings.AccentColor = swatch.Hex;
        ThemeService.ApplyAccent(swatch.Hex);
        _instances.Save();
    }

    private void ShowAccent(string hex)
    {
        var current = AccentSwatches.FirstOrDefault(s => string.Equals(s.Hex, hex, StringComparison.OrdinalIgnoreCase));
        foreach (var swatch in AccentSwatches) swatch.IsSelected = swatch == current;
        AccentName = current?.Name ?? hex;
    }

    [RelayCommand]
    private void OpenSource() => OpenForAbout(AppInfo.SourceUrl, "the link");

    [RelayCommand]
    private void OpenDataFolder() => OpenForAbout(AppInfo.DataFolder, "the folder");

    private void OpenForAbout(string target, string what)
    {
        AboutError = null;
        try
        {
            Helpers.Open(target);
        }
        catch (Exception e)
        {
            AboutError = $"Couldn't open {what}: {e.Message}";
        }
    }

    public static string DescribeWineDebug(WineDebugLevel level) => level switch
    {
        WineDebugLevel.Off => "Off",
        WineDebugLevel.ErrorsOnly => "Errors only",
        _ => "Errors and fixmes"
    };

    private static string Plural(int count, string word) => count == 1 ? word : word + "s";

    partial void OnFetchOnStartupChanged(bool value)
    {
        var settings = _instances.Settings;
        if (settings.FetchOnStartup == value) return;

        settings.FetchOnStartup = value;
        _instances.Save();
    }

    partial void OnParallelDownloadsChanged(string value)
    {
        var settings = _instances.Settings;

        var downloads = int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? Math.Clamp(number, 1, AppSettings.MaxAllowedParallelDownloads)
            : settings.MaxParallelDownloads;

        if (downloads != settings.MaxParallelDownloads)
        {
            settings.MaxParallelDownloads = downloads;
            _instances.Save();
        }

        var text = downloads.ToString(CultureInfo.InvariantCulture);
        if (value != text) ParallelDownloads = text;
    }

    private void LoadRepoState()
    {
        var status = _syncStatus.Status;
        var commit = status.LastCommit ?? GitHelper.ReadHeadSha(GitHelper.DefaultCkanMetaFolder);
        var shortCommit = commit is { Length: >= 7 } ? commit[..7] : null;
        LastFetchText = (status.LastFetch, shortCommit) switch
        {
            ({ } time, { } sha) => $"{SyncStatusService.TimeAgo(time, DateTimeOffset.Now)} · {sha}",
            ({ } time, null) => SyncStatusService.TimeAgo(time, DateTimeOffset.Now),
            (null, { } sha) => $"– · {sha}",
            _ => "never"
        };

        IsFetching = _syncStatus.IsFetching;
        IsFetchFailed = !IsFetching && status.LastAttemptFailed;
        IsUpToDate = !IsFetching && !IsFetchFailed && status.LastFetch is not null;
        (RepoStateText, RepoStateHint) = (IsFetching, IsFetchFailed, IsUpToDate) switch
        {
            (true, _, _) => ("Fetching…", "Fetching CKAN-meta"),
            (_, true, _) => ("Last fetch failed", status.LastError ?? ""),
            (_, _, true) => ("Up to date", $"As of the last fetch, {status.LastFetch!.Value.LocalDateTime:yyyy-MM-dd HH:mm}"),
            _ => ("Not fetched yet", "CKAN-meta hasn't been fetched yet")
        };
        FetchError = IsFetchFailed ? $"Last fetch failed: {status.LastError}" : null;
    }

    private void LoadZips()
    {
        KspZips =
        [
            .. _instances.Settings.KspZips
                .OrderByDescending(z => z.Version, Comparer<string>.Create(CkanVersion.Compare))
                .ThenBy(z => z.Path, StringComparer.Ordinal)
                .Select(z => new KspZipRow(z))
        ];
    }
}
