using Pobratym.Client.Voice;
using Xunit;

namespace Pobratym.Client.Tests;

public class GameToneTests
{
    private const int Rate = 24000;

    [Theory]
    [InlineData(0.05f)]
    [InlineData(0.12f)]
    [InlineData(0.3f)]
    public void Every_voice_ends_up_as_loud_as_the_games(float amplitude) =>
        Assert.InRange(Loudness(new GameTone(Rate).Add(Tone(700f, amplitude))), 0.08f, 0.1f);

    [Fact]
    public void Less_boom_and_more_presence()
    {
        var (low, high) = (Tone(120f, 0.1f), Tone(1900f, 0.1f));
        var mixed = new GameTone(Rate).Add([.. low.Zip(high, (a, b) => (short)(a + b))]);
        Assert.InRange(Part(mixed, 1900f) / Part(mixed, 120f), 3f, 5f);
    }

    [Theory]
    [InlineData("elevenlabs", 120f, 700f, 0.6f, 0.75f)]
    [InlineData("elevenlabs", 8000f, 700f, 0.45f, 0.6f)]
    [InlineData("gemini-gemini-3.8-flash-tts", 120f, 700f, 0.95f, 1.05f)]
    [InlineData("gemini-gemini-3.8-flash-tts", 8000f, 700f, 0.4f, 0.55f)]
    [InlineData("another", 8000f, 700f, 0.95f, 1.05f)]
    public void Each_engine_is_corrected_where_it_differs(string engine, float changed, float still, float least, float most)
    {
        var mixed = new GameTone(Rate, engine).Add([.. Tone(changed, 0.1f).Zip(Tone(still, 0.1f), (a, b) => (short)(a + b))]);
        Assert.InRange(Part(mixed, changed) / Part(mixed, still), least, most);
    }

    [Fact]
    public void In_pieces_it_is_the_same_voice()
    {
        var voice = Tone(700f, 0.1f);
        var whole = new GameTone(Rate).Add(voice);
        var tone = new GameTone(Rate);
        short[] pieces = [.. voice.Chunk(2400).SelectMany(tone.Add)];
        Assert.All(whole.Zip(pieces).Skip(2400), pair => Assert.InRange(pair.First - pair.Second, -300, 300));
    }

    [Fact]
    public void Silence_stays_silent() => Assert.All(new GameTone(Rate).Add(new short[1000]), s => Assert.Equal(0, s));

    private static short[] Tone(float frequency, float amplitude) =>
        [.. Enumerable.Range(0, Rate).Select(i => (short)(MathF.Sin(MathF.Tau * frequency * i / Rate) * amplitude * 32767f))];

    private static float Loudness(short[] samples) => MathF.Sqrt(samples.Average(s => s / 32768f * (s / 32768f)));

    private static float Part(short[] samples, float frequency)
    {
        var (sin, cos) = (0f, 0f);
        for (var i = 0; i < samples.Length; i++)
        {
            sin += samples[i] * MathF.Sin(MathF.Tau * frequency * i / Rate);
            cos += samples[i] * MathF.Cos(MathF.Tau * frequency * i / Rate);
        }

        return MathF.Sqrt(sin * sin + cos * cos);
    }
}
