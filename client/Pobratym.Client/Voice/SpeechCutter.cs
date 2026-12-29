namespace Pobratym.Client.Voice;

/// <summary>Cuts a continuous stream of 100 ms chunks into sentences, for playing without holding a key.</summary>
public sealed class SpeechCutter(Func<float> threshold, int maxChunks)
{
    private const int StartChunks = 2;
    private const int EndChunks = 8;
    private const int MinVoicedChunks = 4;
    private readonly List<short[]> _chunks = [];
    private int _voiced;
    private int _loudInARow;
    private int _quietInARow;
    private bool _speaking;

    /// <summary>Returns the whole sentence when the chunk ends one, otherwise null.</summary>
    public short[]? Add(short[] chunk)
    {
        var loud = Wav.Loudness(chunk) >= threshold();
        _chunks.Add(chunk);
        _loudInARow = loud ? _loudInARow + 1 : 0;
        _quietInARow = loud ? 0 : _quietInARow + 1;
        _voiced += loud ? 1 : 0;

        if (!_speaking)
        {
            _speaking = _loudInARow >= StartChunks;
            if (!_speaking && _chunks.Count > StartChunks + 1)
            {
                // Keep only the moment before the voice starts, so the first syllable is not lost
                _voiced -= Wav.Loudness(_chunks[0]) >= threshold() ? 1 : 0;
                _chunks.RemoveAt(0);
            }

            return null;
        }

        if (_quietInARow < EndChunks && _chunks.Count < maxChunks)
        {
            return null;
        }

        var sentence = _voiced >= MinVoicedChunks ? _chunks.SelectMany(c => c).ToArray() : null;
        Reset();
        return sentence;
    }

    public void Reset()
    {
        _chunks.Clear();
        _voiced = _loudInARow = _quietInARow = 0;
        _speaking = false;
    }
}
