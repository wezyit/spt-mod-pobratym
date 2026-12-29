using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Pobratym.Client.Tests;

public class SettingsTests
{
    /// <summary>With one of these characters BepInEx refuses the setting, and the whole plugin stays out of the game.</summary>
    [Fact]
    public void Every_setting_has_a_name_that_BepInEx_accepts()
    {
        var source = File.ReadAllText(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "Pobratym.Client", "Settings.cs"));
        var names = Regex.Matches(source, """(?:file\.Bind\(\w+, |const string \w+ = )"((?:[^"\\]|\\.)*)" *[,;]""").Select(match => match.Groups[1].Value).ToArray();
        Assert.Equal(Regex.Matches(source, @"file\.Bind\(|const string").Count, names.Length);
        Assert.All(names, name =>
        {
            Assert.Equal(-1, name.IndexOfAny(['=', '\n', '\t', '\\', '"', '\'', '[', ']']));
            Assert.Equal(name.Trim(), name);
        });
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
