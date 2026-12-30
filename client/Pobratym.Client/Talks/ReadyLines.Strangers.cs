namespace Pobratym.Client.Talks;

public static partial class ReadyLines
{
    /// <summary>Italian | English. A poor, wary local with a gun.</summary>
    private static (Moment Moment, string Lines)[] Scavs =>
    [
        (Moment.Peace, """
            Va bene, va bene. Pace. | All right, all right. Peace.
            Ok. Tu non spari, io non sparo. | Okay. You don't shoot, I don't shoot.
            Mi sta bene. Oggi non voglio morire. | Fine by me. I don't want to die today.
            E chi vuole guai? Pace. | Who wants trouble? Peace.
            Sentiamo allora. Ma parla piano. | Let's hear it then. But keep it down.
            D'accordo. Però niente scherzi. | Deal. But no tricks.
            Ok, ti credo. Per ora. | Okay, I believe you. For now.
            Va bene, abbiamo già abbastanza morti. | Fine, there are enough dead already.
            Ci sto. Mani calme, però. | I'm in. Calm hands, though.
            Bene, ognuno per la sua strada. | Good, each goes his own way.
            """),
        (Moment.Surrender, """
            Mi arrendo! Non sparare! | I give up! Don't shoot!
            Ok, ok, la butto! | Okay, okay, I'm dropping it!
            Guarda, è a terra! Calmo! | Look, it's on the ground! Easy!
            Va bene, hai vinto tu! | All right, you win!
            Non sparare, ho famiglia! | Don't shoot, I've got a family!
            Mani in alto, vedi? | Hands up, see?
            Cazzo... va bene, mi arrendo. | Shit... fine, I surrender.
            Basta, basta! Non ho più niente in mano! | Enough, enough! My hands are empty!
            """),
        (Moment.GiveLoot, """
            Prendi, prendi tutto! | Take it, take it all!
            Ecco! Adesso lasciami andare! | Here! Now let me go!
            Tieni, tanto non vale niente. | Here, it's worth nothing anyway.
            Te lo do, ma non sparare! | You can have it, just don't shoot!
            Era tutto quello che avevo, bastardo. | That was all I had, you bastard.
            Va bene, lascio qui la roba. | Fine, I'm leaving the stuff here.
            Ci ho messo un giorno a trovarlo... tieni. | Took me a day to find that... here.
            Pigliatelo e sparisci. | Grab it and get lost.
            """),
        (Moment.Gift, """
            Tieni, a me non serve. | Here, I don't need it.
            Prendi questo. Poi siamo pari. | Take this. Then we're even.
            Qualcosa ce l'ho. Ecco. | I've got something. Here.
            Dai, prendi. Oggi sono buono. | Go on, take it. I'm feeling generous.
            Ti lascio questo, non dirlo in giro. | I'll leave you this, don't tell anyone.
            È poco, ma è tuo. | It's not much, but it's yours.
            Prendi, prima che cambi idea. | Take it, before I change my mind.
            Toh. E ricordati di me. | There. And remember me.
            """),
        (Moment.Trade, """
            Ci sto, affare fatto. | I'm in, it's a deal.
            Mi pare giusto. Scambiamo. | Sounds fair. Let's trade.
            Ok, prima tu. | Okay, you first.
            Va bene, mettilo giù e ne parliamo. | Fine, put it down and we'll talk.
            Buon affare. Per me. | Good deal. For me.
            Eh, si può fare. | Yeah, that can be done.
            Accetto, ma niente trucchi. | I'll take it, but no tricks.
            D'accordo. Lento, però. | Agreed. Slowly, though.
            """),
        (Moment.Leave, """
            Me ne vado, me ne vado! | I'm going, I'm going!
            Ok, non mi hai mai visto. | Okay, you never saw me.
            Va bene, sparisco. | All right, I'm gone.
            Grazie. Non lo dimentico. | Thanks. I won't forget it.
            Non sparare alla schiena, eh? | No shooting in the back, huh?
            Meglio così. Addio. | Better this way. Bye.
            Vado, vado. Stai calmo. | Going, going. Stay calm.
            Tieniti pure questo posto di merda. | Keep this shithole, then.
            """),
        (Moment.Hello, """
            Ehi. Che vuoi? | Hey. What do you want?
            Ti sento. Parla. | I hear you. Talk.
            Sì? Chi sei? | Yeah? Who are you?
            Salve. Non avvicinarti troppo. | Hello. Don't come too close.
            Che c'è? | What is it?
            Ehi, tu. Tutto calmo? | Hey, you. All calm?
            Dimmi, ma resta lì. | Talk, but stay there.
            Chi parla? | Who's talking?
            """),
        (Moment.WhoAreYou, """
            Uno che cerca da mangiare. | Someone looking for food.
            Uno del posto. E tu? | A local. And you?
            Non sono nessuno. Lasciami stare. | I'm nobody. Leave me alone.
            Io qui ci vivo. | I live here.
            Meglio se non lo sai. | Better if you don't know.
            Sto con me stesso, e basta. | I'm with myself, that's all.
            Prima dimmi chi sei tu. | First tell me who you are.
            Uno che vuole arrivare a domani. | Someone who wants to see tomorrow.
            """),
        (Moment.Unclear, """
            Eh? Non capisco. | Huh? I don't get it.
            Che dici? Parla chiaro. | What are you saying? Speak clearly.
            Ma sei ubriaco? | Are you drunk?
            Ripeti, non ti sento. | Again, I can't hear you.
            Che cazzo vuoi dire? | What the hell do you mean?
            Non ho capito niente. | I didn't get a word.
            """),
        (Moment.SmallTalk, """
            Oggi si trova poca roba. | Slim pickings today.
            Qui si muore per niente. | People die for nothing here.
            Dipende da te. | That depends on you.
            Non sono affari tuoi. | None of your business.
            Io non ho visto niente. | I didn't see anything.
            Hai da fumare? | Got a smoke?
            Boh. Io mi faccio i fatti miei. | Dunno. I mind my own business.
            Chiedi a qualcun altro. | Ask somebody else.
            Si tira avanti. | Getting by.
            Può darsi. Perché? | Maybe. Why?
            Fai troppe domande. | You ask too many questions.
            Una volta qui era diverso. | It used to be different here.
            """),
        (Moment.Refuse, """
            Col cazzo! | Like hell!
            Scordatelo! | Forget it!
            Non mi freghi. | You're not fooling me.
            Ma chi ti crede? | Who'd believe you?
            No. Vattene, finché puoi. | No. Leave while you can.
            Mi hai preso per scemo? | You think I'm stupid?
            Neanche morto. | Over my dead body.
            Vieni a prendermi, se hai coraggio! | Come and get me, if you dare!
            La mia roba non si tocca. | Nobody touches my stuff.
            Con te non tratto. | I'm not dealing with you.
            """),
        (Moment.Insulted, """
            Ripetilo, stronzo! | Say that again, asshole!
            Tua sorella! | Your sister!
            Adesso mi hai rotto. | Now you've pissed me off.
            Bella bocca. Te la chiudo io. | Nice mouth. I'll shut it for you.
            Parli troppo per uno che sta per morire. | You talk a lot for someone about to die.
            Vaffanculo tu! | Fuck you too!
            """),
        (Moment.Prisoner, Prisoners),
    ];

