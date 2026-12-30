using EFT;
using HarmonyLib;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>
/// The game has no "hands up" for its characters, so the arms are put there bone by bone, over whatever the legs are doing.
/// It must come after the game's own work on the hands, which is done for everybody together with the last body of the frame.
/// </summary>
/// <remarks>
/// In this skeleton every bone of the arm points at the next one along its own -X and the elbow and the fingers bend around Z,
/// so the pose is built from directions and doesn't depend on the animation underneath.
/// </remarks>
internal static class RaisedHands
{
    private const float SecondsToMove = 0.7f;
    private static readonly Dictionary<string, Pose> Raised = [];
    private static bool _patched;
    private static bool _reached;
    private static int _frame;
    private static int _calls;
    private static int _callsBefore;
    private static float _nextNews;

    public static void Raise(Player who)
    {
        Patch();
        if (!Raised.TryGetValue(who.ProfileId, out var pose))
        {
            Raised[who.ProfileId] = pose = new Pose(who);
            Plugin.Logger.LogInfo($"{who.Profile.Info.Nickname} raises their hands{(_patched ? "" : ", but it can't be shown")}");
        }

        pose.Up = true;
    }

    public static void Lower(Player who)
    {
        if (Raised.TryGetValue(who.ProfileId, out var pose))
        {
            pose.Up = false;
        }
    }

    public static void Clear() => Raised.Clear();

    private static void Patch()
    {
        if (_patched)
        {
            return;
        }

        try
        {
            new Harmony("pobratym.hands").Patch(
                AccessTools.Method(typeof(Player), nameof(Player.EndLocalSceneIkLateUpdate)) ?? throw new MissingMethodException(nameof(Player.EndLocalSceneIkLateUpdate)),
                postfix: new HarmonyMethod(typeof(RaisedHands), nameof(AfterBodies)));
            _patched = true;
        }
        catch (Exception e)
        {
            Tell(e);
        }
    }

    /// <summary>Once for every body at every frame: the work is done only at the last one, or it would be undone.</summary>
    private static void AfterBodies()
    {
        if (Raised.Count == 0)
        {
            return;
        }

        if (Time.frameCount != _frame)
        {
            _frame = Time.frameCount;
            _callsBefore = _calls;
            _calls = 0;
        }

        if (++_calls < _callsBefore)
        {
            return;
        }

        if (!_reached)
        {
            _reached = true;
            Plugin.Logger.LogInfo("Raised hands: the game lets them be moved");
        }

        foreach (var (id, pose) in Raised.ToArray())
        {
            try
            {
                if (!pose.Apply())
                {
                    Raised.Remove(id);
                }
            }
            catch (Exception e)
            {
                Raised.Remove(id);
                Tell(e);
            }
        }
    }

    private static void Tell(Exception e)
    {
        if (Time.time >= _nextNews)
        {
            _nextNews = Time.time + 5f;
            Plugin.Logger.LogError($"Raised hands: {e}");
        }
    }

    private sealed class Pose
    {
        private readonly Player _who;
        private readonly Arm _left;
        private readonly Arm _right;
        private readonly float _phase = UnityEngine.Random.value * 10f;
        // Nobody holds both arms alike, nor as high as the next person
        private readonly float _height = 10f + UnityEngine.Random.value * 22f;
        private readonly float _uneven = UnityEngine.Random.value * 12f - 6f;
        private float _weight;
        private int _frameDone = -1;

        public Pose(Player who)
        {
            _who = who;
            var arms = who.PlayerBones.Upperarms;
            _left = new Arm(arms.First(arm => arm.name.Contains("HumanL")), -90f);
            _right = new Arm(arms.First(arm => arm.name.Contains("HumanR")), 90f);
        }

        public bool Up { get; set; }

        /// <returns>False when the arms are the game's again.</returns>
        public bool Apply()
        {
            // The dead fall as they like
            if (_who == null || _who.HealthController is not { IsAlive: true })
            {
                return false;
            }

            if (_frameDone != Time.frameCount)
            {
                _frameDone = Time.frameCount;
                _weight = Mathf.MoveTowards(_weight, Up ? 1f : 0f, Time.deltaTime / SecondsToMove);
            }

            if (_weight <= 0f)
            {
                return Up;
            }

            var across = _right.Shoulder - _left.Shoulder;
            across.y = 0f;
            var right = across.normalized;
            var ahead = Vector3.Cross(right, Vector3.up);
            var blend = Mathf.SmoothStep(0f, 1f, _weight);
            var tremble = Mathf.Sin(Time.time * 1.3f + _phase) * 1.5f + Mathf.Sin(Time.time * 11f + _phase) * 0.4f;
            _left.Put(-right, ahead, _height + _uneven + tremble, blend);
            _right.Put(right, ahead, _height - _uneven - tremble, blend);
            return true;
        }
    }

    private sealed class Arm
    {
        private readonly Transform _upper;
        private readonly Transform[] _fore;
        private readonly Transform _palm;
        private readonly Quaternion _palmTurn;
        private readonly List<(Transform Bone, Quaternion Turn)> _fingers = [];

        public Arm(Transform upper, float palmTurn)
        {
            _upper = upper;
            _palmTurn = Quaternion.AngleAxis(palmTurn, Vector3.right);
            var fore = new List<Transform>();
            for (var bone = Under(upper, "Forearm"); bone != null; bone = Under(bone, "Forearm"))
            {
                fore.Add(bone);
            }

            _palm = Under(fore.LastOrDefault() ?? upper, "Palm") ?? throw new InvalidOperationException($"{upper.name} has no hand");
            _fore = fore.Count > 0 ? [.. fore] : throw new InvalidOperationException($"{upper.name} has no forearm");
            for (var i = 0; i < _palm.childCount; i++)
            {
                // Base HumanLDigit21: second finger, first bone. The thumb stays as it is
                var finger = _palm.GetChild(i);
                if (finger.name.Contains("Digit") && !finger.name.EndsWith("11"))
                {
                    for (var bone = finger; bone != null; bone = bone.childCount > 0 ? bone.GetChild(0) : null)
                    {
                        _fingers.Add((bone, Quaternion.AngleAxis(bone == finger ? 10f : 14f, Vector3.forward)));
                    }
                }
            }
        }

        private static Transform? Under(Transform bone, string name)
        {
            for (var i = 0; i < bone.childCount; i++)
            {
                if (bone.GetChild(i) is { } child && child.name.Contains("Human") && child.name.Contains(name))
                {
                    return child;
                }
            }

            return null;
        }

        public Vector3 Shoulder => _upper.position;

        public void Put(Vector3 side, Vector3 ahead, float height, float blend)
        {
            var up = Vector3.up;
            var elbow = (side + ahead * 0.27f).normalized * Mathf.Cos(height * Mathf.Deg2Rad) + up * Mathf.Sin(height * Mathf.Deg2Rad);
            var hand = (up - side * 0.2f + ahead * 0.15f).normalized;
            var bend = Vector3.ProjectOnPlane(hand, elbow).normalized;
            var turn = Quaternion.LookRotation(Vector3.Cross(-elbow, bend), bend);
            _upper.rotation = Quaternion.Slerp(_upper.rotation, turn, blend);
            Local(_fore[0], Quaternion.AngleAxis(-Vector3.Angle(elbow, hand), Vector3.forward), blend);
            for (var i = 1; i < _fore.Length; i++)
            {
                Local(_fore[i], Quaternion.identity, blend);
            }

            Local(_palm, _palmTurn, blend);
            foreach (var (bone, bent) in _fingers)
            {
                Local(bone, bent, blend);
            }
        }

        private static void Local(Transform bone, Quaternion turn, float blend) => bone.localRotation = Quaternion.Slerp(bone.localRotation, turn, blend);
    }
}
