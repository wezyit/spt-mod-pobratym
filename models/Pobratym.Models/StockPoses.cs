using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Pobratym.Models;

/// <summary>Where a piece of the stock is, in the pose with the stock open and in the one with it folded.</summary>
internal sealed record Fold(int Part, float[] OpenPosition, float[] OpenRotation, float[] FoldedPosition, float[] FoldedRotation);

/// <summary>
/// The prefab of a weapon has only one pose. The other is in the animations that the game plays when the stock is folded,
/// so it is read from there: how far and around what a stock turns or slides is different for every weapon.
/// </summary>
internal sealed partial class StockPoses(ModelReader.Session session)
{
    private const int Position = 1, Rotation = 2, Scale = 3, Euler = 4;

    /// <param name="controller">The WeaponPrefab's pointer to the animator controller.</param>
    /// <param name="parts">The parts of the weapon, each after its parent. Paths in the animations start below the first.</param>
    public List<Fold>? Read(AssetsFileInstance assets, AssetTypeValueField controller, IReadOnlyList<Part> parts)
    {
        var clips = Clips(assets, controller);
        var folded = clips.Where(clip => FoldedName().IsMatch(clip.Name)).Select(clip => Pose(clip, atEnd: false)).FirstOrDefault()
            ?? clips.Where(clip => FoldingName().IsMatch(clip.Name)).Select(clip => Pose(clip, atEnd: true)).FirstOrDefault();
        if (folded is null)
        {
            return null;
        }

        var open = clips.Where(clip => UnfoldingName().IsMatch(clip.Name)).Select(clip => Pose(clip, atEnd: true)).FirstOrDefault() ?? [];
        var folds = new List<Fold>();
        var paths = new string[parts.Count];
        for (var i = 1; i < parts.Count; i++)
        {
            var part = parts[i];
            paths[i] = part.Parent <= 0 ? part.Name : $"{paths[part.Parent]}/{part.Name}";
            var hash = Crc32(paths[i]);
            if (!part.Name.Contains("stock", StringComparison.OrdinalIgnoreCase) || !folded.TryGetValue(hash, out var there))
            {
                continue;
            }

            var here = open.GetValueOrDefault(hash);
            var fold = new Fold(i, here.Position ?? part.Position, here.Rotation ?? part.Rotation, there.Position ?? part.Position, there.Rotation ?? part.Rotation);
            var turned = Math.Abs(fold.OpenRotation.Zip(fold.FoldedRotation, (a, b) => a * b).Sum()) < 0.999;
            if (turned || fold.OpenPosition.Zip(fold.FoldedPosition, (a, b) => Math.Abs(a - b)).Max() > 0.005)
            {
                folds.Add(fold);
            }
        }

        return folds.Count > 0 ? folds : null;
    }

    private List<(string Name, AssetTypeValueField Clip)> Clips(AssetsFileInstance from, AssetTypeValueField controller)
    {
        var found = new List<(string, AssetTypeValueField)>();
        // An override controller stands on another one
        for (var (step, at) = (0, session.Follow(from, controller)); step < 4 && at is var (assets, info); step++)
        {
            var read = session.Read(assets, info);
            if (info.TypeId == (int)AssetClassID.AnimatorOverrideController)
            {
                at = session.Follow(assets, read["m_Controller"]);
                continue;
            }

            foreach (var pointer in read["m_AnimationClips.Array"].Children)
            {
                if (session.Follow(assets, pointer) is var (home, clip) && NameOf(home, clip) is { } name && AnyName().IsMatch(name))
                {
                    found.Add((name, session.Read(home, clip)));
                }
            }

            break;
        }

        return found;
    }

    // A weapon has dozens of animations, some of them long: only the names are read to choose
    private static string? NameOf(AssetsFileInstance assets, AssetFileInfo info)
    {
        var reader = assets.file.Reader;
        reader.Position = info.GetAbsoluteByteOffset(assets.file);
        var length = reader.ReadInt32();
        return length is > 0 and < 200 ? Encoding.UTF8.GetString(reader.ReadBytes(length)) : null;
    }

