using EFT;
using Pobratym.Client.Lips;
using Pobratym.Client.Voice;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Pobratym.Client.Raid;

/// <summary>One sentence said aloud by a scav, from their head.</summary>
internal sealed class ScavVoice : IDisposable
{
    private readonly BotOwner _scav;
    private readonly GameObject _place;
    private readonly AudioSource _source;
    private readonly AudioClip _clip;
    private readonly ScavMouth? _mouth;

    public ScavVoice(BotOwner scav, PcmSound sound, MouthTrack track, float pitch)
    {
        _scav = scav;
        var samples = Array.ConvertAll(sound.Samples, s => s / 32768f);
        _clip = AudioClip.Create("Pobratym", samples.Length, 1, sound.SampleRate, false);
        _clip.SetData(samples, 0);

        _place = new GameObject("Pobratym voice");
        _place.transform.SetParent(scav.GetPlayer.PlayerBones.Head.Original, false);
        _source = _place.AddComponent<AudioSource>();
        _source.clip = _clip;
        _source.pitch = pitch;
        _source.volume = Plugin.Settings.VoiceVolume.Value;
        _source.spatialBlend = 1f;
        _source.dopplerLevel = 0f;
        _source.rolloffMode = AudioRolloffMode.Logarithmic;
        _source.minDistance = 3f;
        _source.maxDistance = 80f;
        // The same channel as the game's own voices, so its volume settings and headsets apply
        var game = scav.GetPlayer.SpeechSource;
        if (game != null && game.Source1 != null)
        {
            _source.outputAudioMixerGroup = game.Source1.outputAudioMixerGroup;
        }

        _source.Play();
        try
        {
            _mouth = ScavMouth.Open(scav.GetPlayer, track);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The mouth can't move: {e}");
        }
    }

    /// <summary>False when the sentence is over or whoever was saying it is dead.</summary>
    public bool Tick()
    {
        if (_scav == null || _scav.IsDead || _source == null || !_source.isPlaying)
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
