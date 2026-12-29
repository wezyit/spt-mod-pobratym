namespace Pobratym.Client.Talks;

/// <summary>
/// Our words for what the game's characters say by themselves, from the name of the game's EPhraseTrigger.
/// Screams, coughs and breaths are not here: those stay the game's own.
/// </summary>
public static class Phrases
{
    private static readonly (string[] Triggers, string[] Italian, string[] English)[] Table =
    [
        (["OnFirstContact", "OnRepeatedContact", "InTheFront"], ["Contatto!", "Nemico davanti!", "Eccolo là!"], ["Contact!", "Enemy up front!", "There he is!"]),
        (["OnFight", "Provocation", "Toxic", "LowKarmaAttack"], ["Vieni qui, bastardo!", "Sei morto!", "Fatti sotto!"], ["Come here, you bastard!", "You're dead!", "Come and get it!"]),
        (["OnEnemyGrenade"], ["Granata!", "Granata, via di lì!"], ["Grenade!", "Grenade, move!"]),
        (["OnGrenade"], ["Lancio una granata!", "Beccati questa!"], ["Throwing a grenade!", "Catch this!"]),
        (["OnWeaponReload"], ["Ricarico!", "Cambio caricatore!"], ["Reloading!", "Changing mags!"]),
        (["OnOutOfAmmo", "NeedAmmo"], ["Sono a secco!", "Mi servono munizioni!"], ["I'm out!", "I need ammo!"]),
        (["OnWeaponJammed", "OnWeaponMisfired", "WeaponBroken"], ["Si è inceppata!", "Maledetta arma!"], ["It's jammed!", "Damn gun!"]),
        (["OnLostVisual", "LostVisual"], ["L'ho perso.", "Dov'è finito?"], ["Lost him.", "Where did he go?"]),
        (["OnEnemyConversation", "NoisePhrase"], ["Ho sentito qualcosa.", "C'è qualcuno qui."], ["I heard something.", "Somebody's here."]),
        (["OnEnemyDown", "EnemyDown", "ScavDown", "KnifeKill", "Down"], ["È a terra!", "Uno di meno!"], ["He's down!", "One less!"]),
        (["OnEnemyShot", "EnemyHit", "Hit"], ["L'ho preso!", "Colpito!"], ["Got him!", "He's hit!"]),
        (["OnFriendlyDown"], ["Hanno preso uno dei nostri!", "Uomo a terra!"], ["They got one of ours!", "Man down!"]),
        (["OnMutter"], ["Che postaccio.", "Quando finirà questa storia?", "Ho una fame..."], ["What a dump.", "When will this be over?", "I'm starving..."]),
        (["OnGoodWork", "GoodWork"], ["Bel lavoro.", "Ben fatto."], ["Good work.", "Well done."]),
        (["BadWork", "OnBeingHurtDissapoinment"], ["Che schifo.", "Pessimo lavoro."], ["That was awful.", "Lousy work."]),
        (["OnSwitchToMeleeWeapon", "KnifesOnly"], ["Ti faccio a pezzi!", "Vieni, a mani nude!"], ["I'll cut you up!", "Come on, up close!"]),
        (["UnderFire"], ["Mi sparano addosso!", "Sono sotto tiro!"], ["Taking fire!", "They're shooting at me!"]),
        (["CoverMe"], ["Coprimi!", "Copritemi!"], ["Cover me!", "I need cover!"]),
        (["FollowMe"], ["Seguimi.", "Con me!"], ["Follow me.", "With me!"]),
        (["GetBack"], ["Indietro!", "Torna indietro!"], ["Get back!", "Fall back!"]),
        (["GoForward", "Gogogo"], ["Avanti!", "Andiamo, muoversi!"], ["Move up!", "Go, go, go!"]),
        (["Look"], ["Guarda là.", "Occhio là."], ["Look there.", "Eyes there."]),
        (["HoldPosition"], ["Mantieni la posizione.", "Fermi qui."], ["Hold position.", "Hold here."]),
        (["Stop"], ["Fermo!", "Alt!"], ["Stop!", "Halt!"]),
        (["Silence"], ["Silenzio.", "Zitto."], ["Quiet.", "Shut up."]),
        (["OnYourOwn"], ["Arrangiati.", "Ognuno per sé."], ["You're on your own.", "Every man for himself."]),
        (["Fire", "Suppress"], ["Fuoco!", "Fuoco di copertura!"], ["Open fire!", "Suppressing fire!"]),
        (["HoldFire"], ["Non sparare!", "Cessate il fuoco!"], ["Don't shoot!", "Hold your fire!"]),
        (["Spreadout"], ["Sparpagliatevi!", "Allargatevi!"], ["Spread out!", "Give me some room!"]),
        (["GetInCover"], ["Al riparo!", "Mettiti al coperto!"], ["Take cover!", "Get in cover!"]),
        (["Regroup"], ["Raggruppiamoci.", "Tutti qui!"], ["Regroup.", "Everyone on me!"]),
        (["LocateHostiles"], ["Dove sono?", "Li vedi?"], ["Where are they?", "Do you see them?"]),
        (["HandBroken"], ["Mi sono rotto un braccio.", "Il braccio, non lo muovo!"], ["My arm is broken.", "I can't move my arm!"]),
        (["LegBroken"], ["Mi sono rotto una gamba.", "La gamba, non cammino!"], ["My leg is broken.", "My leg, I can't walk!"]),
        (["Bleeding"], ["Sto sanguinando.", "Perdo sangue!"], ["I'm bleeding.", "I'm losing blood!"]),
        (["Dehydrated", "Exhausted"], ["Non ce la faccio più.", "Mi serve una pausa."], ["I can't go on.", "I need a break."]),
        (["HurtLight", "HurtMedium"], ["Mi hanno colpito.", "Sono ferito."], ["I'm hit.", "I'm wounded."]),
        (["HurtHeavy", "HurtNearDeath"], ["Sono messo male.", "Non mi resta molto..."], ["I'm in bad shape.", "I don't have long..."]),
        (["StartHeal"], ["Mi sto curando.", "Un attimo, mi medico."], ["I'm patching up.", "Give me a second, healing."]),
        (["DontKnow"], ["Non lo so.", "Boh."], ["I don't know.", "No idea."]),
        (["Clear"], ["Libero.", "Qui non c'è nessuno."], ["Clear.", "Nobody here."]),
        (["Going"], ["Vado.", "Mi muovo."], ["Going.", "On my way."]),
        (["Covering"], ["Ti copro.", "Vai, ti copro io."], ["Covering you.", "Go, I've got you."]),
        (["Negative"], ["No.", "Negativo."], ["No.", "Negative."]),
        (["Ready"], ["Pronto.", "Sono pronto."], ["Ready.", "I'm ready."]),
        (["OnPosition"], ["In posizione.", "Sono arrivato."], ["In position.", "I'm there."]),
        (["OnLoot", "GoLoot", "LootGeneric", "LootContainer"], ["Qui c'è della roba.", "Vediamo cosa c'è."], ["There's stuff here.", "Let's see what we have."]),
        (["LootBody", "CheckHim"], ["Vediamo cosa aveva addosso.", "Controllo il corpo."], ["Let's see what he had.", "Checking the body."]),
        (["LootWeapon"], ["Bell'arma.", "Qui c'è un'arma."], ["Nice gun.", "There's a weapon here."]),
        (["LootMoney"], ["Soldi!", "Qui ci sono dei soldi."], ["Money!", "There's cash here."]),
        (["LootNothing"], ["Niente di utile.", "È vuoto."], ["Nothing useful.", "It's empty."]),
        (["LootKey"], ["Ho trovato una chiave.", "Una chiave."], ["Found a key.", "A key."]),
        (["LockedDoor"], ["È chiusa.", "La porta è chiusa a chiave."], ["It's locked.", "The door is locked."]),
        (["OpenDoor"], ["Apri la porta.", "Apro io."], ["Open the door.", "I'll open it."]),
        (["ExitLocated"], ["Ho trovato l'uscita.", "Si esce di qua."], ["Found the exit.", "This way out."]),
        (["Roger"], ["Ricevuto.", "Va bene."], ["Roger.", "Got it."]),
        (["Repeat"], ["Ripeti.", "Cosa hai detto?"], ["Say again.", "What did you say?"]),
        (["Greetings"], ["Ehi, ciao.", "Salve."], ["Hey there.", "Hello."]),
        (["Cooperation"], ["Non sparo. Collaboriamo.", "Amico, amico!"], ["I won't shoot. Let's work together.", "Friendly, friendly!"]),
        (["Warning"], ["Attento!", "Occhio!"], ["Watch out!", "Careful!"]),
        (["Mine"], ["Una mina!", "Attento, è minato!"], ["Mine!", "Careful, it's mined!"]),
        (["LeftFlank"], ["A sinistra!", "Sulla sinistra!"], ["On the left!", "Left flank!"]),
        (["RightFlank"], ["A destra!", "Sulla destra!"], ["On the right!", "Right flank!"]),
        (["OnSix"], ["Alle spalle!", "Dietro di noi!"], ["Behind us!", "On our six!"]),
        (["Scav"], ["Uno scav!", "C'è uno scav."], ["Scav!", "There's a scav."]),
        (["SniperPhrase"], ["Cecchino!", "C'è un cecchino!"], ["Sniper!", "There's a sniper!"]),
        (["FriendlyFire"], ["Sono dei vostri!", "Ehi, mi spari addosso!"], ["I'm on your side!", "Hey, you're shooting me!"]),
        (["Rat"], ["Esci, topo di fogna!", "Smettila di nasconderti!"], ["Come out, you rat!", "Stop hiding!"]),
        (["NeedFrag"], ["Mi serve una granata.", "Hai una granata?"], ["I need a grenade.", "Got a grenade?"]),
        (["NeedSniper"], ["Ci serve un cecchino.", "Serve un tiratore."], ["We need a sniper.", "Need a marksman."]),
        (["NeedHelp"], ["Aiuto!", "Mi serve una mano!"], ["Help!", "I need a hand!"]),
        (["NeedWeapon"], ["Mi serve un'arma.", "Hai un'arma?"], ["I need a weapon.", "Got a gun?"]),
        (["NeedMedkit"], ["Mi serve un medikit.", "Hai delle medicine?"], ["I need a medkit.", "Got any meds?"]),
        (["Frozen"], ["Sto congelando.", "Che freddo."], ["I'm freezing.", "It's so cold."]),
    ];

    private static readonly Dictionary<string, (string[] Italian, string[] English)> ByTrigger =
        Table.SelectMany(row => row.Triggers.Select(trigger => (trigger, row.Italian, row.English)))
            .ToDictionary(row => row.trigger, row => (row.Italian, row.English));

    /// <summary>Empty when we have no words for it: the game's own voice stays.</summary>
    public static string[] For(string trigger, string language) =>
        !ByTrigger.TryGetValue(trigger, out var lines) ? [] : Pick(lines.Italian, lines.English, language);

    /// <summary>Every sentence in that language, the most useful first.</summary>
    public static IEnumerable<string> All(string language)
    {
        // The first sentence of every row before the second of any: everyone gets something to say sooner
        var rows = Table.Select(row => Pick(row.Italian, row.English, language)).ToArray();
        return Enumerable.Range(0, rows.Max(row => row.Length)).SelectMany(i => rows.Where(row => i < row.Length).Select(row => row[i]));
    }

    private static string[] Pick(string[] italian, string[] english, string language) =>
        language.ToLowerInvariant() switch
        {
            "it" => italian,
            "en" => english,
            _ => [],
        };
}
