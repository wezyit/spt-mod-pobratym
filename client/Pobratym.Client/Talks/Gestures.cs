namespace Pobratym.Client.Talks;

/// <summary>What the player says with their hands, wherever it comes from: the game's gesture menu today, tracked hands tomorrow.</summary>
public enum Gesture
{
    None,
    Greeting,
    MiddleFinger,
    /// <summary>An open palm or a fist: stay where you are.</summary>
    Stop,
    Come,
    /// <summary>Pointing: go there.</summary>
    There,
    Yes,
    No,
    /// <summary>Not in the game's own menu.</summary>
    HandsUp,
}

/// <summary>What the middle finger gets.</summary>
public enum Provoked
{
    /// <summary>They have seen it, and swallow it: a prisoner or a coward.</summary>
    Fear,
    Laugh,
    Insult,
    Shoot,
}

/// <summary>What a gesture means, and what comes of it. Fixed rules, as for words.</summary>
public static class Gestures
{
    /// <summary>What a stranger understands. The others are only answered.</summary>
    /// <param name="hostile">They would be shooting if they weren't watching.</param>
    /// <param name="aimed">The player's weapon is on them.</param>
    public static Intent IntentOf(Gesture gesture, bool hostile, bool aimed) => gesture switch
    {
        Gesture.Greeting or Gesture.HandsUp or Gesture.Yes or Gesture.Come when hostile => Intent.Peace,
        // With a gun on them it is an order, without it is a request
        Gesture.Stop when hostile => aimed ? Intent.Surrender : Intent.Peace,
        Gesture.There => Intent.Leave,
        _ => Intent.None,
    };

    /// <summary>What a teammate understands.</summary>
    public static Order OrderOf(Gesture gesture) => gesture switch
    {
        Gesture.Come => Order.Follow,
        Gesture.Stop => Order.Hold,
        Gesture.There => Order.Go,
        _ => Order.None,
    };

    /// <param name="roll">From 0 to 1, at random.</param>
    public static Provoked Provoke(in Situation s, float roll)
    {
        if (s.Disarmed)
        {
            return Provoked.Fear;
        }

        var shoot = ToShoot(s);
        if (roll < shoot)
        {
            return Provoked.Shoot;
        }

        // The rest of the roll, from 0 to 1 again: the brave laugh, the others get angry, cowards swallow it
        roll = (roll - shoot) / (1f - shoot);
        var laugh = Math.Clamp(0.35f + s.Courage * 0.2f, 0f, 1f);
        var fear = s.Courage < -0.4f ? 0.3f : 0f;
        return roll < laugh ? Provoked.Laugh : roll < 1f - fear ? Provoked.Insult : Provoked.Fear;
    }

    public static float ToShoot(in Situation s)
    {
        var chance = s.GroupKind switch
        {
            Kind.Scav => 0.12f,
            Kind.Pmc => 0.08f,
            Kind.Guard => 0.25f,
            _ => 0.4f,
        };
        chance += s.Courage * 0.1f + Math.Min(s.Tension, 3) * 0.15f - Odds.Awe(s) * 0.1f - s.Leniency * 0.1f;
        // Whoever has given their word needs more than that to break it
        chance *= s.Truce ? 0.5f : 1f;
        return Math.Clamp(chance, 0f, 0.8f);
    }

    /// <summary>For the memory of the talk, which the AI reads.</summary>
    public static string? Describe(Gesture gesture) => gesture switch
    {
        Gesture.Greeting => "(waves at you)",
        Gesture.MiddleFinger => "(gives you the middle finger)",
        Gesture.Stop => "(signals you to stop)",
        Gesture.Come => "(signals you to come closer)",
        Gesture.There => "(points away: go there)",
        Gesture.Yes => "(thumbs up)",
        Gesture.No => "(shakes a finger: no)",
        Gesture.HandsUp => "(raises both hands)",
        _ => null,
    };
}
