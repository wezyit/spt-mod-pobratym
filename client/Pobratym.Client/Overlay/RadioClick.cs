namespace Pobratym.Client.Overlay;

/// <summary>The sound of the radio's button: a short beep when the channel opens, a burst of static when it closes.</summary>
public static class RadioClick
{
    public const int Rate = 24000;

    public static float[] Make(bool open, Random random)
    {
        var sound = new float[Rate * (open ? 90 : 160) / 1000];
        var slow = 0f;
        for (var i = 0; i < sound.Length; i++)
        {
            var at = i / (float)Rate;
            var left = 1f - i / (float)sound.Length;
            slow += (random.NextSingle() * 2f - 1f - slow) * 0.5f;
            var click = at < 0.006f ? slow * (1f - at / 0.006f) : 0f;
            sound[i] = open
                ? click * 0.6f + (at > 0.012f ? MathF.Sin(MathF.Tau * (at < 0.05f ? 1150f : 1500f) * at) * 0.18f * Math.Min(1f, left * 8f) : 0f)
                : click * 0.6f + slow * 0.35f * left * left;
        }

        return sound;
    }
}
