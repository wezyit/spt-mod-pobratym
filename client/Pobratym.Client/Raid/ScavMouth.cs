using EFT;
using EFT.InventoryLogic;
using Pobratym.Client.Lips;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Pobratym.Client.Raid;

/// <summary>Gives a scav a mouth that moves while they speak, then puts everything back.</summary>
internal sealed class ScavMouth : IDisposable
{
    private readonly MouthTrack _track;
    private readonly List<Swap> _swaps = [];

    private ScavMouth(MouthTrack track) => _track = track;

    public static void Prepare(Player scav)
    {
        if (Plugin.Settings.LipSync.Value && scav.PlayerBody?.CurrentHeadKey?.path is { Length: > 0 } path)
        {
            HeadLibrary.Prepare(path);
        }
    }

    /// <summary>Null when the mouth can't be seen or that head isn't ready.</summary>
    public static ScavMouth? Open(Player scav, MouthTrack track)
    {
        // A chin that moves under a balaclava would come out of it
        if (!Plugin.Settings.LipSync.Value
            || scav.Profile.Inventory.Equipment.GetSlot(EquipmentSlot.FaceCover).ContainedItem != null
            || scav.PlayerBody.CurrentHeadKey?.path is not { Length: > 0 } path)
        {
            return null;
        }

        var mouth = new ScavMouth(track);
        try
        {
            foreach (var skin in scav.PlayerBody.BodySkins[EBodyModelPart.Head].GetSkins())
            {
                var renderer = skin == null ? null : skin.SkinnedMeshRenderer;
                if (renderer == null || renderer.sharedMesh == null || HeadLibrary.Get(path, renderer.sharedMesh.name) is not { } mesh)
                {
                    continue;
                }

                var swap = new Swap(renderer, renderer.sharedMesh, mesh, renderer.sharedMaterials);
                mouth._swaps.Add(swap);
                swap.Apply();
            }
        }
        catch
        {
            mouth.Dispose();
            throw;
        }

        if (mouth._swaps.Count == 0)
        {
            Plugin.Logger.LogInfo($"No moving mouth for {path}");
            return null;
        }

        return mouth;
    }

    public void Move(float seconds)
    {
        Span<float> weights = stackalloc float[MouthShapes.Names.Length];
        _track.At(seconds, weights);
        foreach (var swap in _swaps)
        {
            swap.Move(weights);
        }
    }

    public void Dispose()
    {
        foreach (var swap in _swaps)
        {
            swap.Undo();
        }

        _swaps.Clear();
    }

    private sealed class Swap(SkinnedMeshRenderer renderer, Mesh original, Mesh moving, Material[] materials)
    {
        private Material? _throat;

        public void Apply()
        {
            renderer.sharedMesh = moving;
            if (moving.subMeshCount <= materials.Length || materials.Length == 0)
            {
                return;
            }

            // The head's own material turned black: which shaders the game keeps isn't known
            _throat = new Material(materials[0]) { hideFlags = HideFlags.HideAndDontSave };
            if (_throat.HasProperty("_MainTex"))
            {
                _throat.SetTexture("_MainTex", Texture2D.blackTexture);
            }

            if (_throat.HasProperty("_Color"))
            {
                _throat.SetColor("_Color", Color.black);
            }

            renderer.sharedMaterials = materials.Append(_throat).ToArray();
        }

        public void Move(ReadOnlySpan<float> weights)
        {
            // The game may change the head by itself, for example to show wounds
            if (renderer == null || renderer.sharedMesh != moving)
            {
                return;
            }

            for (var s = 0; s < weights.Length; s++)
            {
                renderer.SetBlendShapeWeight(s, weights[s] * 100f);
            }
        }

        public void Undo()
        {
            if (renderer != null && renderer.sharedMesh == moving)
            {
                for (var s = 0; s < MouthShapes.Names.Length; s++)
                {
                    renderer.SetBlendShapeWeight(s, 0f);
                }

                renderer.sharedMesh = original;
            }

            if (_throat == null)
            {
                return;
            }

            if (renderer != null && renderer.sharedMaterials.Any(m => m == _throat))
            {
                renderer.sharedMaterials = materials;
            }

            Object.Destroy(_throat);
        }
    }
}
