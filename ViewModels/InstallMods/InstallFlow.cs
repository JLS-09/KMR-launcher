using System.Collections.Generic;
using System.Threading.Tasks;
using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;
using KMRLauncherMvvm.ViewModels.NewInstance;

namespace KMRLauncherMvvm.ViewModels.InstallMods;

public class InstallFlow(ModListService modListService, DependencyService dependencyService,
    CompatibilityService compatibilityService, InstallService installService, GameSessionService session,
    NavigationService navigation, DialogService dialogs, NewInstanceFlow newInstanceFlow, InstanceService instances,
    SyncStatusService sync)
{
    public Task<bool> InstallAsync(IReadOnlyList<PlannedModVersion> requested, Instance? target,
        InstallSource source = InstallSource.Discover, IReadOnlyList<ModVersion>? replaced = null)
    {
        if (dialogs.IsOpen) return Task.FromResult(false);

        var dialog = new InstallDialogViewModel(requested, target, source, modListService, dependencyService,
            compatibilityService, installService, session, navigation, dialogs, instances, sync, replaced);
        if (dialog.Wizard?.Steps[0] is InstallModsSelectInstanceStepViewModel select)
            select.CreateInstance = newInstanceFlow.CreateOverAsync;
        dialogs.Show(dialog);
        return dialog.Result;
    }

    public void WarmUp()
    {
        if (instances.Primary is not { } instance || modListService.Mods is null) return;

        using var dialog = new InstallDialogViewModel([], instance, InstallSource.Discover, modListService,
            dependencyService, compatibilityService, installService, session, navigation, dialogs, instances, sync);
    }

    public Task<bool> RemoveAsync(Instance instance, IEnumerable<ModVersion> mods)
    {
        if (dialogs.IsOpen) return Task.FromResult(false);

        var dialog = new InstallDialogViewModel(instance, [.. mods], modListService, dependencyService,
            compatibilityService, installService, session, navigation, dialogs, instances, sync);
        dialogs.Show(dialog);
        return dialog.Result;
    }
}
