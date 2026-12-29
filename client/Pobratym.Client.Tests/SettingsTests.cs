using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Pobratym.Client.Tests;

public class SettingsTests
{
    /// <summary>BepInEx refuses these characters by throwing, and then the whole plugin doesn't start. The sources are read as text: the tests have no BepInEx.</summary>
    [Fact]
    public void No_name_has_a_character_that_BepInEx_refuses()
    {
        var source = File.ReadAllText(Path.Combine(Folder(), "..", "Pobratym.Client", "Settings.cs"));
        var keys = Regex.Matches(source, "file\\.Bind\\(\\w+, \"((?:[^\"\\\\]|\\\\.)*)\"").Select(match => match.Groups[1].Value).ToArray();
        var sections = Regex.Matches(source, "const string \\w+ = \"((?:[^\"\\\\]|\\\\.)*)\"").Select(match => match.Groups[1].Value).ToArray();
        Assert.Equal(Regex.Matches(source, "file\\.Bind\\(").Count, keys.Length);
        Assert.NotEmpty(sections);
        Assert.All(keys.Concat(sections), name =>
        {
            Assert.Equal(-1, name.IndexOfAny(['=', '\\', '"', '\'', '[', ']']));
            Assert.Equal(name.Trim(), name);
        });
        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    private static string Folder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
