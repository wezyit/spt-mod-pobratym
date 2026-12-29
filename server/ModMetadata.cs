using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Web;
using Range = SemanticVersioning.Range;
using Version = SemanticVersioning.Version;

namespace Pobratym;

// SPT serves the routes in Api/ only for mods with IModBlazorMetadata, even though this one has no web page
public sealed class ModMetadata : IModMetadata, IModBlazorMetadata
{
    public string ModGuid { get; init; } = "it.wezyit.pobratym";
    public string Name { get; init; } = "Pobratym";
    public string Author { get; init; } = "wezyit";
    public List<string>? Contributors { get; init; }
    public Version Version { get; init; } = new("0.23.0");
    public Range SptVersion { get; init; } = new("~5.0.1");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "Private";

    public string? WWWRootUrl { get; init; }
    public string? HomePage { get; init; }
    public string? HomePageDescription { get; init; }
}
