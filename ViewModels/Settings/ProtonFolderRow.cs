using KMRLauncherMvvm.Services;
using KMRLauncherMvvm.ViewModels.Instances;

namespace KMRLauncherMvvm.ViewModels.Settings;

public class ProtonFolderRow(string path)
{
    public string Path { get; } = path;
    public string PathText { get; } = InstanceTexts.ShortPath(path);

    public string CountText { get; } = ProtonBuilds.CountIn(path) switch
    {
        0 => "no builds",
        1 => "1 build",
        var n => $"{n} builds"
    };

    public bool IsEmpty => CountText == "no builds";
    public string RemoveLabel => $"Remove {PathText}";
}
