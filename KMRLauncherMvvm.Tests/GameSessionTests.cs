using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;

namespace KMRLauncherMvvm.Tests;

// A launch from the install dialog reports its error instead of throwing (the dialog is closed by then)
public class GameSessionTests : TempFolderTest
{
    private (GameSessionService session, Instance instance) Setup()
    {
        var service = new InstanceService(Path.Combine(Temp, "config", "settings.json"));
        var instance = new Instance("RP-1", Path.Combine(Temp, "rp1"), "1.12.5")
        {
            PrefixPath = Path.Combine(Temp, "prefix"),
            Runner = Runner.Proton,
            ProtonVersion = Path.Combine(Temp, "gone", "GE-Proton8-1")
        };
        return (new GameSessionService(service, new LogStore()), instance);
    }

    [Fact]
    public async Task AReportedLaunchErrorIsRaisedNotThrown()
    {
        var (session, instance) = Setup();
        var failures = new List<(Instance, string)>();
        session.LaunchFailed += (i, message) => failures.Add((i, message));

        await session.LaunchAsync(instance, reportErrors: true);

        var (failed, message) = Assert.Single(failures);
        Assert.Same(instance, failed);
        Assert.Contains("Proton", message);
        Assert.False(session.IsRunning);
        Assert.Null(session.Step);
    }

    [Fact]
    public async Task OtherLaunchesStillThrow()
    {
        var (session, instance) = Setup();
        var raised = false;
        session.LaunchFailed += (_, _) => raised = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.LaunchAsync(instance));

        Assert.False(raised);
        Assert.False(session.IsRunning);
    }
}
