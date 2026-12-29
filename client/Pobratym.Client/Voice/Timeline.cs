namespace Pobratym.Client.Voice;

/// <summary>
/// Where each piece of a sentence goes in its clip when it arrives while the previous ones are already playing.
/// A late piece goes after the point being heard, so it is never skipped, and leaves a short silence.
/// </summary>
public sealed class Timeline(int sampleRate)
{
    // The sound card has already taken what comes in the next instants
    private readonly int _margin = sampleRate / 10;
    private readonly List<(int At, int Silence)> _gaps = [];

    /// <summary>Samples from the start to the end of the last piece.</summary>
    public int Length { get; private set; }

    /// <param name="heard">The sample being played, or -1 before the start.</param>
    /// <returns>Where to write the piece.</returns>
    public int Add(int count, int heard)
    {
        var at = heard < 0 ? Length : Math.Max(Length, heard + _margin);
        if (at > Length)
        {
            _gaps.Add((at, at - Length));
        }

        Length = at + count;
        return at;
    }

    /// <summary>The same moment, in a sentence without the silences.</summary>
    public float Spoken(float seconds) => seconds - _gaps.Where(gap => gap.At <= seconds * sampleRate).Sum(gap => gap.Silence) / (float)sampleRate;
}
