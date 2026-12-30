using EFT;
using HarmonyLib;
using Pobratym.Client.Raid;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>
/// The teammates see as people do: not hundreds of metres away, and never through a wall. In the raid of 0.18.0 they had
/// enemies in sight at 90 and 200 m. The game's own limit, which already falls at night, in rain and in fog, still counts
/// when it is lower. For all the other bots nothing changes.
/// </summary>
internal static class Eyes
{
    private static readonly Dictionary<string, Looker> Lookers = [];
    private static bool _patched;
    private static float _nextNews;
    private static int _walls;

    public static void Begin()
    {
        End();
        if (_patched)
        {
            return;
        }

        _patched = true;
        var harmony = new Harmony("pobratym.eyes");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(LookSensor), nameof(LookSensor.CalcVisibleDistance)) ?? throw new MissingMethodException(nameof(LookSensor.CalcVisibleDistance)),
                postfix: new HarmonyMethod(typeof(Eyes), nameof(AfterDistance)));
            harmony.Patch(AccessTools.Method(typeof(EnemyInfo), nameof(EnemyInfo.SetVisible)) ?? throw new MissingMethodException(nameof(EnemyInfo.SetVisible)),
                prefix: new HarmonyMethod(typeof(Eyes), nameof(BeforeVisible)));
            Plugin.Logger.LogInfo("Eyes: in place");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Eyes: could not be put in place, the teammates may see too far: {e}");
        }
    }

    public static void Add(Mate mate) => Lookers[mate.Bot.ProfileId] = new Looker(mate, new Kit(mate.Bot.GetPlayer));

    public static void End()
    {
        if (_walls > 0)
        {
            Plugin.Logger.LogInfo($"Eyes: {_walls} times the game showed a teammate someone they could not see");
        }

        _walls = 0;
        Lookers.Clear();
    }

    /// <summary>Whether nothing solid is between their eyes and at least one part of the other.</summary>
    public static bool HasClearLine(BotOwner bot, IPlayer other)
    {
        var eyes = bot.LookSensor.HeadPoint;
        var solid = LayerMask.GetMask("Terrain", "HighPolyCollider");
        var feet = other.Position;
        var head = other.PlayerBones?.Head?.Original?.position ?? feet + Vector3.up * 1.6f;
        var side = Vector3.Cross(Vector3.up, head - eyes).normalized * 0.25f;
        var chest = Vector3.Lerp(feet, head, 0.75f);
        return Clear(head) || Clear(chest + side) || Clear(chest - side) || Clear(Vector3.Lerp(feet, head, 0.4f));

        bool Clear(Vector3 point) => !Physics.Linecast(eyes, point, solid);
    }

    /// <summary>Whether someone is in front of them, close enough and not behind a wall. Also for who isn't their enemy, or has just died.</summary>
    public static bool Sees(Mate mate, IPlayer other)
    {
        var bot = mate.Bot;
        return Lookers.TryGetValue(bot.ProfileId, out var looker) && Vector3.Distance(bot.Position, other.Position) < looker.Range
            && Vector3.Angle(bot.GetPlayer.LookDirection, other.Position + Vector3.up * 0.5f - bot.LookSensor.HeadPoint) < 65f && HasClearLine(bot, other);
    }

    private static void AfterDistance(LookSensor __instance)
    {
        try
        {
            if (Lookers.Count == 0 || __instance._botOwner is not { } bot || !Lookers.TryGetValue(bot.ProfileId, out var looker))
            {
                return;
            }

            var game = __instance.VisibleDist;
            var range = looker.Range;
            if (!looker.Told)
            {
                looker.Told = true;
                Plugin.Logger.LogInfo($"Eyes: {looker.Mate.Info.Name} would see up to {game:0} m, now {Math.Min(game, range):0} m (sight x{looker.Zoom:0.#})");
            }

            __instance.VisibleDist = Math.Min(game, range);
            __instance.ClearVisibleDist = Math.Min(__instance.ClearVisibleDist, range);
        }
        catch (Exception e)
        {
            Tell(e);
        }
    }

    /// <summary>Every way in which the game shows someone to a bot ends here, also the ones that don't look at all.</summary>
    private static void BeforeVisible(EnemyInfo __instance, ref bool __0)
    {
        try
        {
            if (!__0 || Lookers.Count == 0 || __instance.Owner is not { } bot || !Lookers.TryGetValue(bot.ProfileId, out var looker)
                || __instance.Person is not { } person)
            {
                return;
            }

            // A little slack, or someone at the edge would come and go at every step
            if (Vector3.Distance(bot.Position, person.Position) > looker.Range * 1.1f || !HasClearLine(bot, person))
            {
                __0 = false;
                _walls++;
            }
        }
        catch (Exception e)
        {
            Tell(e);
        }
    }

    private static void Tell(Exception e)
    {
        if (Time.time >= _nextNews)
        {
            _nextNews = Time.time + 5f;
            Plugin.Logger.LogError(e);
        }
    }

    private sealed class Looker(Mate mate, Kit kit)
    {
        private float _next;

        public Mate Mate => mate;
        public bool Told { get; set; }
        public float Zoom { get; private set; } = 1f;

        public float Range
        {
            get
            {
                if (Time.time >= _next)
                {
                    _next = Time.time + 10f;
                    Zoom = kit.Zoom;
                }

                return Manners.SeesUpTo(Zoom, mate.ThreatDistance);
            }
        }
    }
}
