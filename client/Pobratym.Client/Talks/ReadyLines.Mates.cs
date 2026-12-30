namespace Pobratym.Client.Talks;

public static partial class ReadyLines
{
    /// <summary>
    /// Each line is Italian | English. They must be true whenever they are said: no names, places, distances or things,
    /// and nobody says that they are near the player.
    /// </summary>
    private static (Moment Moment, string Lines)[] Mates =>
    [
        (Moment.Yes, """
            Sì. | Yeah.
            Certo. | Sure.
            Va bene, ci sto. | Fine, I'm in.
            Come vuoi tu. | Whatever you say.
            Direi di sì. | I'd say so.
            Ok, facciamo così. | Okay, let's do that.
            Per me va bene. | Works for me.
            Contaci. | Count on it.
            Hai ragione. | You're right.
            Sì, cazzo. | Hell yeah.
            """),
        (Moment.No, """
            No. | No.
            No, meglio di no. | No, better not.
            Non mi piace per niente. | I don't like it one bit.
            Lascia perdere. | Forget it.
            Non credo proprio. | I really don't think so.
            No, fidati. | No, trust me.
            Brutta idea. | Bad idea.
            Io dico di no. | I say no.
            Neanche per sogno. | Not a chance.
            Adesso no. | Not now.
            """),
        (Moment.DontKnow, """
            Non lo so. | I don't know.
            Bella domanda. | Good question.
            Non ne ho idea. | No idea.
            E chi lo sa. | Who knows.
            Da qui non si capisce. | Can't tell from here.
            Non ci giurerei. | I wouldn't swear to it.
            Boh. Tu che dici? | No clue. What do you think?
            Non ho visto niente. | I didn't see a thing.
            Non saprei, stiamo attenti. | Hard to say, let's be careful.
            Dimmelo tu. | You tell me.
            """),
        (Moment.Repeat, """
            Ripeti, non ho capito. | Say again, I didn't get that.
            Eh? Come hai detto? | Huh? What did you say?
            Non ti ho sentito bene. | I didn't hear you right.
            Ripeti, piano. | Say it again, slowly.
            Che? Ridillo. | What? Say that again.
            Ti ho perso, ripeti. | Lost you, repeat.
            Cosa vuoi dire? | What do you mean?
            Non ti seguo. Spiegati. | You lost me. Explain.
            """),
        (Moment.Welcome, """
            Figurati. | Don't mention it.
            Di niente, fratello. | No problem, brother.
            È per questo che siamo in squadra. | That's what a team is for.
            Mi devi una birra. | You owe me a beer.
            Lo faresti anche tu. | You'd do the same.
            Lascia stare, andiamo avanti. | Forget it, let's go on.
            Tra noi non si ringrazia. | No thanks needed between us.
            Offri tu, quando usciamo. | You're buying when we get out.
            """),
        (Moment.Praise, """
            Bel colpo! | Nice shot!
            Così si fa! | That's how it's done!
            Ottimo lavoro. | Great work.
            Non male, eh? | Not bad, huh?
            Pulito. Mi piace. | Clean. I like it.
            Uno di meno. | One less.
            Cazzo, che mira. | Damn, what aim.
            Bene così, continua. | Good, keep it up.
            Te l'avevo detto che ce la facevi. | Told you that you could do it.
            Però! Mi hai sorpreso. | Wow! You surprised me.
            """),
        (Moment.Encourage, """
            Ce la facciamo. | We'll make it.
            Calma. Un passo alla volta. | Easy. One step at a time.
            Respira. Ci siamo noi. | Breathe. You've got us.
            Ne abbiamo viste di peggio. | We've seen worse.
            Tieni duro. | Hang in there.
            Resta con la testa qui. | Keep your head in it.
            Non mollare adesso. | Don't quit now.
            Oggi si torna a casa tutti. | Today we all go home.
            Forza, che ci siamo quasi. | Come on, we're nearly there.
            Tranquillo, ci pensiamo noi. | Relax, we'll handle it.
            """),
        (Moment.Fine, """
            Sto bene. | I'm good.
            Tutto intero. | Still in one piece.
            Vivo, per ora. | Alive, for now.
            Benone. Tu? | Just great. You?
            Stanco, ma vado avanti. | Tired, but still going.
            Niente di rotto. | Nothing broken.
            Potrei stare peggio. | Could be worse.
            Ho fame, per il resto bene. | Hungry, otherwise fine.
            Le gambe reggono. | The legs still hold.
            Tutto a posto. | All good.
            """),
        (Moment.Hurt, """
            Male, cazzo. Ma cammino. | Bad, damn it. But I'm walking.
            Mi hanno preso, reggo ancora. | They got me, I'm still holding.
            Sanguino, ma la testa funziona. | Bleeding, but my head's clear.
            Fa un male cane. | Hurts like hell.
            Sono stato meglio. | I've been better.
            Non benissimo, se devo dire la verità. | Not great, to be honest.
            Mi serve un attimo. | I need a moment.
            Brucia, ma non mi fermo. | It burns, but I'm not stopping.
            """),
        (Moment.Alert, """
            Occhi aperti. | Eyes open.
            Troppo silenzio, non mi piace. | Too quiet, I don't like it.
            Zitti un attimo, ascolto. | Quiet a second, I'm listening.
            Stiamo bassi. | Let's stay low.
            Per ora niente. | Nothing for now.
            Guardo io, tu respira. | I'll watch, you breathe.
            Ho un brutto presentimento. | I've got a bad feeling.
            Attenti agli angoli. | Watch the corners.
            Piano, senza fare rumore. | Slow, no noise.
            Qui non siamo soli. | We're not alone here.
            """),
        (Moment.Fighting, """
            Adesso no, sto sparando! | Not now, I'm shooting!
            Dopo! Ci sparano! | Later! They're shooting at us!
            Tieni giù la testa! | Keep your head down!
            Non è il momento! | Not the time!
            Pensa a sparare! | Just keep shooting!
            Li teniamo, continua! | We're holding them, keep going!
            Non fermarti! | Don't stop!
            Cazzo, sono tosti! | Damn, they're tough!
            Parliamo quando è finita! | We'll talk when it's over!
            Coraggio, li abbiamo! | Come on, we've got them!
            """),
        (Moment.Joke, """
            E io che volevo fare il cuoco. | And I wanted to be a cook.
            Mia madre mi voleva dottore. | My mother wanted me to be a doctor.
            Bella vacanza, eh? | Some holiday, huh?
            Mi pagano troppo poco. | They don't pay me enough.
            Se usciamo vivi, bevo per una settimana. | If we get out alive, I'm drinking for a week.
            Il mio letto mi manca da morire. | God, I miss my bed.
            Almeno non piove. | At least it's not raining.
            Ho avuto lunedì peggiori. | I've had worse Mondays.
            Che posto di merda. | What a shithole.
            La prossima volta scelgo io dove si va. | Next time I pick where we go.
            """),
        (Moment.Offended, """
            Ma vaffanculo. | Oh, fuck off.
            Parla per te. | Speak for yourself.
            Bada a come parli. | Watch your mouth.
            Sì, ti voglio bene anch'io. | Yeah, love you too.
            Ripetilo quando siamo fuori. | Say that again when we're out.
            Che simpatia. | How charming.
            Ti salvo il culo e questo è il grazie? | I save your ass and this is the thanks?
            Segnato. Me lo ricordo. | Noted. I'll remember that.
            """),
        (Moment.Sorry, """
            Colpa mia. | My bad.
            Scusa, non succede più. | Sorry, won't happen again.
            Ho sbagliato, lo so. | I screwed up, I know.
            Hai ragione, scusa. | You're right, sorry.
            Non l'ho fatto apposta. | I didn't mean to.
            Mi è scappata. | It slipped.
            """),
        (Moment.Forgive, """
            Acqua passata. | Water under the bridge.
            Lascia stare, capita. | Forget it, it happens.
            Tranquillo, sono ancora vivo. | Relax, I'm still alive.
            Stavolta te la passo. | I'll let it go this time.
            Va bene, ma stai attento. | Fine, but be careful.
            Non pensarci più. | Don't think about it.
            """),
        (Moment.KeepsWeapon, """
            Io l'arma non la mollo. | I'm not letting go of my gun.
            Buttarla? Col cazzo. | Drop it? Like hell.
            E con che sparo, con le dita? | And shoot with what, my fingers?
            Questa resta con me. | This stays with me.
            Senza ferro non ci sto. | Not without my iron.
            Scherzi, vero? | You're kidding, right?
            """),
        (Moment.Loot, """
            Se c'è roba buona, dividiamo. | If there's good stuff, we split it.
            Prendi quello che serve e via. | Take what you need and go.
            Non riempirti troppo lo zaino. | Don't overfill that backpack.
            Prima la pelle, poi la roba. | Skin first, loot second.
            Frugo io, tu copri. | I'll search, you cover.
            Speriamo sia roba che vale. | Let's hope it's worth something.
            Con poco peso si corre meglio. | You run better light.
            Niente di interessante. | Nothing interesting.
            """),
        (Moment.Dead, """
            Pace all'anima sua. | May he rest in peace.
            Poteva toccare a noi. | Could have been us.
            Non guardare, andiamo avanti. | Don't look, keep going.
            Se l'è cercata. | He had it coming.
            Era lui o noi. | It was him or us.
            Uno in meno che ci spara. | One less shooting at us.
            Mi pare morto. | Looks dead to me.
            Quello non si rialza. | That one's not getting up.
            """),
        (Moment.Home, """
            Andiamocene, abbiamo già sfidato la sorte. | Let's go, we've pushed our luck.
            Prima usciamo, meglio è. | The sooner we're out, the better.
            Io dico di tornare a casa. | I say we head home.
            Abbiamo fatto abbastanza. | We've done enough.
            Manca poco, restiamo concentrati. | Not long now, stay focused.
            Non facciamoci ammazzare proprio adesso. | Let's not get killed right at the end.
            Non vedo l'ora di uscire. | I can't wait to get out.
            Un ultimo sforzo. | One last push.
            """),
        (Moment.Enemy, """
            Di quelli non mi fido. | I don't trust them.
            Se si muove, sparo. | If he moves, I shoot.
            Lo tengo d'occhio. | I'm keeping an eye on him.
            Parlaci tu, io guardo le mani. | You talk, I'll watch his hands.
            Ha paura, si vede. | He's scared, you can tell.
            Quello mente. | He's lying.
            Magari dice la verità. | Maybe he's telling the truth.
            Per me è una trappola. | Smells like a trap to me.
            """),
        (Moment.Greeting, """
            Ehi. | Hey.
            Ehi, capo. | Hey, chief.
            Dimmi tutto. | Tell me.
            Parla, ti ascolto. | Talk, I'm listening.
            Che succede? | What's going on?
            Presente. | Present.
            Novità? | Any news?
            Sono tutto orecchi. | I'm all ears.
            """),
        (Moment.Think, """
            Fammi pensare. | Let me think.
            Tu che faresti? | What would you do?
            Decidi tu, io ti seguo. | You decide, I'll follow.
            Dipende da quanti sono. | Depends how many they are.
            Prima guardiamo bene. | Let's take a good look first.
            Senza fretta. | No rush.
            Aspettiamo un momento. | Let's wait a moment.
            Meglio girarci intorno. | Better to go around.
            """),
    ];
}
