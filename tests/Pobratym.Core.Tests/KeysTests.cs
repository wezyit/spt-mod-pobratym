using Xunit;

namespace Pobratym.Core.Tests;

public class KeysTests
{
    [Fact]
    public void TryingAnotherServiceKeepsTheKeys()
    {
        var claude = new ModConfig { ApiKey = "claude" };
        var gemini = (claude with { Url = AiService.Gemini.Url, ApiKey = "" }).Remembering(claude);
        Assert.Equal("", gemini.KeyFor(AiService.Gemini.Url));
        Assert.Equal("claude", gemini.KeyFor(AiService.Claude.Url));
        var back = (gemini with { Url = AiService.Claude.Url, ApiKey = gemini.KeyFor(AiService.Claude.Url), SpeechUrl = SpeechService.Deepgram.Url, SpeechApiKey = "deepgram" }).Remembering(gemini);
        Assert.Equal("claude", back.ApiKey);
        Assert.Equal("deepgram", (back with { SpeechUrl = SpeechService.Groq.Url, SpeechApiKey = "" }).KeyFor(SpeechService.Deepgram.Url));
    }

    [Fact]
    public void ANewKeyTakesThePlaceOfTheOld()
    {
        var old = new ModConfig { ApiKey = "vecchia" }.Remembering(new ModConfig());
        Assert.Equal("nuova", (old with { ApiKey = "nuova" }).Remembering(old).Keys[AiService.Claude.Url]);
    }
}
