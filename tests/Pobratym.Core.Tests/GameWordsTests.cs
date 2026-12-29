using System.Net;
using System.Text;
using Xunit;

namespace Pobratym.Core.Tests;

public class GameWordsTests
{
    [Fact]
    public void EveryLanguageHasItsWords() =>
        Assert.All(PlayerLanguage.All, language => Assert.InRange(GameWords.Terms(language.Code, ["Vuk", " ", "Vuk"]).Count, 20, 50));

    [Theory]
    [InlineData("nova-3", true)]
    [InlineData("nova-2", false)]
    public async Task DeepgramGetsLanguageNamesAndWords(string model, bool words)
    {
        using var service = new HttpListener();
        var url = $"http://127.0.0.1:{47700 + model[^1]}/";
        service.Prefixes.Add(url);
        service.Start();
        var asked = Task.Run(async () =>
        {
            var context = await service.GetContextAsync();
            context.Response.Close(Encoding.UTF8.GetBytes("""{"results":{"channels":[{"alternatives":[{"transcript":"Non sparate!"}]}]}}"""), false);
            return context.Request.Url!.Query;
        });
        var config = new ModConfig { Speech = SpeechProvider.Deepgram, SpeechUrl = url, SpeechModel = model, SpeechApiKey = "prova" };
        var loud = Enumerable.Range(0, 16000).Select(i => MathF.Sin(i / 10f)).ToArray();
        Assert.Equal("Non sparate!", await new SpeechClient().TranscribeAsync(config, WavFile.Write(loud, 16000), "it", ["Vuk"]));
        var query = await asked;
        Assert.Contains("language=it", query);
        Assert.Equal(words, query.Contains("keyterm=Vuk") && query.Contains("keyterm=non%20sparate"));
    }

    [Fact]
    public void EveryNicknameIsThereAndTheOrdersToo()
    {
        var names = Enumerable.Range(1, 16).Select(number => $"Nome{number}").ToArray();
        Assert.All(PlayerLanguage.All, language => Assert.InRange(GameWords.Terms(language.Code, names).Count, 20, 50));
        var prompt = GameWords.Prompt("it", names);
        Assert.Contains("Nome16.", prompt);
        Assert.Contains("Seguimi.", prompt);
    }
}
