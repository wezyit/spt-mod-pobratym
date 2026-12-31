using System.Text.Json;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class OrderReaderTests
{
    private static readonly string[] Names = ["Vuk", "Sokil", "Bereza"];

    [Theory]
    [InlineData("Seguimi!", Order.Follow, null)]
    [InlineData("Vuk, vieni qui.", Order.Come, "Vuk")]
    [InlineData("Resta con me", Order.Follow, null)]
    [InlineData("Non seguirmi, Sokil", Order.Hold, "Sokil")]
    [InlineData("Fermi, aspettate qui", Order.Hold, null)]
    [InlineData("Sokol, vai là", Order.Go, "Sokil")]
    [InlineData("Vai avanti e poi aspetta", Order.Go, null)]
    [InlineData("Vuc fermati", Order.Hold, "Vuk")]
    [InlineData("Cover me!", Order.Guard, null)]
    [InlineData("Bereza, hold position", Order.Hold, "Bereza")]
    [InlineData("Move up", Order.Go, null)]
    [InlineData("Vuoi mangiare qualcosa?", Order.None, null)]
    [InlineData("Come stai, Vuk?", Order.None, "Vuk")]
    [InlineData("Arrenditi, mani in alto!", Order.None, null)]
    [InlineData("Fermi, non sparate!", Order.HoldFire, null)]
    [InlineData("Vuk, cessa il fuoco", Order.HoldFire, "Vuk")]
    [InlineData("Hold your fire", Order.HoldFire, null)]
    [InlineData("Vuk, stai zitto!", Order.Quiet, "Vuk")]
    [InlineData("Mettetevi al riparo!", Order.Cover, null)]
    [InlineData("Vuk, copriti", Order.Cover, "Vuk")]
    [InlineData("Copritemi", Order.Guard, null)]
    [InlineData("Take cover!", Order.Cover, null)]
    [InlineData("Lasciami parlare", Order.Quiet, null)]
    [InlineData("Let me talk", Order.Quiet, null)]
    [InlineData("Fuoco a volontà!", Order.OpenFire, null)]
    [InlineData("Sokil, spara", Order.Fire, "Sokil")]
    [InlineData("Aiutami, mi stanno sparando.", Order.Help, null)]
    [InlineData("Vuk, ci sparano!", Order.Help, "Vuk")]
    [InlineData("I'm under fire, help!", Order.Help, null)]
    [InlineData("Aiuto, sono ferito", Order.Heal, null)]
    [InlineData("Chi sta sparando?", Order.None, null)]
    [InlineData("non parate, non parate", Order.HoldFire, null)]
    [InlineData("parate, parate, parate", Order.Fire, null)]
    [InlineData("Nos parate.", Order.HoldFire, null)]
    [InlineData("segumi", Order.Follow, null)]
    [InlineData("Seguitemi tutti", Order.Follow, null)]
    [InlineData("Bereza, seguimi", Order.Follow, "Bereza")]
    [InlineData("Tre e quattro, venite da me.", Order.Come, null)]
    [InlineData("Skuadra. Tornaate da me.", Order.Come, null)]
    [InlineData("Squadra con me. Veloci.", Order.Follow, null)]
    [InlineData("Non aprite il fuoco.", Order.HoldFire, null)]
    [InlineData("Abbassate le armi.", Order.HoldFire, null)]
    [InlineData("Fokko, fokko.", Order.Fire, null)]
    [InlineData("Due, uccidilo.", Order.Fire, null)]
    [InlineData("Contatto davanti.", Order.Contact, null)]
    [InlineData("Contatto davanti. Non sparate. Sembra tranquillo.", Order.HoldFire, null)]
    [InlineData("Contatto nostro. Sparate, sparate. Fuoco, fuoco.", Order.Fire, null)]
    [InlineData("Nessun contatto", Order.None, null)]
    // As the local speech recognition writes them
    [InlineData("Agirate", Order.Flank, null)]
    [InlineData("Agirate a destra", Order.Right, null)]
    [InlineData("Copria destra", Order.Right, null)]
    [InlineData("Copria sinistra", Order.Left, null)]
    [InlineData("Cuoco libero", Order.OpenFire, null)]
    [InlineData("Cuapolibero", Order.OpenFire, null)]
    [InlineData("Reazione immediata!", Order.Drill, null)]
    [InlineData("Tornate in formazione!", Order.FormUp, null)]
    [InlineData("Tutti, tornate informazione.", Order.FormUp, null)]
    [InlineData("In colonna", Order.Column, null)]
    [InlineData("Formazione a cuneo", Order.Wedge, null)]
    [InlineData("Mettetevi in linea!", Order.Line, null)]
    [InlineData("Rompete la formazione", Order.Loose, null)]
    [InlineData("Copritemi mentre looto", Order.Guard, null)]
    [InlineData("Copritevi!", Order.Cover, null)]
    // From the raid with 0.23.0
    [InlineData("No, che si spara. Sei tranquillo, Dè.", Order.None, null)]
    [InlineData("Abbassalo tu, spariamo.", Order.None, null)]
    [InlineData("Abbassa quel fucile o spariamo!", Order.None, null)]
    [InlineData("Contatti e battuti.", Order.None, null)]
    [InlineData("Spalate, spalate.", Order.Fire, null)]
    [InlineData("Obiettivo a destra.", Order.Contact, null)]
    [InlineData("Tango a ore 12. Obiettivo a ore 12, aiutatemi.", Order.Help, null)]
    [InlineData("Dov'è l'obiettivo?", Order.None, null)]
    [InlineData("RAI!", Order.Drill, null)]
    [InlineData("Tirate le granate, sono ferito.", Order.Grenade, null)]
    [InlineData("Vuk, lancia una granata!", Order.Grenade, "Vuk")]
    [InlineData("Granata!", Order.None, null)]
    [InlineData("Tutti alle sue trazioni.", Order.Follow, null)]
    [InlineData("Due, copri a destra", Order.Right, null)]
    [InlineData("Vuk, aggira da sinistra", Order.Left, "Vuk")]
    [InlineData("Aggirateli", Order.Flank, null)]
    [InlineData("Contatto a destra", Order.Contact, null)]
    [InlineData("Fuoco libero", Order.OpenFire, null)]
    [InlineData("", Order.None, null)]
    public void Reads(string text, Order order, string? name) => Assert.Equal(new HeardOrder(order, name), OrderReader.Read(text, Names));
}

