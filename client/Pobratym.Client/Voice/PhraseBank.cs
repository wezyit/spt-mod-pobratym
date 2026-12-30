using System.Security.Cryptography;
using System.Text;

namespace Pobratym.Client.Voice;

/// <summary>One sentence in one voice.</summary>
/// <param name="Engine">What makes the voice: the same name sounds different from another engine.</param>
/// <param name="Character">Who is speaking, as a name of the game's WildSpawnType or "mate". Null for a voice that is the same for all.</param>
/// <param name="Style">How it is said, in English, for a line that doesn't say it itself.</param>
/// <param name="Accent">Which way of making the foreign accent. 0 for whoever speaks their own language.</param>
public readonly record struct Spoken(string Voice, string Language, string Text, string Engine = Spoken.Local, string? Character = null, string? Style = null, int Accent = 0)
{
    /// <summary>The voices made on the player's PC. They cost nothing.</summary>
    public const string Local = "local";
}

/// <summary>
/// Short sentences already spoken, kept on disk: making one takes seconds, too long for "grenade!".
/// It makes one at a time, the ones that somebody has just needed first. Not for more than one thread.
/// </summary>
/// <param name="speak">Makes the sound, on any thread.</param>
/// <param name="backToMain">Carries an action back to the thread of all the other calls.</param>
public sealed class PhraseBank(string folder, Func<Spoken, Task<(byte[]? Wav, string? Error)>> speak, Action<Action> backToMain)
{
    // One voice may be missing while the others are there: only that one waits before another try
    private const float PauseAfterRefusal = 300f;
    private const float PauseAfterError = 10f;

    private readonly HashSet<string> _ready = Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder, "*.wav").Select(file => Path.GetFileNameWithoutExtension(file)).ToHashSet()
        : [];
    private readonly Queue<Spoken> _urgent = new();
    private readonly HashSet<Spoken> _isUrgent = [];
    private Queue<Spoken> _later = new();
    private bool _working;
    private float _next;
    private readonly Dictionary<(string Voice, string Language), float> _refused = [];

    public string? LastError { get; private set; }

    public VoiceTally Tally { get; } = new();

    public bool Has(Spoken phrase) => _ready.Contains(NameOf(phrase));

    public string PathOf(Spoken phrase) => Path.Combine(folder, NameOf(phrase) + ".wav");

    public void Want(Spoken phrase)
    {
        if (_urgent.Count < 30 && !Has(phrase) && _isUrgent.Add(phrase))
        {
            _urgent.Enqueue(phrase);
        }
    }

    /// <summary>A line that has just been spoken for the player, whole: said again, it costs nothing and starts at once.</summary>
    public async void Keep(Spoken phrase, short[] samples, int sampleRate)
    {
        if (Has(phrase) || samples.Length == 0)
        {
            return;
        }

        try
        {
            await WriteAsync(phrase, Wav.Encode(samples, sampleRate)).ConfigureAwait(false);
            backToMain(() => _ready.Add(NameOf(phrase)));
        }
        catch (Exception e)
        {
            // It will be made again the next time
            backToMain(() => LastError = e.Message);
        }
    }

    /// <summary>What to prepare when there is nothing better to do. The voices have changed, so each one is worth another try.</summary>
    public void WantLater(IEnumerable<Spoken> phrases)
    {
        _later = new Queue<Spoken>(phrases);
        _refused.Clear();
    }

    /// <param name="onlyUrgent">True in a raid, where the processor has other work.</param>
    public void Tick(float now, bool onlyUrgent, float pause)
    {
        if (_working || now < _next || Next(onlyUrgent, now) is not { } phrase)
        {
            return;
        }

        _working = true;
        Make(phrase, now, pause);
    }

    private Spoken? Next(bool onlyUrgent, float now)
    {
        var phrase = Take(_urgent, now) ?? (onlyUrgent ? null : Take(_later, now));
        if (phrase is { } found)
        {
            _isUrgent.Remove(found);
        }

        return phrase;
    }

    private Spoken? Take(Queue<Spoken> queue, float now)
    {
        for (var left = queue.Count; left > 0; left--)
        {
            var phrase = queue.Dequeue();
            if (Has(phrase))
            {
                _isUrgent.Remove(phrase);
                continue;
            }

            if (_refused.GetValueOrDefault((phrase.Voice, phrase.Language), float.MinValue) <= now)
            {
                return phrase;
            }

            // Back in line until that voice is worth another try
            queue.Enqueue(phrase);
        }

        return null;
    }

    private async void Make(Spoken phrase, float now, float pause)
    {
        string? error;
        try
        {
            (var wav, error) = await speak(phrase).ConfigureAwait(false);
            if (wav != null)
            {
                await WriteAsync(phrase, wav).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            error = e.Message;
        }

        backToMain(() =>
        {
            _working = false;
            LastError = error;
            if (error == null)
            {
                Tally.ShoutMade();
                _ready.Add(NameOf(phrase));
                _next = now + pause;
            }
            else
            {
                _next = now + PauseAfterError;
                _refused[(phrase.Voice, phrase.Language)] = now + PauseAfterRefusal;
                Want(phrase);
            }
        });
    }

    private async Task WriteAsync(Spoken phrase, byte[] wav)
    {
        Directory.CreateDirectory(folder);
        // Never leave half a sound behind if the game closes now. The same phrase may be on its way twice
        var partial = $"{PathOf(phrase)}.{Guid.NewGuid():N}.part";
        await File.WriteAllBytesAsync(partial, wav).ConfigureAwait(false);
        File.Move(partial, PathOf(phrase), true);
    }

    private static string NameOf(Spoken phrase) =>
        (phrase.Engine == Spoken.Local ? "" : string.Concat(phrase.Engine.Where(char.IsAsciiLetterOrDigit)) + "-")
        + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(phrase.Engine == Spoken.Local
            ? $"{phrase.Voice}|{phrase.Language}|{phrase.Text}"
            : $"{phrase.Voice}|{phrase.Language}|{phrase.Text}|{phrase.Character}|{phrase.Style}{(phrase.Accent > 0 ? $"|{phrase.Accent}" : "")}")));
}