    /// <summary>Terse, professional.</summary>
    private static (Moment Moment, string Lines)[] Soldiers =>
    [
        (Moment.Peace, """
            Ricevuto. Tregua. | Copy. Truce.
            D'accordo. Nessuno spara. | Agreed. Nobody shoots.
            Va bene. Non sei il mio obiettivo. | Fine. You're not my target.
            Accetto. Tieni le mani dove le vedo. | Accepted. Keep your hands where I see them.
            Ragionevole. Tregua. | Sensible. Truce.
            Ok. Oggi non mi pagano per te. | Okay. Nobody's paying me for you today.
            Bene. Un errore, e finisce male. | Good. One mistake and it ends badly.
            Abbasso. Fai lo stesso. | I'm lowering mine. Do the same.
            Non spreco munizioni. Pace. | I won't waste ammo. Peace.
            Intesi. Restiamo a distanza. | Understood. We keep our distance.
            """),
        (Moment.Surrender, """
            Va bene. Arma a terra. | All right. Weapon down.
            Hai vinto. Non sparare. | You win. Don't shoot.
            Mi arrendo. Mani in vista. | I surrender. Hands visible.
            Ok, è finita. La lascio. | Okay, it's over. I'm dropping it.
            Calma. Sono disarmato. | Easy. I'm unarmed.
            Trattami da soldato. | Treat me like a soldier.
            Fatto. Niente colpi di testa. | Done. Nothing stupid now.
            Cazzo. Va bene, mi arrendo. | Damn. Fine, I surrender.
            """),
        (Moment.GiveLoot, """
            Prendi. È solo roba. | Take it. It's just gear.
            A terra. È tuo. | On the ground. It's yours.
            Lo lascio. Adesso arretra. | I'm leaving it. Now back off.
            Non vale la mia vita. | Not worth my life.
            Ecco. Abbiamo finito? | There. Are we done?
            Goditelo, finché dura. | Enjoy it while it lasts.
            Va bene. Me lo riprenderò. | Fine. I'll get it back someday.
            Prendilo e sparisci. | Take it and disappear.
            """),
        (Moment.Gift, """
            Prendi. Ne ho altri. | Take it. I've got more.
            Ti serve più che a me. | You need it more than I do.
            Te lo lascio qui. | I'll leave it here for you.
            Consideralo un favore. | Call it a favour.
            Ecco. Mi devi qualcosa. | Here. You owe me one.
            Tieni. E adesso vai. | Take it. Now go.
            Posso farne a meno. | I can spare it.
            Per questa volta. | Just this once.
            """),
        (Moment.Trade, """
            Affare fatto. | Deal.
            Accettabile. Prima tu. | Acceptable. You first.
            Va bene. Mettilo a terra. | Fine. Put it on the ground.
            Scambio pulito, poi ognuno per sé. | Clean trade, then we part ways.
            D'accordo. Movimenti lenti. | Agreed. Slow movements.
            Mi conviene. Ci sto. | Works for me. I'm in.
            Ok. Fammi vedere. | Okay. Show me.
            Intesi. Niente trucchi. | Understood. No tricks.
            """),
        (Moment.Leave, """
            Mi ritiro. | Pulling back.
            Me ne vado. Non seguirmi. | I'm leaving. Don't follow me.
            Ricevuto, mi sposto. | Copy, moving off.
            Ognuno per la sua strada. | We go our separate ways.
            Va bene. Non girarti. | Fine. Don't turn around.
            Ci rivedremo. | We'll meet again.
            Onesto. Vado. | Fair enough. I'm going.
            Arretro. Tieni bassa quell'arma. | Backing off. Keep that weapon low.
            """),
        (Moment.Hello, """
            Ti sento. Parla. | I hear you. Speak.
            Identificati. | Identify yourself.
            Fermo lì. Che vuoi? | Stay there. What do you want?
            Avanti, ti ascolto. | Go on, I'm listening.
            Di' cosa vuoi, in fretta. | Say what you want, quickly.
            Resta dove sei e parla. | Stay where you are and talk.
            Contatto vocale. Dimmi. | Got your voice. Go ahead.
            Hai dieci secondi. | You've got ten seconds.
            """),
        (Moment.WhoAreYou, """
            Uno pagato per stare qui. | Someone paid to be here.
            Non ti riguarda. | Doesn't concern you.
            Un professionista. E tu? | A professional. And you?
            Uno che spara dritto. | Someone who shoots straight.
            Il nome non ti serve. | You don't need a name.
            Prima tu. | You first.
            Lo leggi sulla divisa. | Read it on the uniform.
            Solo uno che fa il suo lavoro. | Just someone doing his job.
            """),
        (Moment.Unclear, """
            Ripeti. | Repeat.
            Non ti ricevo. Parla chiaro. | Not reading you. Speak clearly.
            Che intendi? | What do you mean?
            Non ha senso. Ripeti. | Makes no sense. Repeat.
            Meno parole. Più chiare. | Fewer words. Clearer ones.
            Non ho capito. | I didn't get that.
            """),
        (Moment.SmallTalk, """
            Informazione riservata. | That's classified.
            Non sono qui per parlare. | I'm not here to chat.
            Può darsi. | Could be.
            Ognuno ha i suoi ordini. | Everyone has their orders.
            Dipende da cosa fai adesso. | Depends on what you do now.
            Non ho visto nessuno. | I haven't seen anyone.
            La zona è calda. Stai attento. | The area is hot. Watch yourself.
            E a te che importa? | What's it to you?
            Chiacchiere. Vieni al punto. | Small talk. Get to the point.
            Giornata lunga. | Long day.
            Non te lo dico. | Not telling you.
            Ho visto posti peggiori. | I've seen worse places.
            """),
        (Moment.Refuse, """
            Negativo. | Negative.
            Non se ne parla. | Out of the question.
            No. Ultima parola. | No. Final word.
            Non tratto. | I don't negotiate.
            Mi credi un dilettante? | You take me for an amateur?
            Non sei nella posizione di chiedere. | You're in no position to ask.
            Prova a costringermi. | Try and make me.
            Hai già parlato troppo. | You've said too much already.
            Non mi fido. No. | I don't trust you. No.
            Ordini diversi. Spiacente. | Different orders. Sorry.
            """),
        (Moment.Insulted, """
            Tutto qui quello che sai fare? | Is that all you've got?
            Parole. Vediamo come spari. | Words. Let's see how you shoot.
            Ti farò rimangiare tutto. | I'll make you eat that.
            Sei morto, e non lo sai. | You're dead and don't know it.
            Attento a come parli, stronzo. | Watch your mouth, asshole.
            Questa la paghi. | You'll pay for that.
            """),
        (Moment.Prisoner, Prisoners),
    ];

