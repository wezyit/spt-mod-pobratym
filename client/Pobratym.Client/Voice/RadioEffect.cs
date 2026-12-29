namespace Pobratym.Client.Voice;

/// <summary>Makes a voice sound like a cheap two-way radio: narrow, a little distorted, in a bed of static. It takes a sentence piece by piece.</summary>
public sealed class RadioEffect(int rate, Random random)
{
    private const float Low = 400f;
    private const float High = 2800f;
    private const float Static = 0.02f;

    private readonly Band _microphone = new(rate);
    private readonly Band _speaker = new(rate);
    private readonly Band _static = new(rate);
    private float _loudest = 0.05f;
    private float _crackle;
    private bool _open;

    public static PcmSound Apply(PcmSound voice, Random random)
    {
        var radio = new RadioEffect(voice.SampleRate, random);
        return new PcmSound([.. radio.Add(voice.Samples), .. radio.End()], voice.SampleRate);
    }

    public short[] Add(short[] samples)
    {
        _loudest = Math.Max(_loudest, samples.Length == 0 ? 0f : samples.Max(s => Math.Abs((int)s)) / 32768f);
        // The other end opens the channel before speaking and closes it after
        var before = _open ? 0 : rate * 12 / 100;
        _open = true;
        var result = new short[before + samples.Length];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = Pass(i < before ? 0f : samples[i - before] / 32768f / _loudest, before > 0 ? i : rate);
        }

        return result;
    }

    public short[] End()
    {
        var result = new short[rate * 18 / 100];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = Pass(0f, result.Length - 1 - i);
        }

        return result;
    }

    /// <param name="edge">Samples from the nearest end of the call.</param>
    private short Pass(float sample, int edge)
    {
        // Twice through the filter, with the distortion of a small amplifier in between
        var spoken = _speaker.Pass(MathF.Tanh(_microphone.Pass(sample) * 4f)) * 0.9f;

        // Now and then the signal gets worse for an instant
        _crackle = random.NextSingle() < 3f / rate ? 1f : _crackle * (1f - 25f / rate);
        var noise = _static.Pass(random.NextSingle() * 2f - 1f) * (Static + 0.08f * _crackle);

        // The click of the button, at both ends
        var time = edge / (float)rate;
        var click = time < 0.012f ? (random.NextSingle() * 2f - 1f) * 0.25f * (1f - time / 0.012f) : 0f;
        return (short)(Math.Clamp(spoken + noise * 2f + click, -1f, 1f) * short.MaxValue);
    }

    /// <summary>Lets through only what a radio carries.</summary>
    private sealed class Band(int rate)
    {
        private readonly float _lowPass = 1f - MathF.Exp(-MathF.Tau * High / rate);
        private readonly float _highPass = 1f - MathF.Exp(-MathF.Tau * Low / rate);
        private float _low1, _low2, _slow1, _slow2;

        public float Pass(float sample)
        {
            _low1 += (sample - _low1) * _lowPass;
            _low2 += (_low1 - _low2) * _lowPass;
            _slow1 += (_low2 - _slow1) * _highPass;
            var high = _low2 - _slow1;
            _slow2 += (high - _slow2) * _highPass;
            return high - _slow2;
        }
    }
}
