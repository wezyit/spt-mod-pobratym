using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace Pobratym;

/// <summary>A line to be spoken.</summary>
/// <param name="Text">May hold directions in brackets: see <see cref="SpokenText"/>.</param>
/// <param name="Voice">A name of <see cref="NpcVoice"/>; without it, somebody who speaks the language as their own.</param>
/// <param name="Style">How to say a line that has no directions of its own.</param>
/// <param name="Character">See <see cref="VoiceCast.Manner"/>.</param>
/// <param name="Hurry">False for lines prepared in advance.</param>
public sealed record NpcLine(string Text, string Language, string? Voice = null, float Speed = 1, string? Style = null, string? Character = null, bool Hurry = true);

/// <summary>Gives every line its voice: from the online service that the player has chosen or, without it or when it fails, from the PC.</summary>
public sealed class NpcSpeaker(VoiceClient local)
{
    /// <summary>Lines that come back often are paid for once.</summary>
    private const int MaxRemembered = 100;
    private const int LongestRemembered = 80;

    private readonly OnlineVoice _online = new();
    private readonly PriorityGate _background = new();
    private readonly ConcurrentDictionary<string, SpokenPiece[]> _remembered = new();
    private (string Service, DateTime Until) _paused;

    /// <summary>The online service has a key and has not just failed.</summary>
    public bool OnlineWorks(ModConfig config) => config.VoiceOnline && !(_paused.Service == Service(config) && DateTime.UtcNow < _paused.Until);

    public bool IsReady(ModConfig config, NpcVoice voice) => config.VoiceOnline || VoiceClient.IsReady(voice);

    /// <summary>Told when a line had to fall back to the PC, and why.</summary>
    public event Action<string>? Failed;

    /// <summary>Before a line that is about to come.</summary>
    public Task ConnectAsync(ModConfig config) => !Power.Off && OnlineWorks(config) ? _online.ConnectAsync(config) : Task.CompletedTask;

    /// <summary>Asks the service for a line without falling back: tells if key and address are right.</summary>
    /// <returns>A WAV.</returns>
    public async Task<byte[]> TryOnlineAsync(ModConfig config, NpcLine line, CancellationToken stop = default)
    {
        if (config.VoiceKey.Length == 0)
        {
            throw new AiException("Manca la chiave per le voci.");
        }

        var voice = VoiceClient.Find(line.Voice, line.Language);
        try
        {
            return await JoinAsync(_online.SpeakAsync(config, voice, SpokenText.Read(line.Text, line.Style), line.Language, line.Character, stop));
        }
        catch (OnlineVoiceException e)
        {
            throw new AiException(e.Message, e);
        }
    }

    /// <summary>The whole line as a WAV.</summary>
    public Task<byte[]> SpeakAsync(ModConfig config, NpcLine line, VoiceTimes? times = null, CancellationToken stop = default) => JoinAsync(SpeakPiecesAsync(config, line, times, stop));

    /// <summary>The line a piece at a time, all at the same rate.</summary>
    public async IAsyncEnumerable<SpokenPiece> SpeakPiecesAsync(ModConfig config, NpcLine line, VoiceTimes? times = null, [EnumeratorCancellation] CancellationToken stop = default)
    {
        Power.Require();
        var voice = VoiceClient.Find(line.Voice, line.Language);
        var text = SpokenText.Read(line.Text, line.Style);
        if (text.Plain.Length == 0)
        {
            throw new AiException("Il testo è vuoto.");
        }

        if (OnlineWorks(config))
        {
            var key = string.Join('|', Service(config), voice.Name, line.Language, line.Character, text.Style, text.Marked);
            times?.Start(config.Voice.ToString(), false);
            if (_remembered.TryGetValue(key, out var known))
            {
                foreach (var piece in known)
                {
                    times?.Add(piece);
                    yield return piece;
                }

                yield break;
            }

            var spoken = new List<SpokenPiece>();
            if (!line.Hurry)
            {
                // Accounts may only ask for a few lines at once: those that somebody is waiting for need the room
                await _background.EnterAsync(false, stop);
            }

            try
            {
                await using var pieces = _online.SpeakAsync(config, voice, text, line.Language, line.Character, stop).GetAsyncEnumerator(stop);
                while (await NextAsync(pieces, config, spoken.Count > 0))
                {
                    spoken.Add(pieces.Current);
                    times?.Add(pieces.Current);
                    yield return pieces.Current;
                }
            }
            finally
            {
                if (!line.Hurry)
                {
                    _background.Leave();
                }
            }

            if (spoken.Count > 0)
            {
                // The plugin keeps on disk what it prepares in advance
                if (line.Hurry && text.Plain.Length <= LongestRemembered)
                {
                    if (_remembered.Count >= MaxRemembered)
                    {
                        _remembered.Clear();
                    }

                    _remembered[key] = [.. spoken];
                }

                yield break;
            }
        }

        await foreach (var piece in local.SpeakPiecesAsync(text.Plain, line.Language, voice.Name, line.Speed, line.Hurry, times, stop))
        {
            yield return piece;
        }
    }

    /// <summary>The next piece from the service. False when there are no more, or when it failed before the first.</summary>
    private async Task<bool> NextAsync(IAsyncEnumerator<SpokenPiece> pieces, ModConfig config, bool started)
    {
        try
        {
            return await pieces.MoveNextAsync();
        }
        catch (OnlineVoiceException e)
        {
            _paused = (Service(config), DateTime.UtcNow + e.Pause);
            VoiceBill.Fail(e.Message);
            Failed?.Invoke(e.Message);
            // Half a line can't go on with another voice
            return started ? throw new AiException(e.Message, e) : false;
        }
    }

    private static async Task<byte[]> JoinAsync(IAsyncEnumerable<SpokenPiece> pieces)
    {
        var all = new List<SpokenPiece>();
        await foreach (var piece in pieces)
        {
            all.Add(piece);
        }

        return WavFile.Write([.. all.SelectMany(piece => piece.Samples)], all[0].SampleRate);
    }

    private static string Service(ModConfig config) => $"{config.Voice}|{config.VoiceUrl}|{config.VoiceModel}|{config.VoiceKey.GetHashCode()}";
}
