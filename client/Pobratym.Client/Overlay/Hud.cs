using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace Pobratym.Client.Overlay;

/// <summary>Draws the sign at the bottom of the screen and plays the radio's clicks. Without it the mod works all the same.</summary>
internal static class Hud
{
    private const float SignWidth = 560f;
    private const float SignHeight = 104f;
    private const int Bars = 24;

    private static Sheet? _sheet;
    private static Welcome? _welcome;
    private static float _screenWidth;
    private static float _nextTry;
    private static bool _broken;
    private static Image? _edge;
    private static TextMeshProUGUI? _title;
    private static TextMeshProUGUI? _text;
    private static TextMeshProUGUI? _note;
    private static readonly List<Image> Meter = [];
    private static GameObject? _speaker;
    private static AudioSource? _source;
    private static AudioClip? _open;
    private static AudioClip? _close;

    public static ChannelSign Sign { get; } = new();

    /// <summary>False when what is on the sign would not be seen.</summary>
    public static bool Works => _sheet != null && !_broken;

    public static void Tick()
    {
        Sign.Tick(Time.unscaledTime);
        if (_broken)
        {
            return;
        }

        try
        {
            if (Sign.IsWelcome && Prepare())
            {
                _sheet!.Visible = false;
                _welcome ??= new Welcome(Sign);
                return;
            }

            _welcome?.Dispose();
            _welcome = null;
            if (Sign.State == SignState.Hidden)
            {
                if (_sheet != null)
                {
                    _sheet.Visible = false;
                }
                else
                {
                    // Ready before it is needed
                    Prepare();
                }

                return;
            }

            if (Prepare())
            {
                Draw();
            }
        }
        catch (Exception e)
        {
            // Once: everything else goes on, and errors go to the game's own notices
            _broken = true;
            Plugin.Logger.LogError($"The sign can't be drawn: {e}");
        }
    }

    public static void Click(bool open)
    {
        try
        {
            if (_source == null)
            {
                _speaker = new GameObject("Pobratym radio");
                Object.DontDestroyOnLoad(_speaker);
                _source = _speaker.AddComponent<AudioSource>();
                _source.spatialBlend = 0f;
                _open = Clip(true);
                _close = Clip(false);
            }

            _source.PlayOneShot(open ? _open : _close, Plugin.Settings.VoiceVolume.Value * 0.6f);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"No radio click: {e.Message}");
        }
    }

    private static AudioClip Clip(bool open)
    {
        var samples = RadioClick.Make(open, Random.Shared);
        var clip = AudioClip.Create("Pobratym click", samples.Length, 1, RadioClick.Rate, false);
        clip.SetData(samples, 0);
        // The game throws away what nobody seems to use when it changes scene
        clip.hideFlags = HideFlags.HideAndDontSave;
        return clip;
    }

    private static bool Prepare()
    {
        if (_sheet != null && Mathf.Approximately(_screenWidth, Sheet.Width))
        {
            return true;
        }

        if (_sheet == null)
        {
            if (Time.unscaledTime < _nextTry)
            {
                return false;
            }

            _nextTry = Time.unscaledTime + 2f;
        }

        if (!Sheet.IsPossible)
        {
            return false;
        }

        _sheet?.Dispose();
        Meter.Clear();
        _screenWidth = Sheet.Width;
        _sheet = new Sheet("sign", 30000);
        var x = (_screenWidth - SignWidth) / 2f;
        const float y = 850f;
        _sheet.Box(x, y, SignWidth, SignHeight, Sheet.Ground);
        _edge = _sheet.Box(x, y, 5f, SignHeight, Sheet.Khaki);
        _title = _sheet.Text(x + 22f, y + 10f, 320f, 24f, "", 18f, Sheet.Khaki);
        _text = _sheet.Text(x + 22f, y + 36f, SignWidth - 44f, 34f, "", 23f, Sheet.Ink);
        _note = _sheet.Text(x + 22f, y + 72f, SignWidth - 44f, 24f, "", 17f, Sheet.Muted);
        for (var i = 0; i < Bars; i++)
        {
            Meter.Add(_sheet.Box(x + SignWidth - 22f - (Bars - i) * 8f, y + 13f, 5f, 16f, Sheet.Line));
        }

        _sheet.Visible = false;
        return true;
    }

    private static void Draw()
    {
        var color = Sign.State switch
        {
            SignState.Failed => Sheet.Bad,
            SignState.Asking when Sign.Urgent => Sheet.Bad,
            SignState.Answered => Sheet.Good,
            SignState.Listening when !Sign.Radio => Sheet.Ink,
            _ => Sheet.Khaki,
        };
        _edge!.color = color;
        _title!.color = color;
        Set(_title, Sign.Title);
        Set(_text!, Sign.Text);
        Set(_note!, Sign.Note);
        var listening = Sign.State == SignState.Listening;
        for (var i = 0; i < Bars; i++)
        {
            Meter[i].enabled = listening;
            Meter[i].color = i < Sign.Level * Bars ? color : Sheet.Line;
        }

        _sheet!.Visible = true;
    }

    private static void Set(TextMeshProUGUI label, string text)
    {
        // Comparing is cheaper than laying out the same letters at every frame
        if (label.text != text)
        {
            label.text = text;
        }
    }
}
