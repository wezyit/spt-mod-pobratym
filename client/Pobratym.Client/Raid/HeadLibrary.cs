using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Pobratym.Client.Lips;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Heads that can open their mouth, made from the game's own ones the first time that a scav needs them.</summary>
internal static class HeadLibrary
{
    private const string TestHeadBundle = "assets/content/characters/wip/bear_phoneme_test/bear_head_0_blendshapes.bundle";

    private static readonly Dictionary<string, Task<Dictionary<string, Head>>> Bundles = [];
    private static readonly Dictionary<string, Mesh> Meshes = [];
    private static Lazy<Task<HeadMesh>>? _testHead;

    /// <summary>Starts the work, a fraction of a second away from the game's thread. Repeating it costs nothing.</summary>
    public static Task<Dictionary<string, Head>> Prepare(string bundle)
    {
        if (Bundles.TryGetValue(bundle, out var known))
        {
            return known;
        }

        var root = Path.Combine(Application.streamingAssetsPath, "Windows");
        _testHead ??= new Lazy<Task<HeadMesh>>(() => Task.Run(() =>
            HeadReader.Read(Path.Combine(root, TestHeadBundle)).First(head => head.Name == MouthShapes.TestHead)));
        var testHead = _testHead;
        var task = Task.Run(async () =>
        {
            var result = new Dictionary<string, Head>();
            try
            {
                var from = await testHead.Value.ConfigureAwait(false);
                foreach (var head in HeadReader.Read(Path.Combine(root, bundle)).DistinctBy(head => head.Name))
                {
                    result[head.Name] = new Head(Throat.Add(head), MouthShapes.Transfer(from, head));
                }
            }
            catch (Exception e)
            {
                // Scavs still speak, with their mouth closed
                Plugin.Logger.LogWarning($"No lip sync for {bundle}: {e}");
            }

            return result;
        });
        Bundles[bundle] = task;
        return task;
    }

    /// <summary>Null when that head isn't ready or can't have it.</summary>
    public static Mesh? Get(string bundle, string meshName)
    {
        if (Meshes.TryGetValue(meshName, out var mesh))
        {
            return mesh;
        }

        var heads = Prepare(bundle);
        if (!heads.IsCompletedSuccessfully || !heads.Result.TryGetValue(meshName, out var head))
        {
            return null;
        }

        mesh = Build(head);
        Meshes[meshName] = mesh;
        return mesh;
    }

    private static Mesh Build(Head head)
    {
        var source = head.Mesh;
        var mesh = new Mesh
        {
            name = source.Name + " (Pobratym)",
            // The game frees what it doesn't use at every raid: these are ours
            hideFlags = HideFlags.HideAndDontSave,
            vertices = Cast<System.Numerics.Vector3, Vector3>(source.Vertices),
            normals = Cast<System.Numerics.Vector3, Vector3>(source.Normals),
            tangents = Cast<System.Numerics.Vector4, Vector4>(source.Tangents),
            uv = Cast<System.Numerics.Vector2, Vector2>(source.Uv),
        };
        if (source.Uv2 != null)
        {
            mesh.uv2 = Cast<System.Numerics.Vector2, Vector2>(source.Uv2);
        }

        mesh.boneWeights = source.BoneWeights.Select((w, v) => new BoneWeight
        {
            weight0 = w.X, weight1 = w.Y, weight2 = w.Z, weight3 = w.W,
            boneIndex0 = source.BoneIndices[v * 4], boneIndex1 = source.BoneIndices[v * 4 + 1],
            boneIndex2 = source.BoneIndices[v * 4 + 2], boneIndex3 = source.BoneIndices[v * 4 + 3],
        }).ToArray();
        mesh.bindposes = source.BindPoses.Select(m => new Matrix4x4
        {
            m00 = m[0], m01 = m[1], m02 = m[2], m03 = m[3],
            m10 = m[4], m11 = m[5], m12 = m[6], m13 = m[7],
            m20 = m[8], m21 = m[9], m22 = m[10], m23 = m[11],
            m30 = m[12], m31 = m[13], m32 = m[14], m33 = m[15],
        }).ToArray();

        mesh.subMeshCount = source.Triangles.Length;
        for (var part = 0; part < source.Triangles.Length; part++)
        {
            mesh.SetTriangles((Il2CppStructArray<int>)source.Triangles[part], part);
        }

        var still = new Il2CppStructArray<Vector3>(source.Vertices.Length);
        for (var s = 0; s < head.Shapes.Length; s++)
        {
            mesh.AddBlendShapeFrame(MouthShapes.Names[s], 100f, Padded(head.Shapes[s].Moves), Padded(head.Shapes[s].NormalMoves), still);
        }

        mesh.RecalculateBounds();
        return mesh;

        // The disc behind the lips has no movement
        Il2CppStructArray<Vector3> Padded(System.Numerics.Vector3[] moves)
        {
            var all = new System.Numerics.Vector3[source.Vertices.Length];
            moves.CopyTo(all, 0);
            return Cast<System.Numerics.Vector3, Vector3>(all);
        }
    }

    private static Il2CppStructArray<TTo> Cast<TFrom, TTo>(TFrom[] items) where TFrom : unmanaged where TTo : unmanaged =>
        MemoryMarshal.Cast<TFrom, TTo>(items).ToArray();

    internal sealed record Head(HeadMesh Mesh, MouthShape[] Shapes);
}
