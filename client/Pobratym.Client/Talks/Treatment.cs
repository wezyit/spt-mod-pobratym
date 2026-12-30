namespace Pobratym.Client.Talks;

/// <summary>What a teammate answers to a request for treatment.</summary>
public enum Remedy { Coming, NotAMedic, NoMedicine, NoWounds }

/// <param name="Part">The game's number: 0 the head, 1 the chest, then stomach, arms and legs.</param>
public readonly record struct Wound(int Part, float Current, float Maximum, bool Broken);

/// <param name="Restore">The part is lost and has to be brought back.</param>
/// <param name="Cost">How much medicine it takes.</param>
public readonly record struct Care(int Part, float Points, bool Restore, float Cost);

/// <summary>What a medic does with what is left in their bag. No game object here, so it can be tested.</summary>
public static class Treatment
{
    /// <summary>Points of health that a medic can give back in a raid, unless the difficulty says less: a little more than a whole body.</summary>
    public const float Supply = 500f;
    public const float Seconds = 6f;
    private const float Surgery = 100f;
    private const float Splint = 20f;

    /// <summary>The parts one dies of first, then the others as long as there is medicine.</summary>
    public static IReadOnlyList<Care> Plan(IEnumerable<Wound> wounds, float medicine)
    {
        var plan = new List<Care>();
        foreach (var wound in wounds.OrderBy(wound => wound.Part))
        {
            var missing = wound.Maximum - wound.Current;
            if (medicine <= 0f || (missing < 1f && !wound.Broken))
            {
                continue;
            }

            if (wound.Current <= 0f)
            {
                if (medicine >= Surgery)
                {
                    plan.Add(new Care(wound.Part, wound.Maximum, true, Surgery));
                    medicine -= Surgery;
                }

                continue;
            }

            var points = missing < 1f ? 0f : Math.Min(missing, medicine);
            var cost = Math.Min(medicine, points + (wound.Broken ? Splint : 0f));
            plan.Add(new Care(wound.Part, points, false, cost));
            medicine -= cost;
        }

        return plan;
    }
}
