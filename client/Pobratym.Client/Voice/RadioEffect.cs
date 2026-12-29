namespace Pobratym.Client.Voice;

/// <summary>Makes a voice sound like a cheap two-way radio: narrow, a little distorted, in a bed of static.</summary>
public static class RadioEffect
{
    private const float Low = 400f;
    private const float High = 2800f;
    private const float Static = 0.02f;

    public static PcmSound Apply(PcmSound voice, Random random)
    {
        var rate = voice.SampleRate;
        // The other end opens the channel before speaking and closes it after
        var before = rate * 12 / 100;
        var after = rate * 18 / 100;
        var result = new short[before + voice.Samples.Length + after];

        var loudest = Math.Max(voice.Samples.Max(s => Math.Abs((int)s)) / 32768f, 0.05f);
        var microphone = new Band(rate);
        var speaker = new Band(rate);
        var staticBand = new Band(rate);
        var crackle = 0f;
        for (var i = 0; i < result.Length; i++)
        {
            var at = i - before;
            var sample = at >= 0 && at < voice.Samples.Length ? voice.Samples[at] / 32768f / loudest : 0f;
            // Twice through the filter, with the distortion of a small amplifier in between
            var spoken = speaker.Pass(MathF.Tanh(microphone.Pass(sample) * 4f)) * 0.9f;

            // Now and then the signal gets worse for an instant
            crackle = random.NextSingle() < 3f / rate ? 1f : crackle * (1f - 25f / rate);
            var noise = staticBand.Pass(random.NextSingle() * 2f - 1f) * (Static + 0.08f * crackle);

            // The click of the button, at both ends
            var edge = Math.Min(i, result.Length - 1 - i) / (float)rate;
            var click = edge < 0.012f ? (random.NextSingle() * 2f - 1f) * 0.25f * (1f - edge / 0.012f) : 0f;
            result[i] = (short)(Math.Clamp(spoken + noise * 2f + click, -1f, 1f) * short.MaxValue);
        }

        return new PcmSound(result, rate);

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
