using System.Text.Json.Serialization;

namespace KMRLauncherMvvm.Models;

[JsonConverter(typeof(JsonStringEnumConverter<Runner>))]
public enum Runner
{
    Wine,
    Proton
}