public class InsistTests
{
    [Theory]
    [InlineData(2f, false, 40f, 60f, true)]
    [InlineData(2f, true, 40f, 60f, true)]
    [InlineData(2f, true, 6f, 60f, false)]
    [InlineData(2f, false, 40f, 0.5f, false)]
    [InlineData(20f, false, 40f, 60f, false)]
    public void AnOrderInAFightLastsAWhile(float sinceOrder, bool sees, float distance, float sinceHit, bool insists) =>
        Assert.Equal(insists, Manners.Insists(sinceOrder, sees, distance, sinceHit));
}

public class MateTalkTests
{
    [Fact]
    public void Reads_an_order_and_an_answer() =>
        Assert.Equal(new MateReply(Order.Hold, "Resto qui."), MateReply.Parse("```json\n{\"order\":\"HOLD\",\"say\":\" Resto qui. \"}```"));

    [Theory]
    [InlineData("Dok, curami", Order.Heal, "Dok")]
    [InlineData("vieni a curarmi", Order.Heal, null)]
    [InlineData("sono ferito, mi serve un medico", Order.Heal, null)]
    [InlineData("I need a medic, heal me", Order.Heal, null)]
    [InlineData("mi serve un medikit", Order.None, null)]
    [InlineData("sei proprio curioso", Order.None, null)]
    [InlineData("how is your health", Order.None, null)]
    [InlineData("Batia, vieni qui", Order.Come, "Batya")]
    public void Asking_for_treatment_is_an_order(string said, Order order, string? name) =>
        Assert.Equal(new HeardOrder(order, name), OrderReader.Read(said, ["Kapral", "Zek", "Batya", "Dok"]));

