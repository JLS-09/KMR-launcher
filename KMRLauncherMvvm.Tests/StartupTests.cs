using System.Collections.ObjectModel;
using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;
using KMRLauncherMvvm.Services.Api;
using KMRLauncherMvvm.ViewModels.Home;
using KMRLauncherMvvm.ViewModels.Startup;
using static KMRLauncherMvvm.Tests.TestData;

namespace KMRLauncherMvvm.Tests;

public class StartupTests : TempFolderTest
{
    private sealed class FakeApi(ModListService modList, Mod[] mods) : IModApiService
    {
        public bool HasCache { get; set; } = true;
        public bool FailFetch { get; set; }
        public bool WaitForSkip { get; set; }
        public List<bool> Calls { get; } = [];

        public async Task GetAllModsAsync(IProgress<ModFetchProgress>? progress, bool isRefresh,
            bool cacheOnly = false, CancellationToken cancel = default)
        {
            Calls.Add(cacheOnly);
            if (!cacheOnly && FailFetch) throw new InvalidOperationException("Couldn't reach github.com");
            if (!cacheOnly && WaitForSkip)
                while (!cancel.IsCancellationRequested) await Task.Delay(10);
            modList.Mods = new ObservableCollection<Mod>(mods);
        }
    }

    private readonly ModListService _modList = new();
    private InstanceService Instances { get; }
    private SyncStatusService Sync { get; }
    private HomeDataService HomeData { get; }
    private Dictionary<string, long> Counts { get; } = [];
    private DownloadCache Cache => new(Path.Combine(Temp, "cache"), v => Path.Combine(Temp, "cache", v.Id + ".zip"));
    private string HomeFile => Path.Combine(Temp, "home.json");

    public StartupTests()
    {
        Directory.CreateDirectory(Temp);
        Instances = new InstanceService(Path.Combine(Temp, "settings.json"));
        Sync = new SyncStatusService(Path.Combine(Temp, "sync.json"));
        HomeData = new HomeDataService(HomeFile, Instances, _modList, Sync, Cache, () => Counts);
    }

    private (StartupViewModel Startup, FakeApi Api) Startup()
    {
        var installed = Version("A", "1.0");
        var instance = Instance("1.12.5", installed, Version("B", "1.0", ksp: "1.7"));
        Instances.Instances.Add(instance);
        var api = new FakeApi(_modList, [Mod(Version("A", "1.1"), installed), Mod(Version("B", "1.0", ksp: "1.7"))]);
        return (new StartupViewModel(Instances, api, _modList, HomeData, Sync), api);
    }

    [Fact]
    public async Task All_steps_run_and_the_checks_are_saved()
    {
        var (startup, api) = Startup();

        await startup.RunAsync();

        Assert.Equal([false], api.Calls);
        Assert.Equal("1 instance", startup.Settings.Detail);
        Assert.True(startup.Fetch.IsDone);
        Assert.Equal("Up to date", startup.Fetch.Detail);
        Assert.Equal("2 mods", startup.Read.Detail);
        Assert.Equal("1 update", startup.Check.Detail);
        Assert.Equal(1, startup.Progress);

        var saved = new HomeDataService(HomeFile, Instances, _modList, Sync, Cache, () => Counts).Data.Instances.Single();
        Assert.Equal("/tmp/test", saved.Folder);
        Assert.Equal(new ModUpdateResult("A", "1.0", "1.1"), saved.Updates.Single());
        Assert.Equal(["B"], saved.NotListed);
    }

