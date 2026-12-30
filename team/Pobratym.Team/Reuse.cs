namespace Pobratym.Team;

/// <summary>
/// Where equipment is paid, turns a plan made of new things into one that uses what the player has first: whole things, loose parts and rounds
/// from the stash, and what the plan takes off them. Only the rest is bought.
/// </summary>
public static class Reuse
{
    public static DressingPlan Of(DressingPlan plan, Belongings owned, Catalog catalog) => plan.Problem is null ? new Matcher(plan, owned, catalog).Run() : plan;

    private sealed class Matcher(DressingPlan plan, Belongings owned, Catalog catalog)
    {
        private readonly ILookup<string, KitItem> _wanted = plan.Added.Where(item => item.Parent is not null).ToLookup(item => item.Parent!);
        private readonly List<RawOwned> _free = [];
        private readonly HashSet<string> _displaced = [];
        private readonly HashSet<string> _used = [];
        private readonly List<string> _loose = [];
        private readonly List<KitItem> _added = [], _moved = [], _rounds = [];
        private readonly Dictionary<string, int> _piles = [], _bought = [];

        public DressingPlan Run()
        {
            // What they have on comes first, so that a change of plates doesn't take another vest from the stash
            foreach (var id in plan.ToStash)
            {
                Displace(id);
            }

            _free.AddRange(owned.LooseInStash(catalog));
            var ids = plan.Added.Select(item => item.Id).ToHashSet();
            foreach (var root in plan.Added.Where(item => item.Parent is null || !ids.Contains(item.Parent)))
            {
                Place(root, false);
            }

            // Last, when all the magazines that had to be emptied are empty
            foreach (var rounds in _rounds)
            {
                _added.Add(rounds);
                Buy(rounds.Template, rounds.Count - TakeFromPiles(rounds.Template, rounds.Count));
            }

            // What was inside something that leaves goes with it, unless that is used again
            var toStash = plan.ToStash.Where(id => !_used.Contains(id))
                .Concat(_loose.Where(id => !_used.Contains(id) && !_piles.ContainsKey(id)))
                .Concat(_piles.Where(pile => pile.Value > 0 && _loose.Contains(pile.Key)).Select(pile => pile.Key)).Distinct().ToList();
            return plan with { Added = _added, ToStash = toStash, Moved = _moved, Piles = _piles, Bought = _bought };
        }

        private void Displace(string id)
        {
            if (owned.ItemOf(id) is not { } item || !_displaced.Add(id))
            {
                return;
            }

            _free.Add(item);
            foreach (var inner in owned.Inside(id).Where(inner => inner.Place is not null))
            {
                Displace(inner.Id);
            }
        }

        /// <param name="exact">Part of a gun or of a helmet the player put together: it has just the parts that were chosen.</param>
        private void Place(KitItem piece, bool exact)
        {
            if (IsPile(piece.Template))
            {
                _rounds.Add(piece);
                return;
            }

            var own = _free.Where(item => item.Template == piece.Template && !_used.Contains(item.Id)).MaxBy(item => (IsFree(item), Likeness(item, piece)));
            if (own is not null)
            {
                Use(own, piece, exact || piece.Exact);
                return;
            }

            _added.Add(piece);
            Buy(piece.Template, piece.Count);
            foreach (var part in _wanted[piece.Id])
            {
                Place(part, exact || piece.Exact || catalog.IsGun(piece.Template));
            }
        }

        /// <summary>A backpack in the stash with something in it is emptied only when there is no other.</summary>
        private bool IsFree(RawOwned item) => _displaced.Contains(item.Id) || owned.Inside(item.Id).All(inner => inner.Place is null || _used.Contains(inner.Id));

        /// <summary>How many of its parts would stay.</summary>
        private int Likeness(RawOwned item, KitItem piece) => 1 + _wanted[piece.Id].Where(part => part.Place is null && !IsRound(part.Slot))
            .Sum(part => owned.Inside(item.Id).FirstOrDefault(own => SameSlot(own.Slot, part.Slot) && own.Template == part.Template) is { } match ? Likeness(match, part) : 0);