    [Fact]
    public void A_medic_saves_what_matters_first_and_runs_out()
    {
        Wound[] wounds = [new(6, 0f, 65f, false), new(1, 5f, 85f, false), new(4, 60f, 60f, true), new(0, 35f, 35f, false), new(3, 30f, 60f, false)];
        var plan = Treatment.Plan(wounds, 500f);
        Assert.Equal([1, 3, 4, 6], plan.Select(care => care.Part));
        Assert.Equal(new Care(1, 80f, false, 80f), plan[0]);
        Assert.Equal(new Care(4, 0f, false, 20f), plan[2]);
        Assert.True(plan[3].Restore);

        var little = Treatment.Plan(wounds, 50f);
        Assert.Equal(new Care(1, 50f, false, 50f), Assert.Single(little));
        Assert.Empty(Treatment.Plan(wounds, 0f));
        Assert.Empty(Treatment.Plan([new Wound(0, 35f, 35f, false)], 500f));
        Assert.True(Treatment.Plan(wounds, 130f).Sum(care => care.Cost) <= 130f);
    }

    [Fact]
    public void A_scav_does_not_think_they_are_a_soldier_of_a_company()
    {
        var mate = new MateSituation("Dok", "Support", "Careful", "it", 50, 5f, 1f, false, [], "Russian", Medic: true, Scav: true);
        Assert.DoesNotContain("PMC", MatePrompt.Build(mate));
        Assert.DoesNotContain("PMC", MatePrompt.Meddle(mate, true, "ru"));
        Assert.Contains("You are the medic", MatePrompt.Build(mate));
        Assert.Equal(Order.Heal, MateReply.Parse("""{"order":"heal","say":"Arrivo"}""")!.Order);
    }

    [Fact]
    public void The_personal_file_reaches_the_ai_only_when_there_is_one()
    {
        var mate = new MateSituation("Vuk", "Assault", "Balanced", "it", 50, 5f, 1f, false, [], HotHeaded: 70);
        Assert.DoesNotContain("personal file", MatePrompt.Build(mate));
        Assert.Contains("Family: Zlata", MatePrompt.Build(mate with { Background = "Family: Zlata" }));
    }

    [Fact]
    public void They_tease_about_a_raid_for_sure_once_and_then_let_it_go()
    {
        var old = new Grudge("a", 3, "Customs", 1, true, "Head", Teased: GrudgeBook.Enough);
        var worn = new Grudge("b", 1, "Customs", 2, true, "Chest", Teased: 1);
        var fresh = new Grudge("c", 0, "Ground Zero", 3, false, "LeftLeg");
        Victim[] victims = [new("1", "Vuk", [worn, old]), new("2", "Bereza", [fresh])];
        Assert.Equal("Bereza", GrudgeBook.Pick(victims, 0.99)!.Value.Victim.Name);
        Assert.Null(GrudgeBook.Pick([new("1", "Vuk", [worn, old])], 0.9));
        Assert.Equal(worn, GrudgeBook.Pick([new("1", "Vuk", [old, worn])], 0.1)!.Value.Grudge);
        Assert.Null(GrudgeBook.Pick([new("1", "Vuk", [old])], 0));
    }

    [Fact]
    public void The_ai_knows_who_was_shot_from_its_own_side()
    {
        Victim[] victims = [new("1", "Vuk", [new("a", 1, "Customs", 3, true, "LeftLeg")]), new("2", "Bereza", [new("b", -1, "", 1, false, "")])];
        var facts = GrudgeBook.Facts(victims, "Vuk");
        Assert.Equal("In a raid yesterday on Customs the player, who is on your side, shot you 3 times, in the leg and killed you. Somehow you got patched up.", facts[0]);
        Assert.Equal("Earlier in this same raid the player, who is on your side, shot Bereza once.", facts[1]);
        var mate = new MateSituation("Vuk", "Assault", "Balanced", "it", 50, 5f, 1f, false, []);
        Assert.DoesNotContain("not forgotten", MatePrompt.Build(mate));
        Assert.Contains("shot Bereza once", MatePrompt.Build(mate with { Grudges = facts }));
        Assert.Contains("shot you 3 times", MatePrompt.Tease(mate, facts[0]));
        Assert.All(new[] { true, false }, mine => Assert.All(new[] { true, false }, killed => Assert.NotNull(GrudgeLines.Tease("Vuk", mine, killed, "it"))));
    }

