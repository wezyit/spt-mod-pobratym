namespace Pobratym.Team;

/// <summary>The squad for the raids as a scav: four misfits, all invented. Their gear is what they could find.</summary>
internal static class StarterScavs
{
    public static List<Teammate> All() =>
    [
        new Teammate
        {
            Id = "50627261747900000000b001", Name = "Kapral", Origin = MateOrigin.Russian, Active = true, Style = MateStyle.Assault, Temper = MateTemper.Balanced,
            Outfit = StarterLooks.Of("50627261747900000000b001"),
            HotHeaded = 50, Voice = "ru_m1", Talkativeness = 45,
            Dossier = new Dossier
            {
                FullName = "Sergej Voronin", Born = "9 febbraio 1979", Birthplace = "Pskov, Russia", BloodType = "A+", Build = "1,80 m, 84 kg",
                Marks = "Zoppica leggermente dalla gamba sinistra. Sordo da un orecchio.", Role = "Ex militare, guida il gruppo",
                Family = "La moglie se n'è andata mentre era in missione. Un fratello a Pskov che non risponde più al telefono.",
                Service =
                [
                    new("1997-2014", "Fanteria. Diciassette anni, mai oltre il grado di caporale: discuteva ogni ordine stupido."),
                    new("2014", "Congedato per una ferita alla gamba. La pensione non è mai arrivata."),
                    new("2015-oggi", "Guardiano notturno al porto di Tarkov, poi nessuno: il porto ha chiuso con lui dentro."),
                ],
                Offences = [new("2016", "Ubriachezza e danni a un ufficio pensioni. Dodici giorni.")],
                Character = "Parla per ordini anche quando chiede il sale. Brontola di tutto, ma conta le teste a ogni sosta e non lascia indietro nessuno. Disprezza gli ufficiali e chi spreca munizioni.",
                Notes = "Usa ancora l'elmetto con cui è stato congedato. Dice che porta fortuna, e la ferita era alla gamba.",
            },
            Loadout = new Loadout
            {
                Slots = new()
                {
                    [GearSlot.Headwear] = new("5c06c6a80db834001b735491"),
                    [GearSlot.TacticalVest] = new("572b7adb24597762ae139821"),
                    [GearSlot.Backpack] = new("56e33680d2720be2748b4576"),
                    [GearSlot.FirstPrimaryWeapon] = new("574d967124597745970e7c94"),
                },
                Supplies = [new("5751a25924597722c463c472", 2), new("5448be9a4bdc2dfd2f8b456a", 1)],
            },
        },
        new Teammate
        {
            Id = "50627261747900000000b002", Name = "Zek", Origin = MateOrigin.Russian, Active = true, Style = MateStyle.Assault, Temper = MateTemper.Aggressive,
            Outfit = StarterLooks.Of("50627261747900000000b002"),
            HotHeaded = 85, Voice = "ru_m2", Talkativeness = 70,
            Dossier = new Dossier
            {
                FullName = "Gennadij Rybakov", Born = "30 agosto 1986", Birthplace = "Tarkov, regione di Norvinsk", BloodType = "0+", Build = "1,72 m, 69 kg",
                Marks = "Mani e collo coperti di tatuaggi del carcere. Due denti d'acciaio.", Role = "Ex carcerato, conosce ogni passaggio",
                Family = "Cresciuto dalla nonna in un cortile vicino alla stazione. È sepolta lì, e ci passa ogni volta che può.",
                Service =
                [
                    new("2004-2006", "Meccanico in un'officina di Tarkov. Le auto non erano sempre di chi le portava."),
                    new("2011-2019", "Colonia penale fuori città. Quando le guardie sono scappate, ha aperto le celle lui."),
                ],
                Offences =
                [
                    new("2006", "Furto d'auto. Due anni."),
                    new("2011", "Rapina a un furgone portavalori. Dieci anni, scontati otto: il carcere è finito prima della pena."),
                    new("2013", "Rissa in cella, tre settimane di isolamento. Dice che aveva ragione."),
                ],
                Character = "Svelto, ironico, permaloso. Prende fuoco per una parola storta e poi offre una sigaretta. Non si fida di nessuna divisa. Tratta solo se ci guadagna, e lo dice. Mantiene sempre la parola data.",
                Notes = "Non chiedergli da dove viene la roba. Se dice che una porta si apre, si apre.",
            },
            Loadout = new Loadout
            {
                Slots = new()
                {
                    [GearSlot.FaceCover] = new("572b7f1624597762ae139822"),
                    [GearSlot.TacticalVest] = new("5fd4c5477a8d854fa0105061"),
                    [GearSlot.FirstPrimaryWeapon] = new("5a38e6bac4a2826c6e06d79b"),
                    [GearSlot.Holster] = new("571a12c42459771f627b58a0", SpareMagazines: 1),
                    [GearSlot.Scabbard] = new("57e26fc7245977162a14b800"),
                },
                Supplies = [new("5751a25924597722c463c472", 1)],
            },
        },
        new Teammate
        {
            Id = "50627261747900000000b003", Name = "Batya", Origin = MateOrigin.Russian, Active = true, Style = MateStyle.Marksman, Temper = MateTemper.Careful,
            Outfit = StarterLooks.Of("50627261747900000000b003"),
            HotHeaded = 30, Voice = "ru_m3", Talkativeness = 50,
            Dossier = new Dossier
            {
                FullName = "Pavel Orlov", Born = "17 giugno 1974", Birthplace = "Villaggio di pescatori vicino a Tarkov", BloodType = "B+", Build = "1,76 m, 80 kg",
                Marks = "Mani segnate dalle reti. Porta al collo un ciuccio legato a uno spago.", Role = "Combatte per la famiglia",
                Family = "La moglie Ljuba e tre figli, nascosti in una cantina. Esce per portare loro da mangiare, e rientra sempre prima dell'alba. \"Batya\" vuol dire papà.",
                Service =
                [
                    new("1992-1994", "Leva in marina, da cuoco."),
                    new("1995-2019", "Pescatore, poi autista dello scuolabus."),
                ],
                Offences = [new("2008", "Pesca di frodo. Multa mai pagata.")],
                Character = "Calmo, paziente, un po' da padre con tutti. Preferisce parlare che sparare, perché a casa lo aspettano. Se qualcuno minaccia la sua famiglia, smette di essere calmo. Mette da parte ogni scatoletta che trova.",
                Notes = "Il fucile era di suo nonno. Se trova cibo, la prima parte è per i bambini.",
            },
            Loadout = new Loadout
            {
                Slots = new()
                {
                    [GearSlot.Headwear] = new("59e7708286f7742cbd762753"),
                    [GearSlot.ArmorVest] = new("5648a7494bdc2d9d488b4583"),
                    [GearSlot.TacticalVest] = new("572b7adb24597762ae139821"),
                    [GearSlot.Backpack] = new("56e33634d2720bd8058b456b"),
                    [GearSlot.FirstPrimaryWeapon] = new("5bfd297f0db834001a669119"),
                },
                Supplies = [new("5751a25924597722c463c472", 2)],
            },
        },
        new Teammate
        {
            Id = "50627261747900000000b004", Name = "Dok", Origin = MateOrigin.Russian, Active = true, Style = MateStyle.Support, Temper = MateTemper.Careful,
            Outfit = StarterLooks.Of("50627261747900000000b004"),
            HotHeaded = 20, Voice = "ru_m4", Talkativeness = 55, Medic = true,
            Dossier = new Dossier
            {
                FullName = "Lev Astachov", Born = "5 dicembre 1969", Birthplace = "San Pietroburgo, Russia", BloodType = "AB-", Build = "1,83 m, 70 kg",
                Marks = "Occhiali tenuti insieme col nastro. Le mani tremano, tranne quando opera.", Role = "Medico rinnegato",
                Family = "Una figlia chirurga a San Pietroburgo, che ha cambiato cognome.",
                Service =
                [
                    new("1994-2012", "Chirurgo d'urgenza all'ospedale di Tarkov."),
                    new("2012-2016", "Medico di una clinica privata pagata da una società farmaceutica."),
                    new("2017-oggi", "Cura chiunque in una lavanderia abbandonata, in cambio di cibo o di libri."),
                ],
                Offences =
                [
                    new("2016", "Radiato dall'albo: provava farmaci non approvati sui pazienti. Ha consegnato lui i registri che lo hanno incastrato."),
                    new("2018", "Esercizio abusivo della professione. Processo mai finito."),
                ],
                Character = "Colto, sarcastico, stanco. Dà del cretino a chi si fa sparare e poi lo ricuce con cura. Il rimorso per i suoi pazienti lo tiene sveglio, e cambia discorso se glielo chiedi. Cerca sempre una via che non lasci feriti.",
                Notes = "Beve, ma mai prima di operare. Non lasciarlo solo con una cassa di medicinali.",
            },
            Loadout = new Loadout
            {
                Slots = new()
                {
                    [GearSlot.Headwear] = new("5bd073c986f7747f627e796c"),
                    [GearSlot.FaceCover] = new("59e7715586f7742ee5789605"),
                    [GearSlot.TacticalVest] = new("5fd4c4fa16cac650092f6771"),
                    [GearSlot.Backpack] = new("56e335e4d2720b6c058b456d"),
                    [GearSlot.FirstPrimaryWeapon] = new("57d14d2524597714373db789", SpareMagazines: 2),
                },
                Supplies = [new("5755356824597772cb798962", 3), new("544fb45d4bdc2dee738b4568", 1), new("5751a25924597722c463c472", 3), new("544fb3364bdc2d34748b456a", 1), new("5e831507ea0a7c419c2f9bd9", 1)],
            },
        },
    ];
}
