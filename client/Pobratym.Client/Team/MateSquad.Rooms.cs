using EFT;
using EFT.Interactive;
using Pobratym.Client.Raid;
using Pobratym.Client.Talks;
using UnityEngine;
using UnityEngine.AI;
using Plain = System.Numerics.Vector3;

namespace Pobratym.Client.Team;

/// <summary>
/// Close quarters: clearing a room, getting past an opening or up the stairs while someone covers, and watching the rear.
/// The game knows its doors and the ground one can walk on; the rest is worked out here when the order comes.
/// </summary>
internal sealed partial class MateSquad
{
    private enum Phase { Stack, Open, Inside, Done }

    private sealed class RoomJob(NavMeshDoorLink link, Doorway door, List<Mate> team, bool waits)
    {
        public readonly NavMeshDoorLink Link = link;
        public readonly Doorway Door = door;
        public readonly List<Mate> Team = team;
        public readonly List<Mate> Inside = [];
        /// <summary>Until the player says to go in.</summary>
        public bool Waits = waits;
        public Phase Phase = Phase.Stack;
        public float Since = Time.time;
        public float Tried;
        public int Tries;
        public bool Told;
        public Vector3[] Spots = [];
        public List<Vector3> Places = [];
        public Plain[] Room = [];
        public Sweep? Sweep;
        public float Settled;
        public float Fought = float.MinValue;
        public bool Contact;
        public BotOwner? Someone;
    }

    private sealed class PassJob(Order order, Mate cover, List<Mate> others, Vector3[] goals, Vector3 look)
    {
        public readonly Order Order = order;
        public readonly Mate Cover = cover;
        public readonly List<Mate> Others = others;
        public readonly Vector3[] Goals = goals;
        public readonly Vector3 Look = look;
        public readonly float Began = Time.time;
        public int Sent;
        public float SentAt;
        public float AllOver;
    }

    private List<NavMeshDoorLink>? _doors;
    private RoomJob? _room;
    private PassJob? _pass;

    /// <summary>One of them has something to say about the room or the passage.</summary>
    public Action<Mate, RoomCall>? Told { get; set; }

    public static bool IsCloseQuarters(Order order) => order is Order.Clear or Order.Stack or Order.Enter or Order.Rear or Order.Cross or Order.Stairs;

    /// <summary>Starts it; what is in the way when it can't be done, or null.</summary>
    public RoomCall? CloseQuarters(Order order, IReadOnlyList<Mate> who)
    {
        if (order == Order.Rear)
        {
            WatchRear(who);
            return null;
        }

        if (order == Order.Enter && _room is { Phase: Phase.Stack } waiting)
        {
            waiting.Waits = false;
            waiting.Since = Time.time;
            return null;
        }

        if (order == Order.Clear && _room is { Phase: Phase.Stack, Waits: true } stacked)
        {
            // Already at the door
            stacked.Waits = false;
            stacked.Since = Time.time;
            return null;
        }

        DropJobs();
        return order switch
        {
            Order.Cross => BeginCrossing(who),
            Order.Stairs => BeginStairs(who),
            _ => BeginRoom(who, order == Order.Stack),
        };
    }

    private void FollowJobs()
    {
        try
        {
            if (_room is { } room)
            {
                FollowRoom(room);
            }

            if (_pass is { } pass)
            {
                FollowPass(pass);
            }
        }
        catch (Exception e)
        {
            // They go back to following, which needs nothing of this
            Plugin.Logger.LogError($"Close quarters: {e}");
            DropJobs();
        }
    }

    private void DropJobs()
    {
        foreach (var mate in _mates.Where(mate => mate.IsAwake && mate.OnTask))
        {
            mate.EndTask();
        }

        (_room, _pass) = (null, null);
    }

    // ---- A room ----