    /// <summary>Position and rotation of what the animation moves, by the hash of its path, at its start or at its end.</summary>
    private static Dictionary<uint, (float[]? Position, float[]? Rotation)> Pose((string Name, AssetTypeValueField Clip) clip, bool atEnd)
    {
        var muscle = clip.Clip["m_MuscleClip"];
        var data = muscle["m_Clip"]["data"];
        var values = new List<float>();
        AddStreamed(values, data["m_StreamedClip"], atEnd ? float.MaxValue : muscle["m_StartTime"].AsFloat);

        var dense = data["m_DenseClip"];
        var (frames, curves) = (dense["m_FrameCount"].AsInt, dense["m_CurveCount"].AsInt);
        var samples = dense["m_SampleArray.Array"].Children;
        for (var i = 0; i < curves; i++)
        {
            values.Add(samples[(atEnd ? frames - 1 : 0) * curves + i].AsFloat);
        }

        values.AddRange(data["m_ConstantClip"]["data.Array"].Children.Select(value => value.AsFloat));

        var pose = new Dictionary<uint, (float[]? Position, float[]? Rotation)>();
        var next = 0;
        foreach (var binding in clip.Clip["m_ClipBindingConstant"]["genericBindings.Array"].Children)
        {
            var bone = binding["typeID"].AsInt == (int)AssetClassID.Transform;
            var attribute = binding["attribute"].AsUInt;
            var length = !bone ? 1 : attribute switch { Position or Scale or Euler => 3, Rotation => 4, _ => 1 };
            if (next + length > values.Count)
            {
                break;
            }

            var hash = binding["path"].AsUInt;
            var known = pose.GetValueOrDefault(hash);
            // The same change of hand as for the prefab's own places: see ModelBuilder
            if (bone && attribute == Position)
            {
                pose[hash] = known with { Position = [-values[next], values[next + 1], values[next + 2]] };
            }
            else if (bone && attribute == Rotation)
            {
                pose[hash] = known with { Rotation = [values[next], -values[next + 1], -values[next + 2], values[next + 3]] };
            }
            else if (bone && attribute == Euler)
            {
                var (x, y, z) = (values[next] * MathF.PI / 180, values[next + 1] * MathF.PI / 180, values[next + 2] * MathF.PI / 180);
                // Unity turns around z first, then x, then y
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, y) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, x) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, z);
                pose[hash] = known with { Rotation = [turn.X, -turn.Y, -turn.Z, turn.W] };
            }

            next += length;
        }

        return pose;
    }

    /// <summary>Curves kept as pieces of cubic, each from one key to the next: time, number of keys, then index and four coefficients.</summary>
    private static void AddStreamed(List<float> values, AssetTypeValueField clip, float time)
    {
        var words = clip["data.Array"].Children.Select(word => word.AsUInt).ToArray();
        var now = new float[clip["curveCount"].AsInt];
        var last = 0f;
        for (var at = 0; at + 1 < words.Length;)
        {
            var frame = BitConverter.UInt32BitsToSingle(words[at]);
            var keys = (int)words[at + 1];
            at += 2;
            if (float.IsPositiveInfinity(frame) || (frame > time && !float.IsNegativeInfinity(frame) && last > 0))
            {
                break;
            }

            last = Math.Max(last, frame);
            for (var key = 0; key < keys && at + 4 < words.Length; key++, at += 5)
            {
                if (words[at] < now.Length)
                {
                    now[words[at]] = BitConverter.UInt32BitsToSingle(words[at + 4]);
                }
            }
        }

        values.AddRange(now);
    }

    /// <summary>How Unity's animations name what they move.</summary>
    internal static uint Crc32(string path)
    {
        var crc = uint.MaxValue;
        foreach (var letter in Encoding.UTF8.GetBytes(path))
        {
            crc ^= letter;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    [GeneratedRegex("fold|stock", RegexOptions.IgnoreCase)]
    private static partial Regex AnyName();

    [GeneratedRegex("(?<!un)folded", RegexOptions.IgnoreCase)]
    private static partial Regex FoldedName();

    [GeneratedRegex("(?<!un)fold(ing)?(_|$)", RegexOptions.IgnoreCase)]
    private static partial Regex FoldingName();

    [GeneratedRegex("unfold(ing)?(_|$)", RegexOptions.IgnoreCase)]
    private static partial Regex UnfoldingName();
}