        private void Use(RawOwned own, KitItem piece, bool exact)
        {
            _used.Add(own.Id);
            _moved.Add(piece with { Id = own.Id });
            var wanted = _wanted[piece.Id].ToList();
            var there = owned.Inside(own.Id).ToList();
            _loose.AddRange(there.Where(inner => inner.Place is not null).Select(inner => inner.Id));

            // Whatever isn't a plate stays as the player has it: a helmet keeps its visor, or doesn't get one, unless the player chose its parts
            var plates = catalog.PlatesOf(own.Template).Select(plate => plate.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            exact |= catalog.IsGun(own.Template);
            bool Changes(string? slot) => slot is not null && !IsRound(slot) && (exact || plates.Contains(slot));

            var (rounds, old) = (wanted.Where(part => IsRound(part.Slot)).ToList(), there.Where(part => IsRound(part.Slot)).ToList());
            if (!SameRounds(rounds, old))
            {
                foreach (var round in old)
                {
                    _loose.Add(round.Id);
                    _free.Add(round);
                }

                _rounds.AddRange(rounds.Select(round => round with { Parent = own.Id }));
            }

            foreach (var part in there.Where(part => part.Place is null && Changes(part.Slot)))
            {
                if (wanted.FirstOrDefault(other => SameSlot(other.Slot, part.Slot) && other.Template == part.Template) is { } same)
                {
                    wanted.Remove(same);
                    Use(part, same with { Parent = own.Id }, exact);
                }
                else
                {
                    _loose.Add(part.Id);
                    _free.Add(part);
                    _displaced.Add(part.Id);
                }
            }

            foreach (var part in wanted.Where(part => part.Place is not null || Changes(part.Slot)))
            {
                Place(part with { Parent = own.Id }, exact && part.Place is null);
            }
        }

        private int TakeFromPiles(string template, int count)
        {
            var taken = 0;
            foreach (var pile in _free.Where(item => item.Template == template && !_used.Contains(item.Id)))
            {
                var left = _piles.GetValueOrDefault(pile.Id, pile.Count);
                var used = Math.Min(left, count - taken);
                if (used > 0)
                {
                    _piles[pile.Id] = left - used;
                    taken += used;
                }
            }

            return taken;
        }

        private void Buy(string template, int count)
        {
            if (count > 0)
            {
                _bought[template] = _bought.GetValueOrDefault(template) + count;
            }
        }

        private bool IsPile(string template) => catalog.Find(template)?.Props.StackMaxSize > 1;

        private static bool IsRound(string? slot) => slot is not null && (slot == "cartridges" || slot.StartsWith("patron_in", StringComparison.Ordinal) || Catalog.HoldsRound(slot));

        private static bool SameSlot(string? one, string? other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

        private static bool SameRounds(IEnumerable<KitItem> wanted, IEnumerable<RawOwned> own)
        {
            // Two piles of one kind in a magazine are the same as a single one. The order matters only between different kinds
            static List<(string Slot, string Item, int Count)> Joined(IEnumerable<(string Slot, string Item, int Count)> rounds)
            {
                var joined = new List<(string Slot, string Item, int Count)>();
                foreach (var round in rounds)
                {
                    if (joined.Count > 0 && joined[^1].Slot == round.Slot && joined[^1].Item == round.Item)
                    {
                        joined[^1] = joined[^1] with { Count = joined[^1].Count + round.Count };
                    }
                    else
                    {
                        joined.Add(round);
                    }
                }

                return joined;
            }

            return Joined(wanted.OrderBy(round => round.Slot, StringComparer.Ordinal).ThenBy(round => round.Index ?? 0).Select(round => (round.Slot!, round.Template, round.Count)))
                .SequenceEqual(Joined(own.OrderBy(round => round.Slot, StringComparer.Ordinal).ThenBy(round => round.Index ?? 0).Select(round => (round.Slot!, round.Template, round.Count))));
        }
    }
}