    private RoomCall? BeginRoom(IReadOnlyList<Mate> who, bool waits)
    {
        if (FindDoor() is not { } link)
        {
            return RoomCall.NoDoor;
        }

        var segment = link.SegmentClose;
        // How high the ends of a door are isn't known, and the ground beside it is what matters
        var middle = segment.Middle();
        var ground = OnGround(middle, 1.2f) ?? OnGround(new Vector3(middle.x, link.BottomY, middle.z), 1.2f) ?? OnGround(new Vector3(middle.x, _player.Position.y, middle.z), 1.2f);
        var floor = ground?.y ?? _player.Position.y;
        var door = Doorway.Between(Flat3(segment.a) with { Y = floor }, Flat3(segment.b) with { Y = floor }, Flat3(_player.Position), Flat3(_player.LookDirection));
        // The assaulters go first, then the ones closest to the door; the medic last
        var team = who.OrderBy(mate => Roles.EntryOrder(mate.Info.Style, mate.Info.Medic)).ThenBy(mate => Vector3.Distance(mate.Bot.Position, segment.Middle())).ToList();
        var job = new RoomJob(link, door, team, waits);
        var front = OnGround(ToGame(door.At(0f, -0.8f)), 1.2f) ?? _player.Position;
        var spots = Rooms.Stack(team.Count, door.Half, FreeAlong(front, ToGame(door.Along)), FreeAlong(front, -ToGame(door.Along)));
        job.Spots = [.. spots.Select(spot => OnGround(ToGame(door.At(spot.Along, spot.Into)), 1f) is { } place && door.Depth(Flat3(place)) < 0f ? place : front)];
        for (var i = 0; i < team.Count; i++)
        {
            // The first ones look at the door, the others behind
            team[i].Take(waits ? Order.Stack : Order.Clear, job.Spots[i], ToGame(i < 2 ? door.At(0f, 0.5f) : door.At(0f, -8f)) + Vector3.up * 1.3f);
        }

        _room = job;
        Plugin.Logger.LogInfo($"Room: door {link.DoorId} is {link.Door?.DoorState}, {Vector3.Distance(middle, _player.Position):0.0} m from the player, floor at {floor - _player.Position.y:0.0} m from theirs, {door.Half * 2f:0.0} m wide; "
            + string.Join(", ", team.Select((mate, i) => $"{mate.Info.Name} to {spots[i].Along:0.0} m beside it from {Vector3.Distance(mate.Bot.Position, job.Spots[i]):0} m")));
        return null;
    }

    /// <summary>The door the player looks at, or the closest one.</summary>
    private NavMeshDoorLink? FindDoor()
    {
        if (_doors == null)
        {
            _doors = [.. UnityEngine.Object.FindObjectsOfType<NavMeshDoorLink>()];
            Plugin.Logger.LogInfo($"Room: the map has {_doors.Count} doors, {_doors.Count(link => link.Door != null)} of them with a leaf");
        }

        var eyes = _player.PlayerBones.Head.Original.position;
        NavMeshDoorLink? best = null;
        var least = float.MaxValue;
        foreach (var link in _doors)
        {
            if (link == null || link.Door == null || link.SegmentClose is not { } segment)
            {
                continue;
            }

            var middle = segment.Middle();
            var distance = Vector3.Distance(middle, _player.Position);
            if (distance > 20f || Math.Abs(link.BottomY - _player.Position.y) > 2f && Math.Abs(middle.y - _player.Position.y) > 2.2f)
            {
                continue;
            }

            var target = new Vector3(middle.x, _player.Position.y + 1.3f, middle.z);
            var angle = Vector3.Angle(_player.LookDirection, target - eyes);
            var looks = angle < 25f || (distance < 3f && angle < 60f);
            // One in front of them counts from afar, one behind a wall doesn't; without looking at any, only the very close ones
            if (!looks && distance > 7f || Physics.Linecast(eyes, target, out var wall, Solid) && wall.distance < Vector3.Distance(eyes, target) - 0.9f)
            {
                continue;
            }

            var cost = distance + angle * 0.3f + (looks ? 0f : 30f);
            if (cost < least)
            {
                (best, least) = (link, cost);
            }
        }

        return best;
    }

