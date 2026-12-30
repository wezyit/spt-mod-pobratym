namespace Pobratym.Client.Overlay;

public enum SignState
{
    Hidden,
    Listening,
    Working,
    Answered,
    Failed,
    News,
    /// <summary>Someone wants something from the player, and is waiting.</summary>
    Asking,
}

/// <summary>
/// What the player sees about the sentence they are saying: which channel is open, whether the microphone hears them, what was
/// understood and who answered. No game object here, so it can be tested.
/// </summary>
public sealed class ChannelSign
{
    /// <summary>Quieter than this for a whole sentence, the microphone is off or the wrong one.</summary>
    public const float Silence = 0.003f;

    private float _until;
    private float _peak;

    public SignState State { get; private set; }
    public bool Radio { get; private set; }
    public string Title { get; private set; } = "";
    public string Text { get; private set; } = "";
    /// <summary>A second line that doesn't change the outcome, such as an AI that doesn't answer.</summary>
    public string Note { get; private set; } = "";
    /// <summary>0 to 1.</summary>
    public float Level { get; private set; }
    /// <summary>What someone is waiting for: it stays under everything else until it is taken away.</summary>
    private (string Title, string Text, string Note)? _asked;
    /// <summary>They won't wait much longer.</summary>
    public bool Urgent { get; private set; }

    /// <summary>It is the first notice after the game starts, which looks different from the others: see <see cref="Welcome"/>.</summary>
    public bool IsWelcome { get; private set; }

    public bool HeardSomething => _peak > Silence;

    public void Listen(bool radio)
    {
        Show(SignState.Listening, radio ? "RADIO · AI COMPAGNI" : "VOCE · A CHI HAI INTORNO", "Parla, poi lascia il tasto.", float.MaxValue);
        Radio = radio;
        Level = _peak = 0f;
    }

    /// <summary>One piece of the recording.</summary>
    public void Hear(short[] chunk)
    {
        if (chunk.Length == 0)
        {
            return;
        }

        var loudness = MathF.Sqrt(chunk.Average(sample => sample / 32768f * (sample / 32768f)));
        _peak = Math.Max(_peak, loudness);
        if (State != SignState.Listening)
        {
            return;
        }

        // Loudness is felt as decibels: from -50, a whisper, to -14, a shout
        Level = loudness <= 0f ? 0f : Math.Clamp((20f * MathF.Log10(loudness) + 50f) / 36f, 0f, 1f);
    }

    /// <summary>With the always-on microphone this is the first thing that shows.</summary>
    public void Transcribe(bool radio, float now)
    {
        Radio = radio;
        Show(SignState.Working, radio ? "RADIO" : "VOCE", "Sto trascrivendo…", now + 20f);
    }

    public void Understood(string text, float now) => Show(SignState.Working, "HO CAPITO", $"«{text}»", now + 20f, "In attesa della risposta…");

    /// <summary>The answer will come anyway, from the ready-made lines.</summary>
    public void Warn(string note) => Note = note;

    public void Answer(string name, string text, float now)
    {
        // Only for the sentence being followed: people also speak by themselves
        if (State == SignState.Working)
        {
            var warning = Note.StartsWith("In attesa", StringComparison.Ordinal) ? "" : Note;
            Show(SignState.Answered, "RISPONDE " + name.ToUpperInvariant(), text, now + (warning.Length > 0 ? 7f : 4f), warning);
        }
    }

    public void Fail(string why, float now) => Show(SignState.Failed, "NON RIUSCITO", why, now + 6f);

    public void Tell(string title, string text, string note, float now)
    {
        if (State is SignState.Hidden or SignState.News)
        {
            Show(SignState.News, title, text, now + 9f, note);
        }
    }

    /// <summary>What is on the sign now is the first notice after the game starts.</summary>
    public void Welcome() => IsWelcome = State is SignState.News or SignState.Failed;

    /// <summary>Like <see cref="Tell"/>, for what makes the rest useless: it looks like a failure and stays longer.</summary>
    public void Alert(string title, string text, string note, float now)
    {
        if (State is SignState.Hidden or SignState.News)
        {
            Show(SignState.Failed, title, text, now + 20f, note);
        }
    }

    /// <summary>To be called again while the time goes by.</summary>
    public void Ask(string title, string text, string note, bool urgent)
    {
        _asked = (title, text, note);
        Urgent = urgent;
        // The words of whoever asks are in the subtitles too: how to do it matters more
        if (State is SignState.Hidden or SignState.Asking or SignState.Answered or SignState.News)
        {
            Hide();
        }
    }

    public void StopAsking()
    {
        _asked = null;
        if (State == SignState.Asking)
        {
            Hide();
        }
    }

    /// <summary>
    /// How something that the player has just asked for went. It covers what someone is waiting for only for a moment, and never the
    /// sentence being said.
    /// </summary>
    public void Report(bool ok, string title, string text, string note, float now)
    {
        if (State is not (SignState.Listening or SignState.Working))
        {
            Show(ok ? SignState.Answered : SignState.Failed, title, text, now + 5f, note);
        }
    }

    /// <summary>Good news that must be seen at once.</summary>
    public void Confirm(string title, string text, float now)
    {
        _asked = null;
        if (State is not (SignState.Listening or SignState.Working))
        {
            Show(SignState.Answered, title, text, now + 5f);
        }
    }

    public void Hide()
    {
        if (_asked is var (title, text, note))
        {
            Show(SignState.Asking, title, text, float.MaxValue, note);
        }
        else
        {
            State = SignState.Hidden;
            IsWelcome = false;
        }
    }

    /// <summary>For the end of a raid.</summary>
    public void Clear()
    {
        _asked = null;
        Hide();
    }

    public void Tick(float now)
    {
        if (State != SignState.Hidden && now > _until)
        {
            Hide();
        }
    }

    private void Show(SignState state, string title, string text, float until, string note = "") =>
        (State, Title, Text, _until, Note, IsWelcome) = (state, title, text, until, note, false);
}
