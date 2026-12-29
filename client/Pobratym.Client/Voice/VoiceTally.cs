namespace Pobratym.Client.Voice;

/// <summary>How many lines a raid has paid for, and how many it has taken from the recordings. Only for the main thread.</summary>
public sealed class VoiceTally
{
    private int _reused, _kept, _once, _shoutsReused, _shoutsMade;

    public void Reused() => _reused++;

    /// <param name="keep">False for words that nobody will say again.</param>
    public void New(bool keep)
    {
        if (keep)
        {
            _kept++;
        }
        else
        {
            _once++;
        }
    }

    public void ShoutReused() => _shoutsReused++;

    public void ShoutMade() => _shoutsMade++;

    public void Reset() => (_reused, _kept, _once, _shoutsReused, _shoutsMade) = (0, 0, 0, 0, 0);

    public override string ToString() =>
        $"Voices of this raid: lines {_reused} from the recordings, {_kept} new and recorded, {_once} new for once only; shouts {_shoutsReused} from the recordings, {_shoutsMade} recorded now";
}