    private void FollowRoom(RoomJob job)
    {
        // Whoever got another order, or fell, is no longer part of it: the next one takes their place
        job.Team.RemoveAll(mate => !mate.IsAwake || !mate.OnTask);
        job.Inside.RemoveAll(mate => !job.Team.Contains(mate));
        if (job.Team.Count == 0)
        {
            Plugin.Logger.LogInfo("Room: nobody is left on it");
            _room = null;
            return;
        }

        if (job.Phase != Phase.Done && job.Team.Any(mate => mate.Engaged))
        {
            if (job.Phase == Phase.Inside && !job.Contact)
            {
                job.Contact = true;
                Say(job.Team.First(mate => mate.Engaged), RoomCall.Contact);
            }

            job.Fought = Time.time;
            if (Time.time - job.Since > 60f)
            {
                Finish(job, null, "the fight takes too long");
            }

            return;
        }

        if (Time.time - job.Fought < 2f)
        {
            return;
        }

        if (job.Fought > float.MinValue)
        {
            // Over: start looking again, also where they had already looked
            job.Fought = float.MinValue;
            job.Contact = false;
            job.Sweep?.Restart();
            job.Since = Time.time;
        }

        var passed = Time.time - job.Since;
        if (job.Phase is Phase.Open or Phase.Inside && passed > 70f)
        {
            Finish(job, null, "it takes too long");
            return;
        }

        switch (job.Phase)
        {
            case Phase.Stack:
                var isReady = job.Team.All(mate => mate.InPlace) || (passed > 10f && job.Team[0].InPlace);
                if (isReady && job.Waits && !job.Told)
                {
                    job.Told = true;
                    Say(job.Team[0], RoomCall.Ready);
                }

                if (isReady && !job.Waits)
                {
                    (job.Phase, job.Since, job.Told) = (Phase.Open, Time.time, false);
                    Open(job);
                }
                else if (passed > (job.Told ? 120f : 25f))
                {
                    Finish(job, job.Told ? null : RoomCall.Stuck, job.Told ? "nobody said to go in" : "they could not get to the door");
                }

                break;
            case Phase.Open:
                Open(job);
                break;
            case Phase.Inside:
                SearchRoom(job);
                break;
            case Phase.Done:
                if (passed > (job.Someone == null ? 4f : 12f))
                {
                    DropJobs();
                }

                break;
        }
    }

    private void Open(RoomJob job)
    {
        var state = job.Link.Door.DoorState;
        if (state.HasFlag(EDoorState.Open) && !state.HasFlag(EDoorState.Interacting))
        {
            if (job.Tried == 0f || Time.time - job.Tried > 0.7f)
            {
                GoIn(job);
            }

            return;
        }

        var passed = Time.time - job.Since;
        if (state.HasFlag(EDoorState.Locked) || state.HasFlag(EDoorState.Sealed))
        {
            if (!job.Told)
            {
                // The player may have the key: they wait beside it
                job.Told = true;
                Say(job.Team[0], RoomCall.Locked);
            }

            if (passed > 60f)
            {
                Finish(job, null, "the door stayed locked");
            }

            return;
        }

        if (state != EDoorState.Shut || Time.time - job.Tried < 2.5f)
        {
            return;
        }

        if (job.Tries >= 3)
        {
            Finish(job, RoomCall.Stuck, "the door does not open");
            return;
        }

        job.Tried = Time.time;
        job.Tries++;
        Plugin.Logger.LogInfo($"Room: {job.Team[0].Info.Name} opens the door, try {job.Tries}");
        if (job.Tries < 3)
        {
            job.Team[0].Bot.DoorOpener.Interact(job.Link.Door, EInteractionType.Open);
        }
        else
        {
            // The hand on the handle did not work twice: only the door moves
            job.Link.Door.Interact(new InteractionResult(EInteractionType.Open));
        }
    }