    [Fact]
    public void Thirst_comes_late_is_asked_a_few_times_and_goes_away_with_a_drink()
    {
        var appetite = new Appetite(start: 100f, luck: 0.5f);
        Assert.Equal(Craving.None, appetite.Now(100f + 9 * 60f));
        var thirsty = 100f + 17 * 60f;
        Assert.Equal(Craving.Thirst, appetite.Now(thirsty));
        Assert.False(appetite.HasAsked(Craving.Thirst));
        Assert.True(appetite.Complains(Craving.Thirst, thirsty));
        Assert.True(appetite.HasAsked(Craving.Thirst));
        Assert.False(appetite.Complains(Craving.Thirst, thirsty + 60f));
        Assert.True(appetite.Complains(Craving.Thirst, thirsty + 301f));
        Assert.True(appetite.Complains(Craving.Thirst, thirsty + 602f));
        Assert.False(appetite.Complains(Craving.Thirst, thirsty + 5000f));
        appetite.Satisfy(Craving.Thirst, thirsty + 602f);
        Assert.False(appetite.HasAsked(Craving.Thirst));
        Assert.Equal(Craving.Hunger, appetite.Now(100f + 27 * 60f));
    }

    [Fact]
    public void An_unknown_order_is_only_talk() => Assert.Equal(new MateReply(Order.None, "Eh?"), MateReply.Parse("{\"order\":\"dance\",\"say\":\"Eh?\"}"));

    [Theory]
    [InlineData("Va bene, resto qui.")]
    [InlineData("{\"order\": \"hold\"")]
    [InlineData("{\"order\": }")]
    public void Refuses_what_is_not_json(string text) => Assert.Null(MateReply.Parse(text));

    [Fact]
    public void Every_order_has_a_line_in_italian()
    {
        foreach (var order in Enum.GetValues<Order>().Where(order => order != Order.None))
        {
            Assert.NotNull(MateLines.For(order, "it"));
        }

        Assert.Null(MateLines.For(Order.Go, "de"));
    }

    [Theory]
    [InlineData(Order.Follow)]
    [InlineData(Order.Come)]
    [InlineData(Order.Help)]
    public void Nobody_says_they_are_with_the_player_from_far_away(Order order)
    {
        for (var i = 0; i < 30; i++)
        {
            foreach (var language in new[] { "it", "en" })
            {
                var line = MateLines.For(order, language, 63f)!;
                Assert.Contains("100", line);
                Assert.False(MateLines.ClaimsToBeThere(line));
            }
        }

        Assert.True(MateLines.ClaimsToBeThere("Sì, sono con te."));
        Assert.False(MateLines.ClaimsToBeThere("Arrivo, dammi un secondo."));
    }

    [Fact]
    public void Nobody_sounds_closer_than_they_are()
    {
        for (var metres = 15.5f; metres < 400f; metres += 0.5f)
        {
            Assert.True(MateLines.SaidMetres(metres) >= metres);
        }

        Assert.Equal([30, 50, 100, 100, 150], new[] { 16f, 41f, 51f, 100f, 101f }.Select(MateLines.SaidMetres));
    }

    [Fact]
    public void Whoever_gets_nowhere_looks_for_another_way_and_is_then_brought_back()
    {
        var way = new Headway();
        var still = new System.Numerics.Vector3(10f, 0f, 10f);
        var said = new List<WayOut>();
        for (var now = 0f; now < 23f; now += 0.3f)
        {
            said.Add(way.Judge(still, now));
        }

        Assert.Equal([WayOut.AnotherWay, WayOut.Unstick, WayOut.BringBack, WayOut.BringBackAnyway], said.Where(one => one != WayOut.None).Distinct());

        way.Rest();
        for (var now = 20f; now < 60f; now += 0.3f)
        {
            Assert.Equal(WayOut.None, way.Judge(still with { X = now * 3f }, now));
        }
    }
}

