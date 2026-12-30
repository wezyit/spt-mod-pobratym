using System.Text.Json.Serialization;
using Pobratym.Client.Talks;

namespace Pobratym.Client.Team;

/// <summary>A teammate as the server describes them. The id is also their profile id in the raid.</summary>
public sealed record MateInfo(string Id, string Name, string Style, string Temper, string Voice, string Language, int Talkativeness, string Origin = "Ukrainian", int HotHeaded = 40, string Background = "", bool Medic = false, bool Scav = false,
    float? Distance = null, float? Chase = null, string Fire = "Free", string Initiative = "Low", string Nick = "", int Number = 0, Grudge[]? Grudges = null, float Medicine = Treatment.Supply)
{
    /// <summary>As the player reads it: "2 · Vuk", or only the name for whoever has no number.</summary>
    [JsonIgnore]
    public string Label => Number > 0 ? $"{Number} · {Name}" : Name;

    /// <summary>Metres from the player when following.</summary>
    [JsonIgnore]
    public float Near => Distance ?? Manners.FollowDistance(Style);

    /// <summary>Metres from the player, or from the place they were told to keep, beyond which they let an enemy go and come back.</summary>
    [JsonIgnore]
    public float Far => Chase ?? Manners.Leash(Temper);
}

public sealed record TeamReply(bool Ok, [property: JsonPropertyName("mates")] MateInfo[]? Mates, string? Error);

/// <summary>How to walk right now.</summary>
public readonly record struct Pace(bool Sprint, float Speed, float Pose);

/// <summary>What the style and temper chosen in the panel mean in a raid. No game object here, so it can be tested.</summary>
public static class Manners
{
    /// <summary>What suits their job when the player has not chosen: a marksman hangs back, an assaulter is right there.</summary>
    public static float FollowDistance(string style) => style switch
    {
        "Marksman" => 14f,
        "Support" => 8f,
        _ => 5f,
    };

    /// <summary>Metres from the player, or from the place they were told to keep, beyond which a teammate lets an enemy go and comes back.</summary>
    public static float Leash(string temper) => temper switch
    {
        "Careful" => 20f,
        "Aggressive" => 60f,
        _ => 35f,
    };

    /// <summary>Seconds a teammate keeps looking for an enemy they no longer see.</summary>
    public static float Patience(string temper) => temper switch
    {
        "Careful" => 6f,
        "Aggressive" => 25f,
        _ => 12f,
    };

    /// <summary>
    /// How likely they are to ignore an order to be quiet: never the calm ones, at most seven times out of ten.
    /// Someone who has just been shot at listens less.
    /// </summary>
    public static float ChanceToKeepShooting(int hotHeaded, bool justHit) =>
        hotHeaded <= 20 ? 0f : Math.Min(0.7f, (hotHeaded - 20) / 80f * 0.5f + (justHit ? 0.2f : 0f));

    /// <summary>
    /// Told not to shoot, they still answer whoever fires at the team, and nobody else. A little after the last shot
    /// the order counts again by itself: the player gives it once for the whole raid.
    /// </summary>
    /// <remarks>
    /// Whoever is still near the player has not gone away, only stopped to reload or to come closer: in the raid of 0.26.0 the team
    /// lowered its weapons in front of a PMC six metres away, who then killed the player. An order given after their last shot is about them too.
    /// </remarks>
    /// <param name="sinceAttack">Seconds since that enemy last fired at the team.</param>
    /// <param name="fromPlayer">Metres between that enemy and the player.</param>
    /// <param name="sinceOrder">Seconds since the player last told them not to shoot.</param>
    public static bool MayDefend(float sinceAttack, float fromPlayer = float.MaxValue, float sinceOrder = 0f) =>
        sinceAttack < 12f || (sinceAttack < 90f && fromPlayer < 40f && sinceAttack < sinceOrder);

    /// <summary>How likely they are to call on an enemy to surrender instead of leaving it to the weapons: it depends on who they are.</summary>
    /// <param name="mayShoot">Who may not shoot has only words left.</param>
    public static float ChanceToSummon(string temper, int hotHeaded, bool mayShoot)
    {
        var chance = temper switch
        {
            "Careful" => 0.85f,
            "Aggressive" => 0.4f,
            _ => 0.7f,
        };
        chance = Math.Clamp(chance - Math.Max(0, hotHeaded - 30) * 0.006f, 0.05f, 0.9f);
        return mayShoot ? chance : Math.Max(chance, 0.6f);
    }

    /// <summary>
    /// How likely a trigger-happy teammate is to fire when they should not: at someone who has surrendered, or at an enemy
    /// after they were told not to shoot. All the others never do.
    /// </summary>
    public static float ChanceToSlip(int hotHeaded, bool prisoner) =>
        hotHeaded < 60 ? 0f : (0.1f + (Math.Min(hotHeaded, 100) - 60) * 0.00625f) * (prisoner ? 1f : 0.7f);