    private void GoIn(RoomJob job)
    {
        var door = job.Door;
        var threshold = OnGround(ToGame(door.At(0f, 1f)), 1f) is { } beyond && door.Depth(Flat3(beyond)) > 0.2f ? beyond : (Vector3?)null;
        // Not through this door again, nor through the others: those are other rooms
        var others = _doors!.Where(link => link != null && link.SegmentClose != null && Vector3.Distance(link.SegmentClose.Middle(), ToGame(door.Middle)) < Rooms.Reach + 3f)
            .Select(link => (One: Flat3(link.SegmentClose.a), Other: Flat3(link.SegmentClose.b))).ToArray();
        var cells = threshold is not { } start ? [] : Rooms.Flood(Flat3(start), Rooms.Reach, (from, wanted) =>
            Math.Abs(wanted.Y - start.y) > 1f || door.Depth(wanted) < 0.2f || others.Any(one => Rooms.Crosses(from, wanted, one.One, one.Other)) ? null : Step(from, wanted));
        if (cells.Count == 0)
        {
            Finish(job, RoomCall.Stuck, "no ground beyond the door");
            return;
        }

        var count = cells.Count <= Rooms.Tiny ? 1 : 2;
        job.Room = [.. cells.Select(cell => cell.Place)];
        job.Places = [.. Rooms.Places(door, cells, Math.Min(count, job.Team.Count), place => !NavMesh.Raycast(threshold!.Value, ToGame(place), out _, NavMesh.AllAreas)).Select(ToGame)];
        job.Sweep = new Sweep(job.Room.Select(place => place + Plain.UnitY));
        (job.Phase, job.Since, job.Settled) = (Phase.Inside, Time.time, 0f);
        Plugin.Logger.LogInfo($"Room: going in, {cells.Count} m² to look at, " + string.Join(", ", job.Places.Select(place => $"{door.Side(Flat3(place)):0.0} m aside and {door.Depth(Flat3(place)):0.0} m in")));
        Say(job.Team[0], RoomCall.Going);
        SendInside(job);
        SearchRoom(job);
    }

    /// <summary>One after the other, the rest stay at the door and watch the way they came from.</summary>
    private void SendInside(RoomJob job)
    {
        for (var i = 0; i < job.Team.Count; i++)
        {
            var mate = job.Team[i];
            if (i < job.Places.Count)
            {
                if (!job.Inside.Contains(mate) && Time.time - job.Since >= i * 0.6f)
                {
                    job.Inside.Add(mate);
                    // First their own corner, which nobody sees from outside
                    var place = job.Places[i];
                    var side = Math.Sign(job.Door.Side(Flat3(place)));
                    mate.Take(Order.Clear, place, ToGame(job.Door.At((side == 0 ? 1 : side) * 4f, 1f)) + Vector3.up * 1.3f, true);
                }
            }
            else
            {
                mate.Take(Order.Clear, job.Spots[Math.Min(i - job.Places.Count, job.Spots.Length - 1)], ToGame(job.Door.At(0f, -8f)) + Vector3.up * 1.3f);
            }
        }
    }

