using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;
using KMRLauncherMvvm.Services.Api;

namespace KMRLauncherMvvm.ViewModels.Startup;

public partial class StartupViewModel : ViewModelBase
{
    private const double SettingsEnd = 0.05;
    private const double FetchEnd = 0.55;
    private const double ReadEnd = 0.9;

    private readonly InstanceService _instances;
    private readonly IModApiService _api;
    private readonly ModListService _modList;
    private readonly HomeDataService _homeData;
    private readonly SyncStatusService _sync;
    private CancellationTokenSource _skip = new();
    private TaskCompletionSource<bool>? _choice;
    private long _receivedBytes;
    private bool _loaded;

    public StartupStepViewModel Settings { get; } = new("Settings and instances loaded");
    public StartupStepViewModel Fetch { get; } = new("Fetching CKAN-meta");
    public StartupStepViewModel Read { get; } = new("Reading the mod list");
    public StartupStepViewModel Check { get; } = new("Checking your instances for updates");
    public IReadOnlyList<StartupStepViewModel> Steps => [Settings, Fetch, Read, Check];

    [ObservableProperty] private double _progress;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SkipCommand))]
    private bool _canSkip;

    [ObservableProperty] private bool _isAskingOffline;
    [ObservableProperty] private OfflineNoteText _offlineNote = new("");

    public string VersionText => AppInfo.VersionText;

    public string SourceText { get; } =
        $"{GitHelper.CkanMetaUrl.Replace("https://", "").Replace(".git", "")} · {GitHelper.CkanMetaBranch}";

    public StartupViewModel(InstanceService instances, IModApiService api, ModListService modList,
        HomeDataService homeData, SyncStatusService sync)
    {
        _instances = instances;
        _api = api;
        _modList = modList;
        _homeData = homeData;
        _sync = sync;
    }

    public async Task RunAsync()
    {
        var count = _instances.Instances.Count;
        Settings.Finish(count == 1 ? "1 instance" : $"{count} instances");
        Progress = SettingsEnd;

        var cacheOnly = !_instances.Settings.FetchOnStartup && _api.HasCache;
        if (cacheOnly)
        {
            Fetch.Finish("Skipped", StartupStepState.Skipped);
            Progress = FetchEnd;
        }
        else
        {
            Fetch.Start();
            CanSkip = _api.HasCache;
        }

        await LoadModsAsync(cacheOnly);
        _loaded = true;
        CanSkip = false;
        FinishFetch();

        var mods = _modList.Mods;
        if (mods is null)
        {
            Read.Finish("No mod list yet", StartupStepState.Failed);
            Check.Finish("Skipped", StartupStepState.Skipped);
            Progress = 1;
            return;
        }

        Read.Finish($"{mods.Count.ToString("N0", CultureInfo.InvariantCulture)} mods");
        Progress = ReadEnd;

        Check.Start();
        var data = await Task.Run(_homeData.Recheck);
        var updates = data.Instances.Sum(i => i.Updates.Count + i.Replacements.Count);
        Check.Finish(updates switch
        {
            0 => "No updates",
            1 => "1 update",
            _ => $"{updates} updates"
        });
        Progress = 1;
    }

    private async Task LoadModsAsync(bool cacheOnly)
    {
        var progress = new Progress<ModFetchProgress>(OnProgress);
        if (cacheOnly)
        {
            await TryLoadCacheAsync(progress);
            return;
        }

        while (true)
        {
            try
            {
                var token = _skip.Token;
                await Task.Run(() => _api.GetAllModsAsync(progress, false, false, token));
                return;
            }
            catch (Exception e)
            {
                CanSkip = false;
                if (!await AskOfflineAsync(e.Message)) break;
            }

            _skip = new CancellationTokenSource();
            Fetch.Start();
            CanSkip = _api.HasCache;
            Progress = SettingsEnd;
        }

        _sync.SetOffline(true);
        if (!_api.HasCache) return;

        Read.Start();
        await TryLoadCacheAsync(progress);
    }

    private async Task TryLoadCacheAsync(IProgress<ModFetchProgress> progress)
    {
        try
        {
            await Task.Run(() => _api.GetAllModsAsync(progress, false, true));
        }
        catch (Exception)
        {
        }
    }

    private Task<bool> AskOfflineAsync(string error)
    {
        Fetch.Warn($"Couldn't reach {new Uri(GitHelper.CkanMetaUrl).Host}", SyncStatusService.ShortReason(error));
        OfflineNote = NoteFor(_api.HasCache, _sync.Status.LastFetch,
            GitHelper.ReadHeadSha(GitHelper.DefaultCkanMetaFolder) ?? _sync.Status.LastCommit, DateTimeOffset.Now);
        _choice = new TaskCompletionSource<bool>();
        IsAskingOffline = true;
        return _choice.Task;
    }

    public static OfflineNoteText NoteFor(bool hasCache, DateTimeOffset? lastFetch, string? commit,
        DateTimeOffset now)
    {
        const string offlineEnd = "Mods that aren't downloaded yet can't be installed until you're back online.";
        if (!hasCache)
            return new OfflineNoteText("The mod list hasn't been downloaded yet, so there are no mods to show " +
                                       "or install until you're back online.");

        var (start, when) = lastFetch is { } time
            ? ("You can continue with the list from ", SyncStatusService.When(time, now))
            : ("You can continue with the cached list", "");
        return commit is { Length: >= 7 }
            ? new OfflineNoteText(start, when, " (", commit[..7], $"). {offlineEnd}")
            : new OfflineNoteText(start, when, End: $". {offlineEnd}");
    }

    [RelayCommand]
    private void Retry() => Choose(true);

    [RelayCommand]
    private void ContinueOffline() => Choose(false);

    private void Choose(bool retry)
    {
        if (_choice is not { } choice) return;

        _choice = null;
        IsAskingOffline = false;
        choice.TrySetResult(retry);
    }

    private bool CanSkipFetch() => CanSkip;

    [RelayCommand(CanExecute = nameof(CanSkipFetch))]
    private void Skip()
    {
        _skip.Cancel();
        CanSkip = false;
        if (Fetch.IsCurrent) Fetch.Detail = "Skipping…";
    }

    private void FinishFetch()
    {
        if (!Fetch.IsCurrent) return;

        if (_skip.IsCancellationRequested) Fetch.Finish("Skipped", StartupStepState.Skipped);
        else Fetch.Finish(_receivedBytes > 0 ? InstalledMods.FormatSize(_receivedBytes) : "Up to date");
    }

    private void OnProgress(ModFetchProgress p)
    {
        if (_loaded) return;

        var fraction = p.TotalMods > 0 ? Math.Clamp((double)p.ModsReceived / p.TotalMods, 0, 1) : 0;
        var percent = (int)(fraction * 100);

        if (p.Phase != FetchPhase.Reading)
        {
            if (!Fetch.IsCurrent || _skip.IsCancellationRequested) return;

            _receivedBytes = Math.Max(_receivedBytes, p.ReceivedBytes);
            var (start, end, detail) = p.Phase switch
            {
                FetchPhase.Receiving => (0.0, 0.7, $"{InstalledMods.FormatSize(_receivedBytes)} · {percent}%"),
                FetchPhase.Indexing => (0.7, 0.9, $"Indexing · {percent}%"),
                _ => (0.9, 1.0, $"Checking out · {percent}%")
            };
            Fetch.Detail = detail;
            Progress = SettingsEnd + (FetchEnd - SettingsEnd) * (start + (end - start) * fraction);
            return;
        }

        FinishFetch();
        if (Read.IsPending) Read.Start();
        if (!Read.IsCurrent) return;

        Read.Detail = p.IsCache
            ? "From cache"
            : $"{p.ModsReceived.ToString("N0", CultureInfo.InvariantCulture)} / {p.TotalMods.ToString("N0", CultureInfo.InvariantCulture)} files";
        Progress = FetchEnd + (ReadEnd - FetchEnd) * (p.IsCache ? 0 : fraction);
    }
}

public record OfflineNoteText(string Start, string When = "", string Middle = "", string Commit = "", string End = "")
{
    public string Full => Start + When + Middle + Commit + End;
}