    /// <summary>How likely they are to get in the way each time the player speaks to an enemy: only the hot-headed do.</summary>
    public static float ChanceToMeddle(int hotHeaded) => hotHeaded < 50 ? 0f : Math.Min(0.8f, (hotHeaded - 20) / 100f);

    /// <summary>Whether they have gone too far, and until they are well back: at the edge they would turn around at every step.</summary>
    public static bool ComesBack(float leash, float fromPost, bool comingBack) => fromPost > leash * (comingBack ? 0.6f : 1f);

    /// <summary>
    /// Metres at which they can notice someone, by day and in the open: a figure on foot stands out up to about 80 m, further
    /// only through a magnifying sight. Whoever has just fired at the team gives themselves away from further.
    /// </summary>
    /// <param name="threat">Distance of who is firing at the team; negative when nobody is.</param>
    public static float SeesUpTo(float zoom, float threat)
    {
        var range = zoom >= 4f ? 160f : zoom >= 1.5f ? 120f : 80f;
        return Math.Max(range, Math.Min(threat * 1.1f, 250f));
    }

    /// <summary>
    /// Metres of error on the place of someone who fires unseen: shots tell the direction, not the spot.
    /// </summary>
    public static float Vagueness(float distance) => Math.Clamp(distance * 0.25f, 4f, 30f);

    /// <summary>Whether an enemy in sight is fought even when the player is too far: who attacks the team, or who is so close that turning one's back is worse.</summary>
    public static bool MustFace(bool sees, bool attacksTeam, float enemyDistance) => sees && (attacksTeam || enemyDistance < 40f);

    /// <summary>While fighting, the game's own brain moves the teammate. Too far away, only being shot at is a reason to, or having whoever attacks the team in sight.</summary>
    public static bool Fights(string temper, bool sees, bool underFire, float sinceSeen, bool comingBack, bool seesAttacker = false) =>
        underFire || seesAttacker || (!comingBack && (sees || sinceSeen < Patience(temper)));

    /// <summary>
    /// Whether the player's choice lets them shoot now. Whoever has just been hit, or was told to open fire, always may.
    /// </summary>
    /// <param name="attacked">Someone has just shot at the team, or the player has just opened fire.</param>
    public static bool MayShoot(string fire, bool attacked, bool told, bool hit) => told || hit || fire switch
    {
        "WhenAttacked" => attacked,
        "OnOrder" => false,
        _ => true,
    };

    /// <summary>Metres from the player within which they look for a place of their own while the player stands still; 0 is not at all.</summary>
    public static float Roams(string initiative, float near) => initiative switch
    {
        "Medium" => near + 5f,
        "High" => near + 15f,
        _ => 0f,
    };

    /// <summary>Seconds in the same place before they look for another; the others stay until the player moves.</summary>
    public static float Restless(string initiative) => initiative == "High" ? 40f : float.MaxValue;

    /// <summary>Degrees from where the player is heading to each follower's place: behind on the right, on the left, straight behind, then wider.</summary>
    public static float PlaceBehind(int number) => (number % 5) switch
    {
        0 => 145f,
        1 => -145f,
        2 => 180f,
        3 => 105f,
        _ => -105f,
    };

    /// <summary>Seconds in which an order given during a fight goes before it.</summary>
    public const float Insistence = 12f;

    /// <summary>
    /// Whether an order given during a fight still goes before the fight: for a while, unless the enemy is on top of them.
    /// Moving under orders they don't shoot, so it can't last.
    /// </summary>
    public static bool Insists(float sinceOrder, bool sees, float enemyDistance, float sinceHit, float patience = Insistence) =>
        sinceOrder < patience && !(sees && enemyDistance < 12f) && sinceHit > 1.5f;

    /// <summary>Whether to start walking again: with some slack, or they would shuffle at every step of the player.</summary>
    public static bool ShouldCatchUp(float near, float distance, bool moving) =>
        distance > (moving ? near + 1f : near * 1.4f + 2f);

    /// <summary>Metres from the player at which someone who was told to come has come; a little more when others are already there.</summary>
    public static float Beside(bool crowded) => crowded ? 4f : 2.5f;

    public static Pace PaceFor(float left, bool playerSprints, float playerPose)
    {
        if (left > 12f || (playerSprints && left > 8f))
        {
            return new Pace(true, 1f, 1f);
        }

        // Close to a player who sneaks, sneak too
        return playerPose < 0.6f && left < 15f ? new Pace(false, 0.45f, Math.Max(0.3f, playerPose)) : new Pace(false, left > 8f ? 1f : 0.7f, 1f);
    }
}