    private void SearchRoom(RoomJob job)
    {
        SendInside(job);
        var sweep = job.Sweep!;
        foreach (var mate in job.Inside.Where(mate => job.Door.Depth(Flat3(mate.Bot.Position)) > -0.3f))
        {
            var eyes = EyesOf(mate);
            var look = Flat3(mate.Bot.GetPlayer.LookDirection);
            sweep.Look(Flat3(eyes), look, place => !Physics.Linecast(eyes, ToGame(place), Solid));
            if (SeenInside(job, mate, eyes, look) is { } someone)
            {
                job.Someone = someone;
                var isEnemy = _enemies.ContainsKey(someone.ProfileId) && !IsSpared(someone);
                Plugin.Logger.LogInfo($"Room: {mate.Info.Name} sees {someone.Profile.Nickname} inside, {(isEnemy ? "an enemy" : "not an enemy")}");
                if (isEnemy && mate.MayShootAt(someone.ProfileId))
                {
                    // From here on it is a fight, and the game leads it
                    if (!job.Contact)
                    {
                        job.Contact = true;
                        Say(mate, RoomCall.Contact);
                    }

                    mate.LookAt(someone.Position + Vector3.up * 1.2f);
                    return;
                }

                // Not theirs to shoot: they keep an eye on them and leave the decision to the player
                foreach (var other in job.Inside)
                {
                    other.LookAt(someone.Position + Vector3.up * 1.2f);
                }

                Finish(job, RoomCall.Someone, "there is someone they may not shoot");
                return;
            }

            job.Someone = null;
        }

        if (sweep.IsDone && job.Inside.Count > 0)
        {
            Finish(job, RoomCall.Clear, "every part of it has been seen");
            return;
        }

        if (Time.time - job.Since > 30f)
        {
            Finish(job, RoomCall.NotAll, $"{sweep.Left} m² could not be seen");
            return;
        }

        foreach (var mate in job.Inside)
        {
            var side = Math.Sign(job.Door.Side(Flat3(mate.Bot.Position)));
            if (Time.time - job.Since > 1f && sweep.Next(Flat3(mate.Bot.Position), place => side == 0 || Math.Sign(job.Door.Side(place)) == side) is { } next)
            {
                mate.LookAt(ToGame(next));
            }
        }

        // From where they are they have seen what there is to see: one goes and looks behind the furniture, the other stays
        if (!job.Inside.All(mate => mate.InPlace))
        {
            job.Settled = 0f;
        }
        else if (job.Settled == 0f)
        {
            job.Settled = Time.time;
        }
        else if (Time.time - job.Settled > 1.8f)
        {
            job.Settled = 0f;
            var goes = job.Inside.MinBy(mate => sweep.Next(Flat3(mate.Bot.Position), _ => true) is { } place ? Plain.Distance(place, Flat3(mate.Bot.Position)) : float.MaxValue)!;
            if (sweep.Next(Flat3(goes.Bot.Position), _ => true) is { } hidden)
            {
                Plugin.Logger.LogInfo($"Room: {goes.Info.Name} looks closer, {sweep.Left} m² to go");
                goes.Take(Order.Clear, ToGame(hidden - Plain.UnitY), ToGame(hidden));
            }
        }
    }

    /// <summary>Only whoever that teammate really has in front of their eyes.</summary>
    private BotOwner? SeenInside(RoomJob job, Mate mate, Vector3 eyes, Plain look) => Strangers().FirstOrDefault(bot =>
        job.Room.Any(place => Plain.Distance(place, Flat3(bot.Position)) < 1.3f) && Sweep.Sees(Flat3(eyes), look, Flat3(bot.Position + Vector3.up))
        && !Physics.Linecast(eyes, bot.Position + Vector3.up * 1.2f, Solid));

    private void Finish(RoomJob job, RoomCall? call, string why)
    {
        Plugin.Logger.LogInfo($"Room: over after {Time.time - job.Since:0.0} s, {why}");
        if (call is { } word)
        {
            Say(job.Inside.FirstOrDefault() ?? job.Team[0], word);
        }

        (job.Phase, job.Since) = (Phase.Done, Time.time);
    }

    // ---- Getting past something while one covers ----

    private RoomCall? BeginCrossing(IReadOnlyList<Mate> who)
    {
        var far = PointLookedAt();
        if (WayTo(far, 35f) is not { } way || way.Count < 4)
        {
            return RoomCall.NoWay;
        }

        var free = new List<(float, float)>();
        for (var i = 0; i < way.Count; i++)
        {
            var ahead = way[Math.Min(i + 1, way.Count - 1)] - way[Math.Max(i - 1, 0)];
            ahead.y = 0f;
            var right = Quaternion.Euler(0f, 90f, 0f) * ahead.normalized;
            free.Add((FreeAlong(way[i], right), FreeAlong(way[i], -right)));
        }

        var danger = Rooms.Danger(free);
        var at = danger < 0 ? way.Count / 2 : danger;
        var along = way[Math.Min(at + 1, way.Count - 1)] - way[Math.Max(at - 1, 0)];
        along.y = 0f;
        // Where nothing opens on the sides they cover straight ahead
        var side = danger < 0 ? along.normalized : Quaternion.Euler(0f, free[at].Item1 >= free[at].Item2 ? 90f : -90f, 0f) * along.normalized;
        var spot = way[Math.Max(at - 1, 0)];
        var goals = Goals(way, Math.Max(at + 2, way.Count / 2), who.Count);
        Plugin.Logger.LogInfo($"Crossing: {way.Count} m of way, {(danger < 0 ? "nothing opens on the sides" : $"open at {at} m for {Math.Max(free[at].Item1, free[at].Item2):0} m")}");
        return Begin(Order.Cross, who, spot, spot + side * 10f + Vector3.up * 1.3f, goals);
    }