    [Fact]
    public async Task Without_fetch_on_startup_the_cached_list_is_used()
    {
        var (startup, api) = Startup();
        Instances.Settings.FetchOnStartup = false;

        await startup.RunAsync();

        Assert.Equal([true], api.Calls);
        Assert.True(startup.Fetch.IsSkipped);
        Assert.Equal("Skipped", startup.Fetch.Detail);
        Assert.True(startup.Check.IsDone);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task A_failed_fetch_asks_and_continues_offline_from_the_cache()
    {
        var (startup, api) = Startup();
        api.FailFetch = true;

        var run = startup.RunAsync();
        await WaitUntil(() => startup.IsAskingOffline);

        Assert.True(startup.Fetch.IsWarning);
        Assert.Equal("Couldn't reach github.com", startup.Fetch.Title);
        Assert.Equal("failed", startup.Fetch.Detail);
        Assert.False(startup.CanSkip);
        Assert.True(startup.Read.IsPending);
        Assert.False(Sync.IsOffline);

        startup.ContinueOfflineCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal([false, true], api.Calls);
        Assert.False(startup.IsAskingOffline);
        Assert.True(startup.Fetch.IsWarning);
        Assert.True(Sync.IsOffline);
        Assert.True(startup.Read.IsDone);
        Assert.Equal("1 update", startup.Check.Detail);
    }

    [Fact]
    public async Task Retry_fetches_again()
    {
        var (startup, api) = Startup();
        api.FailFetch = true;

        var run = startup.RunAsync();
        await WaitUntil(() => startup.IsAskingOffline);
        api.FailFetch = false;
        startup.RetryCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal([false, false], api.Calls);
        Assert.True(startup.Fetch.IsDone);
        Assert.Equal("Fetching CKAN-meta", startup.Fetch.Title);
        Assert.False(Sync.IsOffline);
        Assert.Equal("1 update", startup.Check.Detail);
    }

    [Fact]
    public async Task Without_any_mod_list_the_checks_are_skipped()
    {
        var (startup, api) = Startup();
        api.FailFetch = true;
        api.HasCache = false;

        var run = startup.RunAsync();
        await WaitUntil(() => startup.IsAskingOffline);
        Assert.StartsWith("The mod list hasn't been downloaded yet", startup.OfflineNote.Full);
        startup.ContinueOfflineCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal([false], api.Calls);
        Assert.False(startup.CanSkip);
        Assert.True(Sync.IsOffline);
        Assert.True(startup.Read.IsFailed);
        Assert.True(startup.Check.IsSkipped);
        Assert.Empty(HomeData.Data.Instances);
    }

    [Fact]
    public void The_offline_note_names_the_last_sync_and_its_commit()
    {
        var now = new DateTimeOffset(new DateTime(2026, 12, 4, 15, 0, 0, DateTimeKind.Local));

        var note = StartupViewModel.NoteFor(true, now.AddHours(-17).AddMinutes(-20), "7d01e4b0123", now);
        Assert.Equal(("yesterday 21:40", "7d01e4b"), (note.When, note.Commit));
        Assert.Equal("You can continue with the list from yesterday 21:40 (7d01e4b). Mods that aren't downloaded " +
                     "yet can't be installed until you're back online.", note.Full);

        Assert.Equal("You can continue with the cached list. Mods that aren't downloaded yet can't be installed " +
                     "until you're back online.", StartupViewModel.NoteFor(true, null, null, now).Full);
    }

    [Fact]
    public async Task Skip_stops_the_fetch()
    {
        var (startup, api) = Startup();
        api.WaitForSkip = true;

        var run = startup.RunAsync();
        Assert.True(startup.CanSkip);
        startup.SkipCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(startup.Fetch.IsSkipped);
        Assert.False(startup.CanSkip);
        Assert.True(startup.Check.IsDone);
    }

    [Fact]
    public void Checks_are_found_per_instance_by_folder()
    {
        var (_, _) = Startup();
        _modList.Mods = [Mod(Version("A", "1.1"), Version("A", "1.0"))];

        HomeData.Recheck();

        Assert.NotNull(HomeData.For(Instances.Instances.Single()));
        Assert.Null(HomeData.For(new Instance("Other", "/tmp/other", "1.12.5")));
    }

    [Fact]
    public void Changed_is_raised_even_without_a_mod_list()
    {
        var changed = 0;
        HomeData.Changed += () => changed++;

        HomeData.Recheck();

        Assert.Equal(1, changed);
        Assert.Empty(HomeData.Data.Instances);
    }

    [Fact]
    public void Unused_downloads_are_measured_and_cleaning_up_raises_changed()
    {
        var (_, _) = Startup();
        var cache = Cache;
        Directory.CreateDirectory(cache.Folder);
        File.WriteAllBytes(Path.Combine(cache.Folder, "A-1.0.zip"), new byte[10]);
        File.WriteAllBytes(Path.Combine(cache.Folder, "old.zip"), new byte[2048]);
        var changed = 0;
        cache.Changed += () => changed++;

        var data = HomeData.Recheck();
        cache.RemoveUnused(Instances.Instances);

        Assert.Equal((1, 2048L), (data.UnusedDownloads, data.UnusedDownloadBytes));
        Assert.Equal(1, changed);
        Assert.Equal(0, HomeData.Recheck().UnusedDownloads);
    }

    [Fact]
    public void The_ckan_diff_is_kept_by_rechecks_and_saved()
    {
        var (_, _) = Startup();
        HomeData.SaveCkanChanges(new CkanChanges { FromCommit = "a", ToCommit = "b", NewMods = [new("N", "N-1.0")] });

        HomeData.Recheck();
        var reloaded = new HomeDataService(HomeFile, Instances, _modList, Sync, Cache, () => Counts);

        Assert.Equal("b", HomeData.Data.CkanChanges?.ToCommit);
        Assert.Equal([new CkanFile("N", "N-1.0")], reloaded.Data.CkanChanges?.NewMods);
    }

    [Fact]
    public void Popular_lists_the_most_downloaded_mods_that_fit_the_primary_and_arent_installed()
    {
        var (_, _) = Startup();
        var meta = Version("Meta", "1.0");
        meta.Kind = "metapackage";
        _modList.Mods =
        [
            Mod(Version("A", "1.1"), Version("A", "1.0")), Mod(Version("Old", "1.0", ksp: "1.3")), Mod(meta),
            Mod(Version("Fits", "1.0")), Mod(Version("Also", "2.0"))
        ];
        foreach (var (id, count) in new[] { ("A", 900L), ("Old", 800L), ("Meta", 700L), ("Fits", 600L), ("Gone", 550L), ("Also", 500L) })
            Counts[id] = count;
        Instances.Instances.Single().IsPrimary = true;

        var data = HomeData.Recheck();

        Assert.Equal("/tmp/test", data.PopularFor);
        Assert.Equal([new PopularMod("Fits", 600), new PopularMod("Also", 500)], data.Popular);
        var rows = PopularRow.For(Instances.Primary, data, _modList.Mods.ToDictionary(m => m.Id));
        Assert.Equal([(1, "Fits", "600"), (2, "Also", "500")], rows.Select(r => (r.Rank, r.Name, r.Downloads)));
        Assert.Equal("Add Fits to selection", rows[0].AddTip);
    }
}
