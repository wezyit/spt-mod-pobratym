using EFT;
using Pobratym.Client.Lips;
using Pobratym.Client.Voice;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Pobratym.Client.Raid;

/// <summary>One sentence said by someone in the raid: aloud from their head, or in the player's ear by radio.</summary>
internal sealed class ScavVoice : IDisposable
{
    private readonly Player _who;
    private readonly GameObject _place;
    private readonly AudioSource _source;
    private readonly AudioClip _clip;
    private readonly ScavMouth? _mouth;

    public ScavVoice(Player who, PcmSound sound, MouthTrack? track, float pitch, bool radio, bool isAnswer)
    {
        _who = who;
        IsAnswer = isAnswer;
        var samples = Array.ConvertAll(sound.Samples, s => s / 32768f);
        _clip = AudioClip.Create("Pobratym", samples.Length, 1, sound.SampleRate, false);
        _clip.SetData(samples, 0);

        _place = new GameObject("Pobratym voice");
        _place.transform.SetParent(who.PlayerBones.Head.Original, false);
        _source = _place.AddComponent<AudioSource>();
        _source.clip = _clip;
        _source.pitch = pitch;
        _source.volume = Plugin.Settings.VoiceVolume.Value;
        _source.spatialBlend = radio || who.IsYourPlayer ? 0f : 1f;
        _source.dopplerLevel = 0f;
        _source.rolloffMode = AudioRolloffMode.Logarithmic;
        _source.minDistance = 3f;
        _source.maxDistance = 80f;
        // The same channel as the game's own voices, so its volume settings and headsets apply
        var game = who.SpeechSource;
        if (game != null && game.Source1 != null)
        {
            _source.outputAudioMixerGroup = game.Source1.outputAudioMixerGroup;
        }

        _source.Play();
        try
        {
            _mouth = track == null || who.IsYourPlayer ? null : ScavMouth.Open(who, track);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The mouth can't move: {e}");
        }
    }

    /// <summary>An answer to the player: the game's small talk can't interrupt it.</summary>
    public bool IsAnswer { get; }

    /// <summary>False when the sentence is over or whoever was saying it is dead.</summary>
    public bool Tick()
    {
        if (_who == null || _who.HealthController is not { IsAlive: true } || _source == null || !_source.isPlaying)
        {
            return false;
        }

        _mouth?.Move(_source.time);
        return true;
    }

    public void Dispose()
    {
        _mouth?.Dispose();
        if (_place != null)
        {
            Object.Destroy(_place);
        }

        Object.Destroy(_clip);
    }
}