    private RoomCall? BeginStairs(IReadOnlyList<Mate> who)
    {
        var looked = PointLookedAt();
        var start = OnGround(_player.Position, 2f) ?? _player.Position;
        var cells = Rooms.Flood(Flat3(start), 18f, Step, 700);
        // Up, unless they look down
        var up = looked.y > _player.Position.y - 0.7f;
        var end = Rooms.EndOfStairs(cells, start.y, up);
        if (end < 0)
        {
            end = Rooms.EndOfStairs(cells, start.y, up = !up);
        }

        if (end < 0 || WayTo(ToGame(cells[end].Place), 60f) is not { } way)
        {
            return RoomCall.NoStairs;
        }

        // The last place still on this floor
        var foot = Math.Max(0, way.FindLastIndex(place => Math.Abs(place.y - start.y) < 0.3f));
        var spot = way[Math.Max(0, foot - 1)];
        var eyes = spot + Vector3.up * 1.5f;
        var look = way.Skip(foot).LastOrDefault(place => !Physics.Linecast(eyes, place + Vector3.up * 1.2f, Solid));
        Plugin.Logger.LogInfo($"Stairs: {(up ? "up" : "down")} {Math.Abs(cells[end].Place.Y - start.y):0.0} m, {way.Count} m of way");
        return Begin(Order.Stairs, who, spot, (look == default ? way[^1] : look) + Vector3.up * 1.3f, Goals(way, way.Count - 3, who.Count));
    }

    private RoomCall? Begin(Order order, IReadOnlyList<Mate> who, Vector3 spot, Vector3 look, Vector3[] goals)
    {
        var cover = who.MinBy(mate => Vector3.Distance(mate.Bot.Position, spot) + Roles.CoverHandicap(mate.Info.Style))!;
        var others = who.Where(mate => mate != cover).OrderBy(mate => Roles.EntryOrder(mate.Info.Style, mate.Info.Medic)).ThenBy(mate => Vector3.Distance(mate.Bot.Position, spot)).ToList();
        cover.Take(order, spot, look);
        foreach (var mate in others)
        {
            // Where they are, until it is their turn
            mate.Take(order, mate.Bot.Position, mate.Bot.Position + (mate.Bot.Position - _player.Position).normalized * 8f + Vector3.up * 1.3f);
        }

        _pass = new PassJob(order, cover, others, goals, look);
        Plugin.Logger.LogInfo($"{order}: {cover.Info.Name} covers, {(others.Count == 0 ? "the player goes" : string.Join(", then ", others.Select(mate => mate.Info.Name)) + " go")}");
        return null;
    }

    private void FollowPass(PassJob job)
    {
        job.Others.RemoveAll(mate => !mate.IsAwake || !mate.OnTask);
        if (!job.Cover.IsAwake || !job.Cover.OnTask || Time.time - job.Began > 90f)
        {
            Plugin.Logger.LogInfo($"{job.Order}: over, {(Time.time - job.Began > 90f ? "it took too long" : "nobody covers any more")}");
            DropJobs();
            return;
        }

        if (job.Cover.Engaged || job.Others.Any(mate => mate.Engaged))
        {
            return;
        }

        if (job.AllOver == 0f)
        {
            var isCovered = job.Cover.InPlace || Time.time - job.Began > 8f;
            var last = job.Sent == 0 ? null : job.Others.ElementAtOrDefault(job.Sent - 1);
            if (isCovered && job.Sent < job.Others.Count && (last == null || last.InPlace || Time.time - job.SentAt > 9f))
            {
                var mate = job.Others[job.Sent];
                var goal = job.Goals[Math.Min(job.Sent, job.Goals.Length - 1)];
                // The first looks further on, the next ones to the sides
                var ahead = goal - job.Cover.Bot.Position;
                ahead.y = 0f;
                var turn = job.Sent == 0 ? 0f : job.Sent % 2 == 1 ? 90f : -90f;
                mate.Take(job.Order, goal, goal + Quaternion.Euler(0f, turn, 0f) * ahead.normalized * 10f + Vector3.up * 1.3f, true);
                (job.Sent, job.SentAt) = (job.Sent + 1, Time.time);
                Plugin.Logger.LogInfo($"{job.Order}: {mate.Info.Name} goes");
            }
            else if (isCovered && job.Sent >= job.Others.Count && (last == null || last.InPlace || Time.time - job.SentAt > 12f))
            {
                job.AllOver = Time.time;
                Say(job.Others.FirstOrDefault() ?? job.Cover, RoomCall.Come);
            }

            return;
        }

        // The one who covers comes last, after the player
        var end = job.Goals[0];
        var left = _player.Position - end;
        var isOver = Math.Abs(left.y) < 1.2f && new Vector2(left.x, left.z).magnitude < 5f;
        if (isOver || Time.time - job.AllOver > 45f)
        {
            Plugin.Logger.LogInfo($"{job.Order}: over, {(isOver ? "the player is across too" : "the player did not come")}");
            DropJobs();
        }
    }

