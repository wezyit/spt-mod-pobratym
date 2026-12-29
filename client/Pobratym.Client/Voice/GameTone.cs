namespace Pobratym.Client.Voice;

/// <summary>
/// Gives a generated voice the balance and the level of the game's recordings, piece by piece.
/// The numbers come from measuring the phrases of seven of the game's characters against each engine: see <see cref="Curve.For"/>.
/// All of them vary in loudness about as much as the originals, or less, so they need no compression.
/// </summary>
public sealed class GameTone(int rate, string engine = Spoken.Local)
{
    /// <summary>The usual loudness of the game's shouted phrases while someone is speaking, before the volume of each phrase: -21 dB.</summary>
    private const float Level = 0.089f;
    private const float MostGain = 2.5f;

    /// <summary>Decibels to add below 260 Hz, around 1.9 kHz and above 4 kHz.</summary>
    private readonly record struct Curve(float Low, float Presence, float High)
    {
        public static Curve For(string engine) => engine switch
        {
            // Boomy and dull
            Spoken.Local => new(-7.5f, 5f, 0f),
            // Deep on purpose, which is their menace: only half of what the originals would ask. Brighter than a game recording
            _ when engine.StartsWith("elevenlabs", StringComparison.OrdinalIgnoreCase) => new(-3.5f, 0f, -6f),
            _ when engine.StartsWith("gemini", StringComparison.OrdinalIgnoreCase) => new(0f, 0f, -7f),
            _ => default,
        };
    }

    private readonly Filter _boom = Filter.Shelf(rate, 260f, Curve.For(engine).Low, false);
    private readonly Filter _presence = Filter.Peak(rate, 1900f, Curve.For(engine).Presence, 0.8f);
    private readonly Filter _hiss = Filter.Shelf(rate, 4000f, Curve.For(engine).High, true);
    private double _energy;
    private long _spoken;
    private float _loudest;
    private float _gain;

    public short[] Add(short[] samples)
    {
        var toned = new float[samples.Length];
        for (var i = 0; i < samples.Length; i++)
        {
            toned[i] = _hiss.Pass(_presence.Pass(_boom.Pass(samples[i] / 32768f)));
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

        public static Filter Shelf(int rate, float frequency, float decibels, bool high)
        {
            var (a, cos, sin) = Of(rate, frequency, decibels);
            // Seen from the other end of the scale, a high shelf is a low one
            cos = high ? -cos : cos;
            var turn = high ? -1f : 1f;
            var slope = sin / MathF.Sqrt(2f) * 2f * MathF.Sqrt(a);
            return new Filter(
                a * (a + 1f - (a - 1f) * cos + slope), turn * 2f * a * (a - 1f - (a + 1f) * cos), a * (a + 1f - (a - 1f) * cos - slope),
                a + 1f + (a - 1f) * cos + slope, turn * -2f * (a - 1f + (a + 1f) * cos), a + 1f + (a - 1f) * cos - slope);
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
