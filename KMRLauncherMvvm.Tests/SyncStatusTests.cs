using KMRLauncherMvvm.Services;
using KMRLauncherMvvm.ViewModels;

namespace KMRLauncherMvvm.Tests;

public class SyncStatusTests : TempFolderTest
{
    private string File => Path.Combine(Temp, "sync.json");

    private static readonly DateTimeOffset Now = new(2026, 11, 21, 20, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void NothingSavedMeansNeverFetched()
    {
        var sync = new SyncStatusService(File);

        Assert.Null(sync.Status.LastFetch);
        Assert.False(sync.Status.LastAttemptFailed);
        Assert.Equal("synced –", StatusBarViewModel.SyncTexts(sync, Now).Text);
    }

    [Fact]
    public void SuccessIsSavedAndReadBack()
    {
        new SyncStatusService(File).RecordSuccess("7d01e4b0123456789", Now.AddMinutes(-12));

        var sync = new SyncStatusService(File);
        Assert.Equal(Now.AddMinutes(-12), sync.Status.LastFetch);
        Assert.Equal("7d01e4b0123456789", sync.Status.LastCommit);
        Assert.Equal("synced 12 min ago", StatusBarViewModel.SyncTexts(sync, Now).Text);
    }

    [Fact]
    public void FailureKeepsTheLastSuccess()
    {
        var sync = new SyncStatusService(File);
        sync.RecordSuccess("abcdef0123", Now.AddHours(-3));
        sync.RecordFailure("Couldn't reach github.com", Now.AddMinutes(-1));

        var reloaded = new SyncStatusService(File);
        Assert.True(reloaded.Status.LastAttemptFailed);
        Assert.Equal(Now.AddHours(-3), reloaded.Status.LastFetch);
        Assert.Equal("abcdef0123", reloaded.Status.LastCommit);

        var (text, hint) = StatusBarViewModel.SyncTexts(reloaded, Now);
        Assert.Equal("sync failed", text);
        Assert.Contains("Couldn't reach github.com", hint);
        Assert.Contains("abcdef0", hint);
    }

    [Fact]
    public void SuccessAfterFailureClearsTheFailure()
    {
        var sync = new SyncStatusService(File);
        sync.RecordFailure("offline", Now.AddMinutes(-5));
        sync.RecordSuccess("abcdef0123", Now);

        Assert.False(sync.Status.LastAttemptFailed);
        Assert.Null(sync.Status.LastError);
    }

    [Fact]
    public void BrokenFileIsIgnored()
    {
        Directory.CreateDirectory(Temp);
        System.IO.File.WriteAllText(File, "{ not json");

        Assert.Null(new SyncStatusService(File).Status.LastFetch);
    }

    [Theory]
    [InlineData(30, "just now")]
    [InlineData(12 * 60, "12 min ago")]
    [InlineData(5 * 3600, "5 h ago")]
    [InlineData(47 * 3600, "47 h ago")]
    [InlineData(3 * 86400, "3 days ago")]
    public void TimeAgo(int secondsAgo, string expected) =>
        Assert.Equal(expected, SyncStatusService.TimeAgo(Now.AddSeconds(-secondsAgo), Now));

    [Fact]
    public void Offline_is_set_for_the_session_and_cleared_by_a_successful_fetch()
    {
        var sync = new SyncStatusService(File);
        var changed = 0;
        sync.Changed += () => changed++;

        sync.SetOffline(true);
        sync.SetOffline(true);
        Assert.True(sync.IsOffline);
        Assert.Equal(1, changed);
        Assert.False(new SyncStatusService(File).IsOffline);

        sync.RecordSuccess("abcdef0123", Now);
        Assert.False(sync.IsOffline);
    }

    [Theory]
    [InlineData(0, "today 09:15")]
    [InlineData(1, "yesterday 09:15")]
    [InlineData(3, "2026-11-18 09:15")]
    public void When_names_today_and_yesterday(int daysAgo, string expected)
    {
        var now = new DateTimeOffset(new DateTime(2026, 11, 21, 20, 0, 0, DateTimeKind.Local));
        var time = new DateTimeOffset(new DateTime(2026, 11, 21, 9, 15, 0, DateTimeKind.Local)).AddDays(-daysAgo);

        Assert.Equal(expected, SyncStatusService.When(time, now));
    }

    [Theory]
    [InlineData("failed to resolve address for github.com: Temporary failure in name resolution", "no connection")]
    [InlineData("failed to connect to github.com: Connection timed out", "timed out")]
    [InlineData("failed to connect to github.com: Network is unreachable", "no connection")]
    [InlineData("failed to connect to github.com: Connection refused", "connection refused")]
    [InlineData("the SSL certificate is invalid", "TLS error")]
    [InlineData("something else", "failed")]
    [InlineData(null, "failed")]
    public void ShortReason_names_common_network_failures(string? error, string expected) =>
        Assert.Equal(expected, SyncStatusService.ShortReason(error));

    [Fact]
    public void Offline_shows_in_the_status_bar_with_the_error()
    {
        var sync = new SyncStatusService(File);
        sync.RecordSuccess("abcdef0123", Now.AddHours(-3));
        sync.RecordFailure("failed to resolve address for github.com", Now.AddMinutes(-1));
        sync.SetOffline(true);

        var (text, hint) = StatusBarViewModel.SyncTexts(sync, Now);
        Assert.Equal("offline", text);
        Assert.StartsWith("failed to resolve address for github.com\n", hint);
        Assert.Contains("abcdef0", hint);

        sync.SetFetching(true);
        Assert.Equal("fetching…", StatusBarViewModel.SyncTexts(sync, Now).Text);
    }

    [Fact]
    public void The_offline_banner_names_the_list_in_use()
    {
        var now = new DateTimeOffset(new DateTime(2026, 12, 4, 15, 0, 0, DateTimeKind.Local));

        var banner = MainWindowViewModel.BannerFor(now.AddMinutes(-30), "7d01e4b0123", now);
        Assert.Equal(" · Using the list from today 14:30 (7d01e4b). Mods that aren't downloaded yet can't be " +
                     "installed until you're back online.", banner.Full);
        Assert.Equal(" · Using the cached list. Mods that aren't downloaded yet can't be installed until " +
                     "you're back online.", MainWindowViewModel.BannerFor(null, null, now).Full);
    }
}