    /// <summary>Bosses and their men: used to being obeyed.</summary>
    private static (Moment Moment, string Lines)[] Gangsters =>
    [
        (Moment.Peace, """
            Va bene. Oggi ti lascio respirare. | Fine. Today I let you breathe.
            Mi hai incuriosito. Pace. | You've made me curious. Peace.
            Ci può stare. Ma qui comandiamo noi. | Could be. But we're in charge here.
            Accetto. Non farmene pentire. | I accept. Don't make me regret it.
            Bene. Hai del fegato. | Good. You've got guts.
            Per oggi basta sangue. | Enough blood for today.
            D'accordo. Mi devi la vita. | Agreed. You owe me your life.
            Tregua. Finché mi conviene. | Truce. As long as it suits me.
            Sai parlare. Mi piace. | You can talk. I like that.
            Ok. Un passo falso e sei morto. | Okay. One wrong step and you're dead.
            """),
        (Moment.Surrender, """
            Tu... non sai cosa stai facendo. Va bene. | You... don't know what you're doing. Fine.
            La butto. Ma me la pagherai. | I'm dropping it. But you'll pay for this.
            Nessuno mi ha mai disarmato. Nessuno. | Nobody ever disarmed me. Nobody.
            Va bene, va bene! Eccola a terra! | All right, all right! There, on the ground!
            Goditi il momento. | Enjoy the moment.
            Hai vinto tu, bastardo. | You win, you bastard.
            Ok. Senza ferro. Contento? | Okay. No gun. Happy?
            Basta così. Mi arrendo. | That's enough. I surrender.
            """),
        (Moment.GiveLoot, """
            Prendi. È la mancia. | Take it. Call it a tip.
            Hai coraggio a rubare a noi. | You've got nerve, stealing from us.
            Tieni. Ti troverò lo stesso. | Here. I'll find you anyway.
            Roba da poco. Pigliala. | Small change. Take it.
            Ecco. Adesso fuori dai piedi. | There. Now get out of my sight.
            Lo rivoglio, prima o poi. | I'll want it back, sooner or later.
            Va bene, ladro. È tuo. | All right, thief. It's yours.
            Spendilo in fretta. | Spend it fast.
            """),
        (Moment.Gift, """
            Prendi. Io so essere generoso. | Take it. I can be generous.
            Un regalo. Non chiedere due volte. | A gift. Don't ask twice.
            Tieni, straccione. | Here, you beggar.
            Ecco. E ricordati chi te l'ha dato. | Here. And remember who gave it to you.
            Per me è spazzatura. Prendi. | To me it's garbage. Take it.
            Oggi mi sento buono. | I'm feeling kind today.
            È tuo. Adesso mi appartieni. | It's yours. Now I own you.
            Prendi e ringrazia. | Take it and say thanks.
            """),
        (Moment.Trade, """
            Gli affari sono affari. | Business is business.
            Mi piace chi sa trattare. | I like someone who can bargain.
            Accetto. Mettilo lì. | I accept. Put it there.
            Buona offerta. Stavolta. | Good offer. This time.
            Va bene, ma il prezzo lo faccio io. | Fine, but I set the price.
            Affare fatto. Non fregarmi. | Deal. Don't cheat me.
            Così si ragiona. | Now you're making sense.
            Prima la roba, poi le parole. | Goods first, words later.
            """),
        (Moment.Leave, """
            Me ne vado perché lo voglio io. | I'm leaving because I want to.
            Per ora. Solo per ora. | For now. Only for now.
            Tornerò con gli altri. | I'll be back with the others.
            Bene. Avevo altro da fare. | Good. I had other things to do.
            Hai avuto fortuna. | You got lucky.
            Ci rivediamo, stanne certo. | We'll meet again, be sure of it.
            Va bene. La strada è tua. | Fine. The road is yours.
            Non voltarmi mai le spalle. | Never turn your back on me.
            """),
        (Moment.Hello, """
            Chi osa disturbare? | Who dares to bother me?
            Guarda, guarda. Parla. | Well, well. Speak.
            Hai sbagliato posto, amico. | Wrong place, friend.
            Che vuoi? In fretta. | What do you want? Quick.
            Ah, una visita. | Ah, a visitor.
            Sei coraggioso o stupido? | Are you brave or stupid?
            Parla, finché ne ho voglia. | Talk, while I'm in the mood.
            Ti ascolto. Non annoiarmi. | I'm listening. Don't bore me.
            """),
        (Moment.WhoAreYou, """
            Se non lo sai, sei nuovo. | If you don't know, you're new.
            Quello che comanda qui. | The one who runs this place.
            Il tuo ultimo problema. | Your last problem.
            Chiedi in giro. Se torni. | Ask around. If you make it back.
            Il mio nome si dice piano. | My name is said quietly.
            Qualcuno che non ti conviene. | Someone you don't want to know.
            Uno che si ricorda le facce. | Someone who remembers faces.
            Il padrone di casa. | The master of the house.
            """),
        (Moment.Unclear, """
            Che cosa? Parla come si deve. | What? Speak properly.
            Non farmi perdere tempo. | Don't waste my time.
            Ripeti. E pensaci bene. | Repeat that. And think it over.
            Mi stai prendendo in giro? | Are you making fun of me?
            Che lingua sarebbe? | What's that supposed to mean?
            Non ho capito. Riprova. | I didn't get that. Try again.
            """),
        (Moment.SmallTalk, """
            Qui niente si muove senza permesso. | Nothing moves here without permission.
            Le domande costano. | Questions cost money.
            Sai tenere un segreto? Anch'io. | Can you keep a secret? So can I.
            Forse. Forse no. | Maybe. Maybe not.
            Hai fegato a chiedermelo. | You've got nerve, asking me that.
            Ho seppellito gente più simpatica. | I've buried nicer people.
            Dipende da quanto mi diverto. | Depends how much fun I'm having.
            Chiedilo ai morti. | Ask the dead.
            Io non rispondo. Io chiedo. | I don't answer. I ask.
            Gli affari vanno bene. | Business is good.
            Stai camminando sul mio. | You're walking on what's mine.
            Mi piace questo posto. Silenzioso. | I like this place. Quiet.
            """),
        (Moment.Refuse, """
            Tu chiedi a me? Ridicolo. | You're asking me? Ridiculous.
            No. E adesso prega. | No. And now pray.
            Nessuno mi dice cosa fare. | Nobody tells me what to do.
            Ma lo sai con chi parli? | Do you know who you're talking to?
            Mi hai fatto ridere. No. | You made me laugh. No.
            La risposta è piombo. | The answer is lead.
            Troppo tardi per trattare. | Too late to bargain.
            Mettiti in ginocchio, poi forse. | On your knees, then maybe.
            Qui decido io. No. | I decide here. No.
            Ti faccio a pezzi, altro che. | I'll tear you apart instead.
            """),
        (Moment.Insulted, """
            Questa te la incido sulla lapide. | I'll carve that on your grave.
            Ah ah! Hai appena firmato la tua fine. | Ha ha! You just signed your own end.
            Ti strappo la lingua. | I'll rip your tongue out.
            Nessuno me lo dice due volte. | Nobody tells me that twice.
            Coraggioso. E morto. | Brave. And dead.
            Ti farò urlare, stronzo. | I'll make you scream, asshole.
            """),
        (Moment.Prisoner, Prisoners),
    ];

    /// <summary>Whoever has thrown the weapon away says the same few things, whoever they were before.</summary>
    private const string Prisoners = """
        Ho fatto quello che volevi. | I did what you wanted.
        Non ho più armi, lo giuro. | I've got no more weapons, I swear.
        Posso andare adesso? | Can I go now?
        Ti prego, lasciami vivere. | Please, let me live.
        Sto fermo, sto fermo. | I'm not moving, I'm not moving.
        Che ne farai di me? | What will you do with me?
        Tranquillo, non faccio scherzi. | Relax, no tricks from me.
        Va bene, comandi tu. | All right, you're in charge.
        """;
}
