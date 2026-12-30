using System.Text;
using System.Text.Json;
using Xunit;

namespace Pobratym.Models.Tests;

public sealed class GameFilesTests : IDisposable
{
    private readonly string _spt = Directory.CreateTempSubdirectory().FullName;

    public GameFilesTests()
    {
        Write("EscapeFromTarkov_Data/StreamingAssets/Windows/Windows.json",
            """{"casco.bundle":{"Dependencies":["shaders","manca.bundle"]},"shaders":{"Dependencies":[]},"manca.bundle":{"Dependencies":[]}}""");
        Write("EscapeFromTarkov_Data/StreamingAssets/Windows/casco.bundle", "");
        Write("EscapeFromTarkov_Data/StreamingAssets/Windows/shaders", "");
    }

    [Fact]
    public void Follows_dependencies_and_skips_missing_files() =>
        Assert.Equal(["casco.bundle", "shaders"], new GameFiles(_spt).WithDependencies("casco.bundle"));

    [Fact]
    public void Finds_the_models_of_mods()
    {
        Write("SPT_Runtime/user/mods/Prova/bundles.json", """{"manifest":[{"key":"prova/arma.bundle","dependencyKeys":["shaders"]}]}""");
        Write("SPT_Runtime/user/mods/Prova/bundles/prova/arma.bundle", "");
        Assert.Equal(["prova/arma.bundle", "shaders"], new GameFiles(_spt).WithDependencies("prova/arma.bundle"));
    }

    [Theory]
    [InlineData("""{"manifest":[{"key":"../../../../segreto"}]}""")]
    [InlineData("non è json")]
    public void A_bad_mod_is_reported_and_the_rest_still_works(string list)
    {
        Write("SPT_Runtime/user/mods/Rotta/bundles.json", list);
        var files = new GameFiles(_spt);
        Assert.StartsWith("Rotta: ", Assert.Single(files.Problems));
        Assert.True(files.Has("casco.bundle"));
        Assert.False(files.Has("../../../../segreto"));
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(_spt, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    public void Dispose() => Directory.Delete(_spt, true);
}

/// <summary>Reads real game files: set POBRATYM_SPT to the folder of SPT, otherwise these do nothing.</summary>
public class RealModelTests
{
    private static readonly string? Spt = Environment.GetEnvironmentVariable("POBRATYM_SPT");

    [Fact]
    public void Reads_a_worn_vest_with_its_bones_and_textures()
    {
        if (Spt is null)
        {
            return;
        }

        const string key = "assets/content/items/equipment/rig_tv110/item_equipment_rig_tv110.bundle";
        var reader = new ModelReader(new GameFiles(Spt));
        var file = reader.ReadModel(key);
        using var model = JsonDocument.Parse(Encoding.UTF8.GetString(file, 4, BitConverter.ToInt32(file)));
        var worn = model.RootElement.GetProperty("drawn").EnumerateArray().Single(d => d.TryGetProperty("worn", out var w) && w.GetBoolean());
        Assert.Equal(6, worn.GetProperty("bones").GetArrayLength());
        Assert.True(worn.GetProperty("variants").TryGetProperty("Armor", out _));
        var picture = model.RootElement.GetProperty("pictures")[0];
        var (home, id) = (picture.GetProperty("file").GetString()!, long.Parse(picture.GetProperty("id").GetString()!));
        var whole = reader.ReadTexture(key, home, id);
        Assert.NotEmpty(whole);
        Assert.Equal(whole[1024..], reader.ReadTexture(key, home, id, 1024));
        Assert.Empty(reader.ReadTexture(key, home, id, whole.Length + 1));
        Assert.Equal(4, model.RootElement.GetProperty("icon").GetProperty("rotation").GetArrayLength());
    }

    [Fact]
    public void Reads_how_a_stock_folds_from_the_animations()
    {
        if (Spt is null)
        {
            return;
        }

        var file = new ModelReader(new GameFiles(Spt)).ReadModel("assets/content/weapons/aks74u/weapon_izhmash_aks74u_545x39_container.bundle");
        using var model = JsonDocument.Parse(Encoding.UTF8.GetString(file, 4, BitConverter.ToInt32(file)));
        var fold = Assert.Single(model.RootElement.GetProperty("folds").EnumerateArray());
        Assert.Equal("mod_stock", model.RootElement.GetProperty("parts")[fold.GetProperty("part").GetInt32()].GetProperty("name").GetString());
        // Open it points backwards as in the prefab, folded it has turned half way around the hinge
        Assert.InRange(Math.Abs(fold.GetProperty("openRotation")[3].GetDouble()), 0.99, 1);
        Assert.InRange(Math.Abs(fold.GetProperty("foldedRotation")[2].GetDouble()), 0.99, 1);
    }
}
