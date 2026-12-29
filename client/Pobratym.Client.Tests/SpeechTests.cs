using System.Numerics;
using Pobratym.Client.Lips;
using Pobratym.Client.Talks;
using Pobratym.Client.Voice;
using Xunit;

namespace Pobratym.Client.Tests;

public class SpeechTests
{
    private const int Rate = 24000;

    [Fact]
    public void A_wav_gives_back_its_samples()
    {
        var sound = PcmSound.Decode(Wav.Encode([1, -2, 300]));

        Assert.NotNull(sound);
        Assert.Equal(Wav.SampleRate, sound.SampleRate);
        Assert.Equal([1, -2, 300], sound.Samples);
    }

    [Fact]
    public void A_wav_of_unknown_length_is_read_to_its_end()
    {
        var wav = Wav.Encode([1, 2, 3]);
        wav.AsSpan(40, 4).Fill(0xFF);

        Assert.Equal([1, 2, 3], PcmSound.Decode(wav)!.Samples);
    }

    [Fact]
    public void An_error_message_is_not_a_sound() =>
        Assert.Null(PcmSound.Decode("""{"ok":false,"error":"Kokoro non è installato"}"""u8));

    [Theory]
    [InlineData(750, 1200, 0)] // "a" of an Italian man
    [InlineData(450, 1900, 1)] // "e"
    [InlineData(430, 850, 2)] // "o"
    public void Each_vowel_opens_the_mouth_its_own_way(float first, float second, int expected)
    {
        var track = new MouthTrack(Vowel(first, second, 0.5f), Rate);

        var weights = new float[3];
        track.At(0.25f, weights);

        Assert.Equal(expected, Array.IndexOf(weights, weights.Max()));
        Assert.InRange(weights.Max(), 0.2f, 0.75f);
    }

    [Fact]
    public void The_mouth_closes_in_silences_and_after_the_end()
    {
        var track = new MouthTrack([.. Vowel(750, 1200, 0.5f), .. new short[Rate / 2], .. Vowel(750, 1200, 0.5f)], Rate);

        var weights = new float[3];
        track.At(0.75f, weights);
        Assert.Equal(0f, weights.Max(), 3);
        track.At(1.25f, weights);
        Assert.True(weights.Max() > 0.2f);
        track.At(9f, weights);
        Assert.Equal(0f, weights.Max());
    }

    [Fact]
    public void A_total_silence_is_harmless()
    {
        var weights = new float[3];
        new MouthTrack(new short[Rate], Rate).At(0.5f, weights);
        Assert.All(weights, w => Assert.Equal(0f, w));
    }

    [Fact]
    public void A_head_moves_like_the_test_head_near_the_mouth_only()
    {
        var from = Face(0.004f, moves: true);
        var to = Face(0.005f, moves: false);

        var open = MouthShapes.Transfer(from, to)[0];

        Assert.Equal(to.Vertices.Length, open.Moves.Length);
        for (var v = 0; v < to.Vertices.Length; v++)
        {
            var height = to.Vertices[v].Z;
            if (height is < -0.01f and > -0.06f)
            {
                Assert.Equal(-0.02f, open.Moves[v].Z, 3);
            }
            else if (height > 0.01f)
            {
                Assert.Equal(0f, open.Moves[v].Z, 3);
            }
        }
    }

    [Fact]
    public void The_throat_is_one_more_part_and_leaves_the_head_as_it_was()
    {
        var head = Face(0.004f, moves: false, height: 1.643f);

        var deep = Throat.Add(head);

        Assert.Equal(head.Triangles.Length + 1, deep.Triangles.Length);
        Assert.Equal(head.Vertices, deep.Vertices[..head.Vertices.Length]);
        Assert.All([deep.Normals.Length, deep.Tangents.Length, deep.Uv.Length, deep.BoneWeights.Length, deep.BoneIndices.Length / 4],
            length => Assert.Equal(deep.Vertices.Length, length));
        Assert.All(deep.Triangles[^1], v => Assert.InRange(v, head.Vertices.Length, deep.Vertices.Length - 1));
        // Behind: the face looks towards negative Y
        Assert.All(deep.Triangles[^1], v => Assert.True(deep.Vertices[v].Y > 0.02f - 0.1f));
    }

    [Fact]
    public void A_scav_keeps_the_same_voice()
    {
        Assert.NotNull(Voices.For("it", 12345));
        Assert.Equal(Voices.For("en", 7), Voices.For("EN", 7));
        Assert.Null(Voices.For("de", 7));
        Assert.All(Enumerable.Range(0, 1000), person => Assert.InRange(Voices.PitchFor(person), 0.85f, 1.07f));
    }

    /// <summary>A buzz at 120 Hz, louder around the two pitches that make a vowel.</summary>
    private static short[] Vowel(float first, float second, float seconds)
    {
        var harmonics = Enumerable.Range(1, 30).Select(h => h * 120f)
            .Select(f => (Pitch: f, Level: (Peak(f, first) + 0.4f * Peak(f, second)))).ToArray();
        return Enumerable.Range(0, (int)(seconds * Rate))
            .Select(i => (short)(4000 * harmonics.Sum(h => h.Level * MathF.Sin(MathF.Tau * h.Pitch * i / Rate)))).ToArray();

        static float Peak(float f, float center) => 1f / (1f + MathF.Pow((f - center) / 90f, 2));
    }

    /// <summary>A flat face: with the first shape, all that is below the lips goes down by 2 cm.</summary>
    private static HeadMesh Face(float step, bool moves, float height = 0f)
    {
        var side = (int)(0.16f / step);
        var vertices = Enumerable.Range(0, side * side)
            .Select(i => new Vector3(i % side * step - 0.08f, -0.1f, i / side * step - 0.08f + height)).ToArray();
        var triangles = Enumerable.Range(0, side * side).Where(i => i % side < side - 1 && i / side < side - 1)
            .SelectMany(i => new[] { i, i + 1, i + side, i + 1, i + side + 1, i + side }).ToArray();
        var down = vertices.Select(v => v.Z < 0f ? new Vector3(0f, 0f, -0.02f) : Vector3.Zero).ToArray();
        return new HeadMesh
        {
            Name = "face", Vertices = vertices, Triangles = [triangles],
            Normals = new Vector3[vertices.Length], Tangents = new Vector4[vertices.Length], Uv = new Vector2[vertices.Length],
            BoneWeights = new Vector4[vertices.Length], BoneIndices = new int[vertices.Length * 4], BindPoses = [],
            Shapes = moves ? MouthShapes.Names.ToDictionary(name => name, _ => down) : [],
        };
    }
}