public class StuckTests
{
    [Fact]
    public void Calling_again_someone_who_is_stuck_does_not_start_the_count_anew()
    {
        // As in the raid of 0.31.0, with an order every five seconds
        var way = new Headway();
        var said = new List<WayOut>();
        for (var step = 0; step < 75; step++)
        {
            if (step % 17 == 0)
            {
                way.NewOrder(step * 0.3f);
            }

            said.Add(way.Judge(new(10f, 0f, 10f), step * 0.3f));
        }

        Assert.Contains(WayOut.BringBackAnyway, said);
    }

    [Fact]
    public void An_order_to_someone_who_was_free_starts_from_scratch()
    {
        var way = new Headway();
        way.Judge(default, 0f);
        way.NewOrder(2f);
        Assert.Equal(WayOut.None, way.Judge(default, 2f));
        Assert.Equal(WayOut.None, way.Judge(default, 3.4f));
    }
}

public class MannersTests
{
    [Fact]
    public void Reads_the_team_as_the_server_writes_it()
    {
        const string json = """{"ok":true,"mates":[{"id":"50627261747900000000a001","name":"Vuk","style":"Assault","temper":"Balanced","voice":"im_nicola","language":"it","talkativeness":50}],"error":null}""";
        var team = JsonSerializer.Deserialize<TeamReply>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(new MateInfo("50627261747900000000a001", "Vuk", "Assault", "Balanced", "im_nicola", "it", 50), Assert.Single(team!.Mates!));
    }

    [Fact]
    public void Small_steps_of_the_player_dont_make_them_walk()
    {
        var near = 5f + 1.5f;
        Assert.False(Manners.ShouldCatchUp(5f, near, moving: false));
        Assert.True(Manners.ShouldCatchUp(5f, near, moving: true));
        Assert.True(Manners.ShouldCatchUp(5f, 20f, moving: false));
    }

    [Fact]
    public void They_run_when_far_and_sneak_when_the_player_does()
    {
        Assert.True(Manners.PaceFor(40f, playerSprints: false, playerPose: 0f).Sprint);
        Assert.True(Manners.PaceFor(10f, playerSprints: true, playerPose: 1f).Sprint);
        var sneaking = Manners.PaceFor(10f, playerSprints: false, playerPose: 0.2f);
        Assert.False(sneaking.Sprint);
        Assert.True(sneaking.Pose < 0.5f);
    }

    [Fact]
    public void Only_the_hot_headed_ignore_an_order_to_hold_fire()
    {
        Assert.Equal(0f, Manners.ChanceToKeepShooting(15, justHit: true));
        Assert.True(Manners.ChanceToKeepShooting(90, justHit: false) > Manners.ChanceToKeepShooting(40, justHit: false));
        Assert.True(Manners.ChanceToKeepShooting(90, justHit: true) > Manners.ChanceToKeepShooting(90, justHit: false));
        Assert.InRange(Manners.ChanceToKeepShooting(100, justHit: true), 0.5f, 0.7f);
    }

    [Fact]
    public void Told_not_to_shoot_they_only_answer_whoever_fires_at_the_team_and_then_stop_again()
    {
        Assert.False(Manners.MayDefend(float.MaxValue));
        Assert.True(Manners.MayDefend(1f));
        Assert.False(Manners.MayDefend(15f));
        // The PMC of the raid with 0.26.0, still six metres away
        Assert.True(Manners.MayDefend(27f, 6f, 100f));
        Assert.False(Manners.MayDefend(27f, 60f, 100f));
        Assert.False(Manners.MayDefend(27f, 6f, 5f));
        Assert.False(Manners.MayDefend(120f, 6f, 300f));
    }

    [Fact]
    public void Whoever_attacks_the_team_is_shot_at_even_on_the_way_back()
    {
        Assert.False(Manners.Fights("Careful", sees: true, underFire: false, sinceSeen: 0f, comingBack: true));
        Assert.True(Manners.Fights("Careful", sees: true, underFire: false, sinceSeen: 0f, comingBack: true, seesAttacker: true));
    }

    [Fact]
    public void They_see_as_far_as_people_do()
    {
        Assert.Equal(80f, Manners.SeesUpTo(zoom: 1f, threat: -1f));
        Assert.True(Manners.SeesUpTo(zoom: 6f, threat: -1f) is > 100f and < 200f);
        // Whoever fires from 180 m gives themselves away, but not from the other side of the map
        Assert.True(Manners.SeesUpTo(zoom: 1f, threat: 180f) > 180f);
        Assert.Equal(250f, Manners.SeesUpTo(zoom: 1f, threat: 600f));
    }

