namespace Pobratym.Client.Voice;

/// <summary>
/// Gives a generated voice the balance and the level of the game's recordings, piece by piece.
/// The numbers come from measuring the phrases of seven of the game's characters against ours: ours had about 7 dB too much
/// below 250 Hz and 4 dB too little around 2 kHz. Ours vary in loudness less than the originals, so they need no compression.
/// </summary>
public sealed class GameTone(int rate)
{
    /// <summary>The usual loudness of the game's shouted phrases while someone is speaking, before the volume of each phrase: -21 dB.</summary>
    private const float Level = 0.089f;
    private const float MostGain = 2.5f;

    private readonly Filter _boom = Filter.LowShelf(rate, 260f, -7.5f);
    private readonly Filter _presence = Filter.Peak(rate, 1900f, 5f, 0.8f);
    private double _energy;
    private long _spoken;
    private float _loudest;
    private float _gain;

    public short[] Add(short[] samples)
    {
        var toned = new float[samples.Length];
        for (var i = 0; i < samples.Length; i++)
        {
            toned[i] = _presence.Pass(_boom.Pass(samples[i] / 32768f));
        }

        Measure(toned);
        var target = _spoken == 0 ? 1f : Math.Clamp(Level / (float)Math.Sqrt(_energy / _spoken), 1f / MostGain, MostGain);
        _gain = _gain == 0f ? target : _gain;
        // Slowly, or a change of level between two pieces would be heard
        var pace = 1f - MathF.Exp(-1f / (0.15f * rate));
        var result = new short[samples.Length];
        for (var i = 0; i < toned.Length; i++)
        {
            _gain += (target - _gain) * pace;
            result[i] = (short)(Soften(toned[i] * _gain) * short.MaxValue);
        }

        return result;
    }

    /// <summary>Only where someone is speaking: the pauses would make a slow speaker louder.</summary>
    private void Measure(float[] samples)
    {
        var step = Math.Max(1, rate / 50);
        for (var at = 0; at < samples.Length; at += step)
        {
            var count = Math.Min(step, samples.Length - at);
            var energy = 0.0;
            for (var i = at; i < at + count; i++)
            {
                energy += samples[i] * samples[i];
            }

            var level = (float)Math.Sqrt(energy / count);
            _loudest = Math.Max(_loudest, level);
            if (level > 0.003f && level > _loudest * 0.03f)
            {
                _energy += energy;
                _spoken += count;
            }
        }
    }

    /// <summary>Rounds the peaks instead of cutting them.</summary>
    private static float Soften(float sample)
    {
        const float knee = 0.7f;
        var size = Math.Abs(sample);
        return size <= knee ? sample : MathF.Sign(sample) * (knee + (1f - knee) * MathF.Tanh((size - knee) / (1f - knee)));
    }

    /// <summary>The usual second-order filters, from Robert Bristow-Johnson's formulas.</summary>
    private sealed class Filter(float b0, float b1, float b2, float a0, float a1, float a2)
    {
        private float _first, _second;

        public static Filter LowShelf(int rate, float frequency, float decibels)
        {
            var (a, cos, sin) = Of(rate, frequency, decibels);
            var slope = sin / MathF.Sqrt(2f) * 2f * MathF.Sqrt(a);
            return new Filter(
                a * (a + 1f - (a - 1f) * cos + slope), 2f * a * (a - 1f - (a + 1f) * cos), a * (a + 1f - (a - 1f) * cos - slope),
                a + 1f + (a - 1f) * cos + slope, -2f * (a - 1f + (a + 1f) * cos), a + 1f + (a - 1f) * cos - slope);
        }

        public static Filter Peak(int rate, float frequency, float decibels, float q)
        {
            var (a, cos, sin) = Of(rate, frequency, decibels);
            var alpha = sin / (2f * q);
            return new Filter(1f + alpha * a, -2f * cos, 1f - alpha * a, 1f + alpha / a, -2f * cos, 1f - alpha / a);
        }

        public float Pass(float sample)
        {
            var result = b0 / a0 * sample + _first;
            _first = b1 / a0 * sample - a1 / a0 * result + _second;
            _second = b2 / a0 * sample - a2 / a0 * result;
            return result;
        }

        private static (float A, float Cos, float Sin) Of(int rate, float frequency, float decibels)
        {
            var w = MathF.Tau * Math.Min(frequency, rate * 0.45f) / rate;
            return (MathF.Pow(10f, decibels / 40f), MathF.Cos(w), MathF.Sin(w));
        }
    }
}
