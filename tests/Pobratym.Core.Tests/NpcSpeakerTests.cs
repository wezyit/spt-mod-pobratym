using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Pobratym.Core.Tests;

/// <summary>Plays the part of ElevenLabs and Gemini.</summary>
public sealed class NpcSpeakerTests : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _address;
    private readonly List<(string Path, string? Key, string Body)> _asked = [];
    private Action<HttpListenerContext> _answer = _ => { };

    public NpcSpeakerTests()
    {
        var port = Random.Shared.Next(20000, 50000);
        _address = $"http://127.0.0.1:{port}";
        _listener.Prefixes.Add(_address + "/");
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (_listener.IsListening)
            {
                var context = await _listener.GetContextAsync();
                var body = await new StreamReader(context.Request.InputStream, Encoding.UTF8).ReadToEndAsync();
                lock (_asked)
                {
                    _asked.Add((context.Request.Url!.PathAndQuery, context.Request.Headers["xi-api-key"] ?? context.Request.Headers["x-goog-api-key"], body));
                }

                try { _answer(context); } catch (HttpListenerException) { }
                try { context.Response.Close(); } catch (Exception) { }
            }
        });
    }

    public void Dispose() => _listener.Close();

    private ModConfig Config(VoiceProvider provider) => new() { Voice = provider, VoiceUrl = _address, VoiceModel = "m", ElevenLabsKey = "k", GeminiVoiceKey = "k" };

    private static void Send(HttpListenerContext context, int status, byte[] bytes)
    {
        context.Response.StatusCode = status;
        context.Response.OutputStream.Write(bytes);
    }

    [Fact]
    public async Task ElevenLabsGetsAccentCharacterAndTone()
    {
        // An odd first write: a sample is cut in half
        _answer = context =>
        {
            context.Response.Headers["character-cost"] = "12";
            context.Response.OutputStream.Write(new byte[4801]);
            context.Response.OutputStream.Flush();
            context.Response.OutputStream.Write(new byte[4799]);
        };
        var before = VoiceBill.Read();
        var wav = await new NpcSpeaker(new VoiceClient()).SpeakAsync(Config(VoiceProvider.ElevenLabs), new NpcLine("[whispering, scared] Non sparare! [sigh] Ti prego.", "it", "ru_m1", Character: "bossKilla"));

        Assert.Equal(9600, wav.Length - 44);
        var (path, key, body) = Assert.Single(_asked);
        Assert.StartsWith("/v1/text-to-speech/pNInz6obpgDQGcFmaJgB/stream", path);
        Assert.Equal("k", key);
        Assert.Equal("[strong Russian accent] [deep, brutal, growling] [whispering, scared] /nʲon spɐˈrarʲɪ/! [sigh] /tʲi ˈprʲeɡə/.", JsonDocument.Parse(body).RootElement.GetProperty("text").GetString());
        var after = VoiceBill.Read();
        Assert.Equal(before.Lines + 1, after.Lines);
        Assert.Equal(before.Characters + 12, after.Characters);
        Assert.True(after.Dollars > before.Dollars);
    }

    [Fact]
    public async Task GeminiGetsToneApartAndSoundsInAngleBrackets()
    {
        _answer = context =>
        {
            if (context.Request.Url!.AbsolutePath.EndsWith("/voices")) { Send(context, 500, []); return; }
            var data = Convert.ToBase64String(new byte[4800]);
            Send(context, 200, Encoding.UTF8.GetBytes($"event: step.delta\ndata: {{\"delta\":{{\"type\":\"audio\",\"data\":\"{data}\"}}}}\n\ndata: {{\"event_type\":\"interaction.completed\"}}\n\n"));
        };
        var wav = await new NpcSpeaker(new VoiceClient()).SpeakAsync(Config(VoiceProvider.Gemini), new NpcLine("[shouting] Fermo! [laughs]", "it", "ru_m1", Character: "assault"));

        Assert.Equal(4800, wav.Length - 44);
        string body;
        lock (_asked) { body = _asked.Single(asked => asked.Path == "/v1beta/interactions").Body; }
        var content = JsonDocument.Parse(body).RootElement.GetProperty("input")[0].GetProperty("content")[0];
        Assert.Equal("Fermo! <laughs>", content.GetProperty("text").GetString());
        Assert.Equal("shouting, snarling through clenched teeth, vicious, threatening, strong Russian accent", content.GetProperty("annotations")[0].GetProperty("style").GetString());
    }

    [Fact]
    public async Task ARefusalPausesTheServiceAndTheLocalVoiceIsAsked()
    {
        _answer = context => Send(context, 401, Encoding.UTF8.GetBytes("{\"detail\":{\"status\":\"quota_exceeded\"}}"));
        var speaker = new NpcSpeaker(new VoiceClient());
        var config = Config(VoiceProvider.ElevenLabs);
        var told = new List<string>();
        speaker.Failed += told.Add;

        // The models are not here in the tests: that the local voices say so shows that they were asked
        for (var i = 0; i < 2; i++)
        {
            var problem = await Assert.ThrowsAsync<AiException>(() => speaker.SpeakAsync(config, new NpcLine("Ciao.", "it", "ru_m1")));
            Assert.DoesNotContain("ElevenLabs", problem.Message);
        }

        Assert.Single(_asked);
        Assert.Equal(["ElevenLabs: il credito è finito."], told);
        Assert.False(speaker.OnlineWorks(config));
        Assert.True(speaker.OnlineWorks(config with { ElevenLabsKey = "another" }));
        Assert.Equal("ElevenLabs: il credito è finito.", VoiceBill.Read().Problem);
    }

    [Theory]
    [InlineData("am_onyx", "pmcUSEC", "gravelly", "nPczCjzI2devNBz1zQrb")]
    [InlineData("uk_m1", "pmcUSEC", "battle-scarred", "JBFqnCBsd6RMkjVDRZzb")]
    [InlineData("ru_m2", "assault", "hoarse, vicious", "N2lVS1w4EtoT3dr4eOWO")]
    [InlineData("ru_m1", "bossNew", "crime lord", "pqHfZKP75CvOlQylNhV4")]
    [InlineData("ru_m1", "mate", "warm", "pNInz6obpgDQGcFmaJgB")]
    public void EachKindHasItsVoice(string name, string character, string manner, string actor)
    {
        var voice = NpcVoice.All.First(voice => voice.Name == name);
        Assert.Contains(manner, VoiceCast.Manner(voice, character));
        Assert.Equal(actor, VoiceCast.ElevenLabsVoice(voice, character));
    }

    /// <summary>The two squads that everybody starts with, and those who may meet in one group.</summary>
    [Theory]
    [InlineData("im_nicola", "am_michael", "if_sara")]
    [InlineData("ru_m1", "ru_m2", "ru_m3", "ru_m4", "ru_m5")]
    [InlineData("uk_m1", "uk_m2", "uk_m3", "uk_m4", "uk_m5")]
    [InlineData("am_adam", "am_echo", "am_eric", "am_fenrir", "am_liam", "am_michael", "am_onyx", "am_puck")]
    [InlineData("ru_f1", "ru_f2", "ru_f3", "ru_f4", "ru_f5")]
    public void NobodyInAGroupSharesAnActor(params string[] names)
    {
        var voices = names.Select(name => NpcVoice.All.First(voice => voice.Name == name)).ToArray();
        Assert.Equal(names.Length, voices.Select(voice => VoiceCast.ElevenLabsVoice(voice, "mate")).Distinct().Count());
        Assert.Equal(names.Length, voices.Select(VoiceCast.GeminiVoice).Distinct().Count());
    }

    [Fact]
    public async Task TheDailyLimitIsSaid()
    {
        _answer = context => Send(context, 429, Encoding.UTF8.GetBytes("{\"error\":{\"message\":\"limit: 10, GenerateRequestsPerDayPerProjectPerModel-FreeTier\"}}"));
        var told = new List<string>();
        var speaker = new NpcSpeaker(new VoiceClient());
        speaker.Failed += told.Add;
        await Assert.ThrowsAsync<AiException>(() => speaker.SpeakAsync(Config(VoiceProvider.Gemini), new NpcLine("Ciao.", "it", "ru_m1")));
        Assert.Equal(["Gemini ha raggiunto il limite di battute per oggi."], told);
    }

    [Fact]
    public async Task ShortLinesArePaidOnce()
    {
        _answer = context => Send(context, 200, new byte[4800]);
        var speaker = new NpcSpeaker(new VoiceClient());
        for (var i = 0; i < 3; i++)
        {
            await speaker.SpeakAsync(Config(VoiceProvider.ElevenLabs), new NpcLine("Contatto!", "it", "ru_m1", Style: "shouting"));
        }

        Assert.Single(_asked);
    }

    [Theory]
    [InlineData("Ciao.", null, "", "Ciao.", "Ciao.")]
    [InlineData("Ciao.", "angry", "angry", "Ciao.", "Ciao.")]
    [InlineData("[calm] Ciao [sigh], amico.", "angry", "calm", "Ciao [sigh], amico.", "Ciao, amico.")]
    [InlineData("[calm]", null, "calm", "", "")]
    [InlineData("[] Ciao", "angry", "angry", "Ciao", "Ciao")]
    public void DirectionsAreTakenOutOfTheWords(string text, string? style, string expectedStyle, string marked, string plain) =>
        Assert.Equal(new SpokenText(expectedStyle, marked, plain), SpokenText.Read(text, style));
}
