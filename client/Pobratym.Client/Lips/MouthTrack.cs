namespace Pobratym.Client.Lips;

/// <summary>How open the mouth is, and in which shape, at each moment of a spoken sentence.</summary>
public sealed class MouthTrack
{
    private const int FramesPerSecond = 40;

    // How far each shape may go: beyond this the borrowed movement deforms the face
    private static readonly float[] Most = [0.55f, 0.7f, 0.7f];

    // Where each vowel has more voice than the others, in Hz: A, E (and I), O (and U)
    private static readonly (int From, int To)[] Bands = [(650, 1150), (1700, 2700), (250, 600)];

    // A voice is weaker at high pitches: this puts the bands on the same level
    private static readonly float[] Gains = [1.2f, 3.2f, 0.8f];

    private readonly float[][] _frames;

    public MouthTrack(ReadOnlySpan<short> samples, int sampleRate)
    {
        var step = sampleRate / FramesPerSecond;
        var raw = new float[samples.Length / step + 1][];
        var loudness = new float[raw.Length];
        for (var f = 0; f < raw.Length; f++)
        {
            var piece = samples[Math.Min(f * step, samples.Length)..Math.Min((f + 1) * step, samples.Length)];
            loudness[f] = Voice.Wav.Loudness(piece);
            raw[f] = ShapeOf(piece, sampleRate);
        }

        // Compared with the loud parts of the same sentence, so quiet voices move the mouth too
        var loud = Math.Max(loudness.Order().ElementAt((int)((loudness.Length - 1) * 0.9f)), 0.01f);
        for (var f = 0; f < raw.Length; f++)
        {
            var open = Math.Clamp((loudness[f] / loud - 0.08f) / 0.8f, 0f, 1f);
            for (var s = 0; s < Most.Length; s++)
            {
                raw[f][s] *= MathF.Sqrt(open) * Most[s];
            }
        }

        // A jaw has weight: it can't jump from one frame to the next
        _frames = raw.Select((_, f) => Most.Select((_, s) =>
            0.25f * raw[Math.Max(f - 1, 0)][s] + 0.5f * raw[f][s] + 0.25f * raw[Math.Min(f + 1, raw.Length - 1)][s]).ToArray()).ToArray();
    }

    /// <summary>From 0 to 1 for each of <see cref="MouthShapes.Names"/>.</summary>
    public void At(float seconds, Span<float> weights)
    {
        var at = Math.Max(seconds, 0f) * FramesPerSecond - 0.5f;
        var frame = (int)MathF.Floor(at);
        var part = at - frame;
        for (var s = 0; s < weights.Length; s++)
        {
            weights[s] = Frame(frame, s) * (1f - part) + Frame(frame + 1, s) * part;
        }
    }

    private float Frame(int frame, int shape) => frame >= 0 && frame < _frames.Length ? _frames[frame][shape] : 0f;

    /// <summary>The three shares add up to 1.</summary>
    private static float[] ShapeOf(ReadOnlySpan<short> piece, int sampleRate)
    {
        var shares = new float[Bands.Length];
        for (var b = 0; b < Bands.Length; b++)
        {
            for (var frequency = Bands[b].From; frequency <= Bands[b].To; frequency += 50)
            {
                shares[b] = Math.Max(shares[b], Strength(piece, frequency, sampleRate));
            }

            shares[b] *= Gains[b];
            shares[b] *= shares[b];
        }

        var total = shares.Sum();
        return total <= 0f ? shares : Array.ConvertAll(shares, s => s / total);
    }

    /// <summary>How much of one frequency there is (Goertzel).</summary>
    private static float Strength(ReadOnlySpan<short> piece, float frequency, int sampleRate)
    {
        var turn = 2f * MathF.Cos(2f * MathF.PI * frequency / sampleRate);
        float last = 0f, before = 0f;
        for (var i = 0; i < piece.Length; i++)
        {
            // Fading the edges keeps the other frequencies out
            var window = 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * i / piece.Length);
            (last, before) = (piece[i] / 32768f * window + turn * last - before, last);
        }

        return MathF.Sqrt(Math.Max(last * last + before * before - turn * last * before, 0f));
    }
}
