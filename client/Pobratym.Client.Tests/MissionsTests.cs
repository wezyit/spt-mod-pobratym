using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class MissionsTests
{
    private const string Customs = "56f40101d2720b2a4d8b45d6";

    private static readonly Mission Debut = new("Esordio", "Prapor", "Ehi, soldato.\n\nHo un lavoro.",
    [
        new("Consegna l'oggetto: MP-133", false, GoalPlace.Outside, 0, 2),
        new("Elimina gli Scav", false, GoalPlace.Here, 2, 5),
    ]);
    private static readonly Mission Chemistry = new("Esperimenti chimici", "", "", [new("Nascondi un tubo nel laboratorio medico", false, GoalPlace.Here, 0, 1, new Bearing(118f, 0), "Dormitori")]);
    private static readonly Mission Far = new("Tarkov Ruvido", "", "", [new("Individua la mina a Ground Zero", false, GoalPlace.Elsewhere)]);
    private static readonly Mission Fuel = new("Carenza di carburante", "", "", [new("Trova il carburante", false, GoalPlace.Anywhere, 0, 3)]);
    private static readonly Mission Ready = new("Conoscenza", "", "", [new("Consegna il cibo", true, GoalPlace.Outside)], true);

    [Theory]
    [InlineData(Customs, "bigmap", true)]
    [InlineData(Customs, "Woods", false)]
    [InlineData("55f2d3fd4bdc2d5f408b4567", "factory4_night", true)]
    [InlineData("653e6760052c01c1c805532f", "Sandbox_high", true)]
    [InlineData("5714dbc024597771384a510d", "interchange", true)]
    [InlineData("any", "bigmap", null)]
    [InlineData("a map of another mod", "bigmap", null)]
    public void Knows_the_map_of_a_mission(string wanted, string raid, bool? here) => Assert.Equal(here, MissionMaps.Matches(wanted, raid));

    [Fact]
    public void Knows_where_a_goal_is()
    {
        Assert.Equal(GoalPlace.Outside, MissionMaps.Place(true, Customs, [], false, false, "bigmap"));
        Assert.Equal(GoalPlace.Here, MissionMaps.Place(false, "any", ["Woods", "bigmap"], false, false, "bigmap"));
        Assert.Equal(GoalPlace.Elsewhere, MissionMaps.Place(false, "any", ["Woods"], false, false, "bigmap"));
        Assert.Equal(GoalPlace.Here, MissionMaps.Place(false, Customs, [], true, false, "bigmap"));
        Assert.Equal(GoalPlace.Elsewhere, MissionMaps.Place(false, Customs, [], false, false, "Woods"));
        // For any map, but at a precise point: the map that has it is the right one
        Assert.Equal(GoalPlace.Here, MissionMaps.Place(false, "any", [], true, true, "Woods"));
        Assert.Equal(GoalPlace.Elsewhere, MissionMaps.Place(false, "any", [], true, false, "Woods"));
        Assert.Equal(GoalPlace.Anywhere, MissionMaps.Place(false, "any", [], false, false, "Woods"));
    }

    [Fact]
    public void The_ai_knows_what_there_is_to_do()
    {
        var facts = MissionFacts.For([Far, Fuel, Ready, Debut, Chemistry], "Customs");
        Assert.Equal("This raid is on the map Customs.", facts[0]);
        Assert.Equal("- \"Esordio\" from Prapor, to do on this map. The trader said: Ehi, soldato. Ho un lavoro.", facts[1]);
        Assert.Equal("  - [to do here] Elimina gli Scav (2 of 5 done, 3 still to go)", facts[2]);
        Assert.StartsWith("  - [after the raid] Consegna l'oggetto: MP-133", facts[3]);
        Assert.Contains("  - [to do here] Nascondi un tubo nel laboratorio medico (the spot: 120 metres north of the player, near Dormitori)", facts);
        Assert.Contains("- \"Carenza di carburante\", on any map unless its words name one.", facts);
        Assert.Contains("- Finished, only to be handed in to the trader after the raid: \"Conoscenza\".", facts);
        Assert.Contains("- Accepted, but nothing to do for them here: \"Tarkov Ruvido\".", facts);
    }

    [Fact]
    public void Many_missions_stay_short()
    {
        var facts = MissionFacts.For(Enumerable.Range(0, 40).Select(i => Debut with { Name = $"M{i}", Story = new string('a', 2000) }).ToArray(), "Customs");
        Assert.True(facts.Sum(line => line.Length) < 4000);
        Assert.Contains("Also open", facts[^1]);
    }

    [Fact]
    public void The_prompt_tells_the_missions()
    {
        var mate = new MateSituation("Vuk", "Assault", "Balanced", "it", 50, 5f, 1f, false, []);
        Assert.DoesNotContain("mission", MatePrompt.Build(mate));
        Assert.Contains("no open mission", MatePrompt.Build(mate with { Missions = [] }));
        var prompt = MatePrompt.Build(mate with { Missions = MissionFacts.For([Debut], "Customs") });
        Assert.Contains("Elimina gli Scav (2 of 5 done, 3 still to go)", prompt);
        Assert.Contains("up to 30 when they ask about a mission", prompt);
    }

    [Theory]
    [InlineData("Cosa dobbiamo fare?", true)]
    [InlineData("Ragazzi, qual è la missione?", true)]
    [InlineData("Vuk, dov'è l'obiettivo?", true)]
    [InlineData("Quanto manca per la missione?", true)]
    [InlineData("Avete visto la quest di Prapor?", true)]
    [InlineData("What do we have to do?", true)]
    [InlineData("Quanto manca all'uscita?", false)]
    [InlineData("Dove siete?", false)]
    [InlineData("Questa casa è vuota", false)]
    public void Reads_questions_about_missions(string said, bool asks)
    {
        Assert.Equal(asks, MissionReader.Asks(said));
        Assert.Equal(Order.None, OrderReader.Read(said, ["Vuk"]).Order);
    }

    private static Mission Two(bool first, bool second) => new("Esordio", "Prapor", "",
        [new("Elimina gli Scav", first, GoalPlace.Here, 0, 5, Id: "a"), new("Sopravvivi", second, GoalPlace.Here, Id: "b")]);

    [Fact]
    public void Recalls_the_mission_once_at_the_start()
    {
        var watch = new MissionWatch();
        Assert.Null(watch.Look([Two(false, false)], true, 100f));
        Assert.Null(watch.Look([Two(false, false)], false, 125f));
        var remark = watch.Look([Fuel, Two(false, false)], true, 130f)!;
        Assert.Equal("Ricordati la missione, Esordio: Elimina gli Scav, 0 su 5.", MissionLines.Say(remark, "it"));
        Assert.Null(watch.Look([Two(false, false)], true, 200f));
    }

    [Fact]
    public void Recalls_nothing_when_late_asked_or_elsewhere()
    {
        var late = new MissionWatch();
        late.Look([Debut], false, 0f);
        Assert.Null(late.Look([Debut], true, 300f));
        var asked = new MissionWatch();
        asked.Look([Debut], true, 0f);
        asked.Asked();
        Assert.Null(asked.Look([Debut], true, 30f));
        var far = new MissionWatch();
        far.Look([Far, Fuel], true, 0f);
        Assert.Null(far.Look([Far, Fuel], true, 30f));
    }

    [Fact]
    public void Notices_what_gets_done()
    {
        var watch = new MissionWatch();
        watch.Asked();
        Assert.Null(watch.Look([Two(false, false)], true, 0f));
        // During a fight it waits
        Assert.Null(watch.Look([Two(true, false)], false, 10f));
        Assert.Equal("Una in meno. Per Esordio ci manca: Sopravvivi.", MissionLines.Say(watch.Look([Two(true, false)], true, 40f)!, "it"));
        Assert.Null(watch.Look([Two(true, false)], true, 80f));
        Assert.Equal("Fatto. Per Esordio qui abbiamo finito.", MissionLines.Say(watch.Look([Two(true, true)], true, 90f)!, "it"));
    }

    [Fact]
    public void Old_news_is_not_told()
    {
        var watch = new MissionWatch();
        watch.Asked();
        // Done in another raid
        Assert.Null(watch.Look([Two(true, false)], true, 0f));
        Assert.Null(watch.Look([Two(true, true)], false, 10f));
        Assert.Null(watch.Look([Two(true, true)], true, 120f));
    }

    [Fact]
    public void Answers_without_the_ai()
    {
        Assert.Equal("Esordio: Elimina gli Scav, 2 su 5.", MissionLines.Say([Fuel, Debut], "it"));
        Assert.Equal("Esperimenti chimici: Nascondi un tubo nel laboratorio medico. 120 metri a nord, zona Dormitori.", MissionLines.Say([Chemistry], "it"));
        Assert.Equal("Carenza di carburante: Trova il carburante, 0 of 3.", MissionLines.Say([Far, Fuel], "en"));
        Assert.Equal("Qui non abbiamo missioni da fare.", MissionLines.Say([Far, Ready], "it"));
        Assert.Null(MissionLines.Say([Debut], "fr"));
    }
}