    [Fact]
    public void An_unseen_shooter_is_known_only_roughly()
    {
        Assert.Equal(4f, Manners.Vagueness(5f));
        Assert.Equal(25f, Manners.Vagueness(100f));
        Assert.Equal(30f, Manners.Vagueness(400f));
    }

    [Fact]
    public void Nobody_turns_their_back_to_an_enemy_who_is_close_or_attacking()
    {
        Assert.True(Manners.MustFace(sees: true, attacksTeam: false, enemyDistance: 25f));
        Assert.True(Manners.MustFace(sees: true, attacksTeam: true, enemyDistance: 90f));
        Assert.False(Manners.MustFace(sees: true, attacksTeam: false, enemyDistance: 70f));
        Assert.False(Manners.MustFace(sees: false, attacksTeam: true, enemyDistance: 10f));
    }

    [Fact]
    public void A_careful_one_gives_up_a_chase_sooner()
    {
        Assert.False(Manners.Fights("Careful", sees: false, underFire: false, sinceSeen: 10f, comingBack: false));
        Assert.True(Manners.Fights("Aggressive", sees: false, underFire: false, sinceSeen: 10f, comingBack: false));
        Assert.True(Manners.ComesBack(Manners.Leash("Careful"), 25f, false));
        Assert.False(Manners.ComesBack(Manners.Leash("Aggressive"), 50f, false));
    }

    [Fact]
    public void Too_far_from_the_player_an_enemy_in_sight_is_let_go_but_not_one_who_shoots_at_them()
    {
        // Vuk in the raid of 29 December
        var comingBack = Manners.ComesBack(35f, 63f, false);
        Assert.True(comingBack);
        Assert.False(Manners.Fights("Balanced", sees: true, underFire: false, sinceSeen: 0f, comingBack));
        Assert.True(Manners.Fights("Balanced", sees: true, underFire: true, sinceSeen: 0f, comingBack));
        // Until well inside, not just at the edge
        Assert.True(Manners.ComesBack(35f, 30f, comingBack));
        Assert.False(Manners.ComesBack(35f, 20f, comingBack));
    }

    [Theory]
    [InlineData("Free", false, false, false, true)]
    [InlineData("WhenAttacked", false, false, false, false)]
    [InlineData("WhenAttacked", true, false, false, true)]
    [InlineData("OnOrder", true, false, false, false)]
    [InlineData("OnOrder", false, true, false, true)]
    // Nobody lets themselves be shot
    [InlineData("OnOrder", false, false, true, true)]
    public void The_player_chooses_when_they_shoot(string fire, bool attacked, bool told, bool hit, bool may) =>
        Assert.Equal(may, Manners.MayShoot(fire, attacked, told, hit));

    [Fact]
    public void What_the_player_chose_goes_before_the_job_and_the_temper()
    {
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        MateInfo Read(string rest) => System.Text.Json.JsonSerializer.Deserialize<MateInfo>(
            $$"""{"id":"a","name":"Vuk","style":"Marksman","temper":"Careful","voice":"x","language":"it","talkativeness":50{{rest}}}""", web)!;
        // A server from before the choice
        Assert.Equal((14f, 20f, "Free", "Low"), (Read("").Near, Read("").Far, Read("").Fire, Read("").Initiative));
        var chosen = Read(""","distance":7,"chase":80,"fire":"OnOrder","initiative":"High" """);
        Assert.Equal((7f, 80f, "OnOrder", "High"), (chosen.Near, chosen.Far, chosen.Fire, chosen.Initiative));
        Assert.Equal(0f, Manners.Roams("Low", 5f));
        Assert.True(Manners.Roams("High", 5f) > Manners.Roams("Medium", 5f));
    }

    [Fact]
    public void Followers_have_a_place_each_and_none_in_front() =>
        Assert.Equal(4, Enumerable.Range(0, 4).Select(nth => Roles.Behind("Assault", nth)).Where(angle => Math.Abs(angle) > 90f).Distinct().Count());
}
