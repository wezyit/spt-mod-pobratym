using Pobratym.Team;

namespace Pobratym.Panel;

/// <summary>The game's items, read from SPT's own data the first time a page asks and then kept: the file is big.</summary>
public sealed class GameItems(string sptRuntime)
{
    private readonly Lazy<Task<Catalog?>> _catalog = new(() => Task.Run(() =>
    {
        try
        {
            return Catalog.Load(sptRuntime);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException or NullReferenceException)
        {
            return null;
        }
    }));

    public string Folder => sptRuntime;

    /// <summary>Null when SPT's data is not where the panel expects it, or can't be read.</summary>
    public Task<Catalog?> GetAsync() => _catalog.Value;
}
