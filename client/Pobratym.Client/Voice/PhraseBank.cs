using System.Security.Cryptography;
using System.Text;

namespace Pobratym.Client.Voice;

/// <summary>One sentence in one voice.</summary>
public readonly record struct Spoken(string Voice, string Language, string Text);

/// <summary>
/// Short sentences already spoken, kept on disk: making one takes seconds, too long for "grenade!".
/// It makes one at a time, the ones that somebody has just needed first. Not for more than one thread.
/// </summary>
/// <param name="speak">Makes the sound, on any thread.</param>
/// <param name="backToMain">Carries an action back to the thread of all the other calls.</param>
public sealed class PhraseBank(string folder, Func<Spoken, Task<(byte[]? Wav, string? Error)>> speak, Action<Action> backToMain)
{
    // The voices may be missing or the server busy: no point in asking again at once
    private const float PauseAfterError = 60f;

    private readonly HashSet<string> _ready = Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder, "*.wav").Select(file => Path.GetFileNameWithoutExtension(file)).ToHashSet()
        : [];
    private readonly Queue<Spoken> _urgent = new();
    private readonly HashSet<Spoken> _isUrgent = [];
    private Queue<Spoken> _later = new();
    private bool _working;
    private float _next;

    public string? LastError { get; private set; }

    public bool Has(Spoken phrase) => _ready.Contains(NameOf(phrase));

    public string PathOf(Spoken phrase) => Path.Combine(folder, NameOf(phrase) + ".wav");

    public void Want(Spoken phrase)
    {
        if (_urgent.Count < 30 && !Has(phrase) && _isUrgent.Add(phrase))
        {
            _urgent.Enqueue(phrase);
        }
    }

    /// <summary>What to prepare when there is nothing better to do.</summary>
    public void WantLater(IEnumerable<Spoken> phrases) => _later = new Queue<Spoken>(phrases);

    /// <param name="onlyUrgent">True in a raid, where the processor has other work.</param>
    public void Tick(float now, bool onlyUrgent, float pause)
    {
        if (_working || now < _next || Next(onlyUrgent) is not { } phrase)
        {
            return;
        }

        _working = true;
        Make(phrase, now, pause);
    }

    private Spoken? Next(bool onlyUrgent)
    {
        while (_urgent.TryDequeue(out var phrase))
        {
            _isUrgent.Remove(phrase);
            if (!Has(phrase))
            {
                return phrase;
            }
        }

        while (!onlyUrgent && _later.TryDequeue(out var phrase))
        {
            if (!Has(phrase))
            {
                return phrase;
            }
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
                Directory.CreateDirectory(folder);
                // Never leave half a sound behind if the game closes now
                var partial = PathOf(phrase) + ".part";
                await File.WriteAllBytesAsync(partial, wav).ConfigureAwait(false);
                File.Move(partial, PathOf(phrase), true);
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
                _ready.Add(NameOf(phrase));
                _next = now + pause;
            }
            else
            {
                _next = now + PauseAfterError;
                Want(phrase);
            }
        });
    }

    private static string NameOf(Spoken phrase) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{phrase.Voice}|{phrase.Language}|{phrase.Text}")));
}