    /// <summary>The last places of the way, so that everybody has room on the other side.</summary>
    private static Vector3[] Goals(List<Vector3> way, int first, int count) =>
        [.. Enumerable.Range(0, Math.Max(1, count)).Select(i => way[Math.Max(Math.Min(first, way.Count - 1), way.Count - 1 - i)])];

    // ---- The rear ----

    /// <summary>One of them walks last and looks back, until they get another order.</summary>
    private void WatchRear(IReadOnlyList<Mate> who)
    {
        var mate = who.Count == 1 ? who[0] : who.OrderBy(mate => mate.Info.Medic).ThenByDescending(mate => Roles.Rank(mate.Info.Style)).ThenByDescending(mate => mate.FromPlayer).First();
        foreach (var other in _mates.Where(other => other.IsAwake))
        {
            other.IsRear = false;
        }

        mate.Obey(Formation == Formation.Free ? Order.Follow : Order.FormUp, default);
        mate.IsRear = true;
        TakePlaces();
        Plugin.Logger.LogInfo($"{mate.Info.Name} watches the rear");
    }

    // ---- Ground and sight ----

    private static int Solid => LayerMask.GetMask("Terrain", "HighPolyCollider");

    private void Say(Mate mate, RoomCall call)
    {
        Plugin.Logger.LogInfo($"{mate.Info.Name} says: {call}");
        Told?.Invoke(mate, call);
    }

    private static Vector3 EyesOf(Mate mate) => mate.Bot.GetPlayer.PlayerBones.Head.Original.position;

    private static Vector3 ToGame(Plain v) => new(v.X, v.Y, v.Z);

    private static Vector3? OnGround(Vector3 place, float within) => NavMesh.SamplePosition(place, out var hit, within, NavMesh.AllAreas) ? hit.position : null;

    private static float FreeAlong(Vector3 from, Vector3 way) =>
        NavMesh.Raycast(OnGround(from, 1f) ?? from, from + way * 15f, out var edge, NavMesh.AllAreas) ? edge.distance : 15f;

    /// <summary>A metre on foot, also up or down a step.</summary>
    private static Plain? Step(Plain from, Plain wanted)
    {
        if (OnGround(ToGame(wanted), 1.1f) is not { } place || Math.Abs(place.y - from.Y) > 1.1f || Rooms.Flat(Flat3(place) - wanted).Length() > 0.45f
            || NavMesh.Raycast(ToGame(from), place, out _, NavMesh.AllAreas))
        {
            return null;
        }

        return Flat3(place);
    }

    /// <summary>A point every metre from the player to there; null when it can't be walked, or is too far.</summary>
    private List<Vector3>? WayTo(Vector3 end, float longest)
    {
        var path = new NavMeshPath();
        if (OnGround(_player.Position, 2f) is not { } start || !NavMesh.CalculatePath(start, end, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete || path.corners.Length < 2)
        {
            return null;
        }

        var way = Rooms.Along([.. path.corners.Select(Flat3)], 1f);
        return way.Count > longest ? null : [.. way.Select(ToGame)];
    }
}
