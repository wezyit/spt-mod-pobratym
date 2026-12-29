using Audio.SpatialSystem;
using EFT;
using Pobratym.Client.Lips;
using Pobratym.Client.Voice;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Pobratym.Client.Raid;

/// <summary>
/// One sentence said by someone in the raid: aloud from their head, or in the player's ear by radio.
/// It can start before the end of the sentence has arrived. Only for the main thread.
/// </summary>
internal sealed class ScavVoice : IDisposable
{
    private const float Earshot = 60f;
    private static bool _told;

    private readonly Player _who;
    private readonly bool _inEar;
    private readonly float _pitch;
    private readonly AudioClip _clip;
    private readonly GameObject _place;
    private readonly Timeline _timeline;
    private readonly int _rate;
    private BetterSource? _game;
    private int? _walls;
    private AudioSource? _source;
    private ScavMouth? _mouth;
    private MouthTrack? _track;
    private bool _triedMouth;
    private bool _complete;
    private bool _disposed;
    private float _startedAt;

    /// <param name="seconds">At least as long as the sentence can be.</param>
    public ScavVoice(Player who, int rate, float seconds, float pitch, bool radio, bool isAnswer, bool isFiller = false)
    {
        (_who, _rate, _pitch, IsAnswer, IsFiller) = (who, rate, pitch, isAnswer, isFiller);
        _inEar = radio || who.IsYourPlayer;
        _timeline = new Timeline(rate);
        _clip = AudioClip.Create("Pobratym", Math.Max(1, (int)(seconds * rate)), 1, rate, false);
        _place = new GameObject("Pobratym voice");
        _place.transform.SetParent(who.PlayerBones.Head.Original, false);
    }

    /// <summary>An answer to the player: the game's small talk can't interrupt it.</summary>
    public bool IsAnswer { get; }
    /// <summary>Only a word while the real answer is on its way.</summary>
    public bool IsFiller { get; }
    public int SampleRate => _rate;
    private bool HasStarted => _source != null;

    /// <param name="track">The mouth for the whole sentence so far. Null for a voice whose mouth can't be seen.</param>
    public void Add(PcmSound piece, MouthTrack? track)
    {
        if (_disposed)
        {
            return;
        }

        _track = track ?? _track;
        var at = _timeline.Add(piece.Samples.Length, HasStarted ? (int)(_source!.time * _rate) : -1);
        var room = Math.Min(piece.Samples.Length, _clip.samples - at);
        if (room > 0)
        {
            _clip.SetData(Array.ConvertAll(piece.Samples[..room], s => s / 32768f), at);
        }
    }

    /// <summary>Nothing more will arrive.</summary>
    public void Complete() => _complete = true;

    public void Start()
    {
        if (_disposed || HasStarted)
        {
            return;
        }

        _startedAt = Time.time;
        try
        {
            StartInGame();
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The game's audio refuses this voice, I play it without: {e}");
            GiveBack();
        }

        if (_source == null)
        {
            StartPlain();
        }
    }

    /// <summary>False when the sentence is over or whoever was saying it is dead.</summary>
    public bool Tick()
    {
        if (_who == null || _who.HealthController is not { IsAlive: true } || _source == null)
        {
            return false;
        }

        if (_game != null && Time.time - _startedAt < 0.5f && (_source.clip != _clip || (!_source.isPlaying && _source.time <= 0f)))
        {
            // Accepted, but never played: the player must hear it anyway
            Plugin.Logger.LogWarning("The game's audio didn't play a voice, I play it without");
            GiveBack();
            StartPlain();
        }

        // The game lends its sources around: once it holds something else, it is no longer ours
        var lost = _game != null && _source.clip != _clip;
        if (lost || !_source.isPlaying || (_complete && _source.time * _rate >= _timeline.Length))
        {
            _game = lost ? null : _game;
            return false;
        }

        if (_game != null)
        {
            _game.transform.position = _place.transform.position;
        }

        MoveMouth(_timeline.Spoken(_source.time));
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _mouth?.Dispose();
        GiveBack();
        if (_place != null)
        {
            Object.Destroy(_place);
        }

        Object.Destroy(_clip);
    }

    /// <summary>As the game plays its own voices: its volumes and headsets, the distance, the walls in between and the echo of the room.</summary>
    private void StartInGame()
    {
        var audio = MonoBehaviourSingleton<BetterAudio>.Instance;
        if (audio == null)
        {
            return;
        }

        _game = audio.GetSource(_inEar ? BetterAudio.AudioSourceGroupType.Nonspatial : BetterAudio.AudioSourceGroupType.Speech, true, true, false, EAudioCullingMode.None);
        if (_game == null || _game.Source1 == null)
        {
            GiveBack();
            return;
        }

        var volume = Plugin.Settings.VoiceVolume.Value;
        _game.transform.position = _place.transform.position;
        _game.SetPitch(_pitch);
        if (!_inEar)
        {
            // Better headphones hear further
            _game.SetRolloff(Earshot * Math.Clamp(audio.ProtagonistHearing, 1f, 2f));
            _game.SetSpatialBlend(1f);
            var space = MonoBehaviourSingleton<SpatialAudioSystem>.Instance;
            if (space != null)
            {
                _walls = space.ProcessSourceOcclusion(_place, _game, EOcclusionTest.ContinuousPropagated, Vector3.zero, false);
            }
        }

        _game.Play(_clip, null, 1f, volume, false, false);
        _source = _game.Source1;
        if (!_told)
        {
            _told = true;
            var group = _source.outputAudioMixerGroup;
            Plugin.Logger.LogInfo($"Voices play through the game's audio: channel {(group == null ? "none" : group.name)}, in space {_source.spatialBlend:0.0}, "
                + $"up to {_source.maxDistance:0} m, volume {_source.volume:0.00}, walls {(_walls == null ? "no" : "yes")}");
        }
    }

    private void StartPlain()
    {
        _source = _place.AddComponent<AudioSource>();
        _source.clip = _clip;
        _source.pitch = _pitch;
        _source.volume = Plugin.Settings.VoiceVolume.Value;
        _source.spatialBlend = _inEar ? 0f : 1f;
        _source.dopplerLevel = 0f;
        _source.rolloffMode = AudioRolloffMode.Logarithmic;
        _source.minDistance = 3f;
        _source.maxDistance = Earshot;
        var game = _who.SpeechSource;
        if (game != null && game.Source1 != null)
        {
            _source.outputAudioMixerGroup = game.Source1.outputAudioMixerGroup;
        }

        _source.Play();
    }

    private void GiveBack()
    {
        try
        {
            if (_walls is { } id && MonoBehaviourSingleton<SpatialAudioSystem>.Instance is var space && space != null)
            {
                space.UnregisterContainer(id);
            }

            if (_game != null)
            {
                _game.SetPitch(1f);
                _game.Release();
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Could not give a source back to the game: {e.Message}");
        }

        (_walls, _game, _source) = (null, null, null);
    }

    private void MoveMouth(float seconds)
    {
        if (_track == null || _who.IsYourPlayer)
        {
            return;
        }

        try
        {
            if (!_triedMouth)
            {
                _triedMouth = true;
                _mouth = ScavMouth.Open(_who);
            }

            _mouth?.Move(_track, seconds);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The mouth can't move: {e}");
            _mouth?.Dispose();
            _mouth = null;
        }
    }
}
