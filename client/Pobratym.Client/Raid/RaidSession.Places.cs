using Comfort.Common;
using EFT;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>Teammates who know where things are, and say it.</summary>
internal sealed partial class RaidSession
{
    private Vector3? _north;

    /// <summary>The named places of this map: the map gives them. Without any, only directions and distances are said.</summary>
    private IReadOnlyList<Place> KnownPlaces => _map.Places;

    /// <summary>A contact with its direction, in place of the game's bare shout. False to leave it to the shout.</summary>
    private bool ReportContact(Mate mate, Vector3 enemy)
    {
        try
        {
            // Not over the player, who may be giving an order
            if (_disposed || !PanelSettings.Enabled || IsBusy || mate.IsQuiet
                || PlaceLines.Shout(FromPlayer(enemy), PlaceAt(enemy), PanelSettings.Language, CallReader.Word(mate.Info.Number, PanelSettings.Language)) is not { } line)
            {
                return false;
            }

            SayAsMate(mate, line.Text, EPhraseTrigger.OnFirstContact, once: !line.Repeats);
            return true;
        }
        catch (Exception e)
        {
            Minds.Tell(e);
            return false;
        }
    }

    /// <summary>What a teammate answers to a question about where things are. Null for the languages without lines.</summary>
    private string? AnswerWhere(Question question, IReadOnlyList<Mate> called)
    {
        var language = PanelSettings.Language;
        switch (question)
        {
            case Question.You:
                return PlaceLines.Positions(called.Select(mate => new Whereabouts(CallReader.Word(mate.Info.Number, language) ?? mate.Info.Name, FromPlayer(mate.Bot.Position), PlaceAt(mate.Bot.Position))).ToArray(), language);
            case Question.Exit:
                var exit = PlaceFinder.Exits(KnownPlaces, _player.Position.x, _player.Position.z).FirstOrDefault();
                return PlaceLines.Exit(exit?.Name, exit == null ? default : FromPlayer(new Vector3(exit.X, exit.Y, exit.Z)), language);
            case Question.Enemies:
                return SeenEnemies().OrderBy(enemy => Vector3.Distance(enemy, _player.Position)).Take(1)
                    .Select(enemy => PlaceLines.Contact(FromPlayer(enemy), PlaceAt(enemy), language)).FirstOrDefault() ?? PlaceLines.NoEnemies(language);
            default:
                return null;
        }
    }

    /// <summary>The same facts for the AI, so that it needn't invent any.</summary>
    private string[] Surroundings(Mate mate)
    {
        try
        {
            var here = _player.Position;
            return
            [
                PlaceLines.Fact("You", FromPlayer(mate.Bot.Position), PlaceAt(mate.Bot.Position)),
                .. _squad.Listening.Where(other => other != mate).Select(other => PlaceLines.Fact(other.Info.Name, FromPlayer(other.Bot.Position), PlaceAt(other.Bot.Position))),
                .. SeenEnemies().Take(4).Select(enemy => PlaceLines.Fact("An enemy the team has seen", FromPlayer(enemy), PlaceAt(enemy))),
                .. PlaceFinder.Exits(KnownPlaces, here.x, here.z).Take(3).Select(exit => PlaceLines.Fact($"Exit \"{exit.Name}\"", FromPlayer(new Vector3(exit.X, exit.Y, exit.Z)), null)),
            ];
        }
        catch (Exception e)
        {
            // Talking works without it
            Minds.Tell(e);
            return [];
        }
    }

    /// <summary>Where a teammate sees an enemy, or saw them less than half a minute ago. Never where nobody has looked.</summary>
    private IEnumerable<Vector3> SeenEnemies() => _squad.Listening
        .Select(mate => mate.Bot.Memory.GoalEnemy)
        .Where(enemy => enemy?.Person != null && (enemy.IsVisible || (enemy.HaveSeenPersonal && Time.time - enemy.PersonalLastSeenTime < 30f)))
        .DistinctBy(enemy => enemy!.Person.ProfileId)
        .Select(enemy => enemy!.IsVisible ? enemy.Person.Position : enemy.PersonalLastPos);

    /// <summary>The one of the game's own compass: each map has its own.</summary>
    private static Vector3 North()
    {
        var level = Singleton<LevelSettings>.Instantiated ? Singleton<LevelSettings>.Instance : UnityEngine.Object.FindObjectOfType<LevelSettings>();
        var north = level != null ? level.NorthVector : Vector3.forward;
        Plugin.Logger.LogInfo(level != null ? $"North on this map: {level.NorthDirection:0} degrees, along {north.x:0.00}, {north.z:0.00}" : "North on this map is not known, taken along Z");
        return north;
    }

    private string? PlaceAt(Vector3 point) => PlaceFinder.At(KnownPlaces, point.x, point.z)?.Name;

    private Bearing FromPlayer(Vector3 point)
    {
        var north = _north ??= North();
        return Bearing.Between(_player.Position.x, _player.Position.z, point.x, point.z, north.x, north.z);
    }
}
