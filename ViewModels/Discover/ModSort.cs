using System;
using System.Collections.Generic;
using System.Linq;

namespace KMRLauncherMvvm.ViewModels.Discover;

public enum ModSort
{
    Downloads,
    Name,
    LastUpdated,
    Author
}

public static class ModSorting
{
    public static string TextOf(ModSort sort) => sort switch
    {
        ModSort.Downloads => "Downloads",
        ModSort.LastUpdated => "Last updated",
        ModSort.Author => "Author",
        _ => "Name"
    };

    public static IEnumerable<ModListItemViewModel> Apply(IEnumerable<ModListItemViewModel> rows, ModSort sort)
    {
        var byName = rows.OrderBy(r => r.Mod.Name, StringComparer.OrdinalIgnoreCase);
        return sort switch
        {
            ModSort.Downloads => byName.OrderByDescending(r => r.DownloadCount ?? -1),
            ModSort.LastUpdated => byName.OrderByDescending(r => r.LastUpdated ?? DateTime.MinValue),
            ModSort.Author => byName
                .OrderBy(r => r.Mod.Author.Count == 0)
                .ThenBy(r => r.Mod.Author.FirstOrDefault(), StringComparer.OrdinalIgnoreCase),
            _ => byName
        };
    }
}
