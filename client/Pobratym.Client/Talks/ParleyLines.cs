namespace Pobratym.Client.Talks;

/// <summary>What is said around a negotiation and must come out at once, so not from the AI.</summary>
public enum Remark
{
    /// <summary>Someone in cover asks to talk.</summary>
    Open,
    /// <summary>The talk has led nowhere.</summary>
    Over,
    /// <summary>They asked to talk, and the player has said nothing at all.</summary>
    NoAnswer,
    /// <summary>They are waiting, for words or for the weapon to go down, and the patience is running out.</summary>
    Hurry,
    /// <summary>The peace was a lie.</summary>
    Trick,
    Gift,
    /// <summary>A hot-headed teammate argues with the player.</summary>
    Object,
    /// <summary>A hot-headed teammate insults the other side.</summary>
    Insult,
    /// <summary>A calm teammate backs the player.</summary>
    Support,
    /// <summary>A teammate who was told to shut up, and won't yet.</summary>
    NotYet,
    /// <summary>A teammate who was told not to shoot, and goes on.</summary>
    KeepsShooting,
    /// <summary>A word to fill the wait while the answer is on its way.</summary>
    Thinking,
    /// <summary>The player must lower the weapon first.</summary>
    Demand,
    /// <summary>They have just seen the player, and order them to stop instead of shooting.</summary>
    Challenge,
    /// <summary>The player keeps aiming at them, and they still have patience.</summary>
    Reminder,
    /// <summary>The same, for the last time.</summary>
    LastWarning,
    /// <summary>The weapon is down: peace.</summary>
    Satisfied,
    /// <summary>Peace, but the backpack stays.</summary>
    WantBackpack,
    /// <summary>Peace, but the weapon on the player's back stays.</summary>
    WantWeapon,
    WantWarning,
    /// <summary>It is on the ground: peace.</summary>
    WantPaid,
    /// <summary>The player has waved.</summary>
    Hello,
    /// <summary>The middle finger, taken as a joke.</summary>
    FingerLaugh,
    /// <summary>And not.</summary>
    FingerAnger,
    /// <summary>And swallowed, by a prisoner or a coward.</summary>
    FingerFear,
    /// <summary>They have chosen bullets, and say so a moment before.</summary>
    Threat,
    /// <summary>In the middle of a fight, to whom they have already spoken to.</summary>
    Taunt,
    /// <summary>A frightened scav comes out with the hands up.</summary>
    GiveUp,
    /// <summary>A teammate to an enemy: give up.</summary>
    CallSurrender,
    /// <summary>The enemy won't.</summary>
    Defy,
    /// <summary>To the teammate who has shot someone who had surrendered.</summary>
    ScoldForPrisoner,
    /// <summary>To the teammate who has fired although told not to.</summary>
    ScoldForShooting,
    /// <summary>What the first one says for themselves.</summary>
    ExcuseForPrisoner,
    /// <summary>And the second one.</summary>
    ExcuseForShooting,
    /// <summary>A PMC to a scav who has surrendered: go away.</summary>
    LetGo,
    /// <summary>The same: stay there.</summary>
    StayDown,
    /// <summary>The same: too late.</summary>
    NoMercy,
}

/// <summary>
/// The same sentence is at the same place in every language, so one is the subtitle of the other.
/// Insults are about the person and the moment, never about where anyone comes from.
/// </summary>
public static class ParleyLines
{
    private static readonly string[] Languages = ["it", "en", "es", "fr", "pt", "ru", "uk"];

    private static readonly Dictionary<Remark, string[][]> Table = new()
    {
        [Remark.Open] =
        [
            ["No, non sparare! Parliamone!", "Fermo, non sparare! Nessuno deve morire qui!", "Basta sparare! Troviamo un accordo!"],
            ["No, don't shoot! Let's talk!", "Stop, don't shoot! Nobody has to die here!", "Stop shooting! Let's make a deal!"],
            ["¡No, no dispares! ¡Hablemos!", "¡Quieto, no dispares! ¡Nadie tiene que morir aquí!", "¡Basta de disparos! ¡Lleguemos a un acuerdo!"],
            ["Non, ne tire pas ! Parlons !", "Stop, ne tire pas ! Personne ne doit mourir ici !", "Arrête de tirer ! Trouvons un accord !"],
            ["Não, não dispares! Vamos conversar!", "Para, não dispares! Ninguém precisa de morrer aqui!", "Chega de tiros! Vamos chegar a um acordo!"],
            ["Нет, не стреляй! Давай поговорим!", "Стой, не стреляй! Никто не должен здесь умирать!", "Хватит стрелять! Давай договоримся!"],
            ["Ні, не стріляй! Поговорімо!", "Стій, не стріляй! Ніхто не мусить тут помирати!", "Годі стріляти! Домовмося!"],
        ],
        [Remark.Over] =
        [
            ["Basta chiacchiere!", "Ho sentito abbastanza. Peggio per te!"],
            ["Enough talk!", "I've heard enough. Too bad for you!"],
            ["¡Basta de charla!", "Ya he oído bastante. ¡Peor para ti!"],
            ["Assez parlé !", "J'en ai assez entendu. Tant pis pour toi !"],
            ["Chega de conversa!", "Já ouvi o suficiente. Pior para ti!"],
            ["Хватит болтать!", "Я услышал достаточно. Тебе же хуже!"],
            ["Годі балакати!", "Я почув досить. Тобі ж гірше!"],
        ],
        [Remark.Hurry] =
        [
            ["Allora? Sto aspettando!", "Ehi, sei sordo? Muoviti!", "Guarda che ho il dito sul grilletto!", "Non ho tutto il giorno!"],
            ["Well? I'm waiting!", "Hey, are you deaf? Move it!", "My finger's on the trigger here!", "I haven't got all day!"],
            ["¿Y bien? ¡Estoy esperando!", "Eh, ¿estás sordo? ¡Muévete!", "¡Mira que tengo el dedo en el gatillo!", "¡No tengo todo el día!"],
            ["Alors ? J'attends !", "Hé, t'es sourd ? Bouge-toi !", "J'ai le doigt sur la détente, hein !", "J'ai pas toute la journée !"],
            ["Então? Estou à espera!", "Ei, és surdo? Mexe-te!", "Olha que tenho o dedo no gatilho!", "Não tenho o dia todo!"],
            ["Ну? Я жду!", "Эй, оглох? Шевелись!", "У меня палец на курке!", "Я тут весь день стоять не буду!"],
            ["Ну? Я чекаю!", "Гей, оглух? Ворушись!", "У мене палець на гачку!", "Я тут цілий день стояти не буду!"],
        ],
        [Remark.NoAnswer] =
        [
            ["Non rispondi? Peggio per te!", "Niente da dire? Allora si spara!"],
            ["No answer? Too bad for you!", "Nothing to say? Then we shoot!"],
            ["¿No contestas? ¡Peor para ti!", "¿Nada que decir? ¡Entonces a tiros!"],
            ["Tu réponds pas ? Tant pis pour toi !", "Rien à dire ? Alors on tire !"],
            ["Não respondes? Pior para ti!", "Nada a dizer? Então é a tiro!"],
            ["Молчишь? Тебе же хуже!", "Нечего сказать? Тогда стреляем!"],
            ["Мовчиш? Тобі ж гірше!", "Нема що сказати? Тоді стріляємо!"],
        ],
        [Remark.KeepsShooting] =
        [
            ["Non smetto, quelli ci ammazzano!", "Io sparo, non mi faccio ammazzare!"],
            ["I'm not stopping, they'll kill us!", "I'm shooting, I won't let them kill me!"],
            ["¡No paro, que nos matan!", "¡Yo disparo, no me dejo matar!"],
            ["J'arrête pas, ils vont nous tuer !", "Moi je tire, je me laisse pas tuer !"],
            ["Não paro, eles matam-nos!", "Eu disparo, não me deixo matar!"],
            ["Не прекращу, они нас убьют!", "Я стреляю, я не дам себя убить!"],
            ["Не припиню, вони нас уб'ють!", "Я стріляю, я не дам себе вбити!"],
        ],
        [Remark.Trick] =
        [
            ["Ci sei cascato, ingenuo!", "Davvero ti sei fidato di me?"],
            ["You fell for it, fool!", "You really trusted me?"],
            ["¡Has picado, ingenuo!", "¿De verdad te fiaste de mí?"],
            ["Tu t'es fait avoir, naïf !", "Tu m'as vraiment fait confiance ?"],
            ["Caíste, ingénuo!", "Confiaste mesmo em mim?"],
            ["Попался, наивный!", "Ты правда мне поверил?"],
            ["Попався, наївний!", "Ти справді мені повірив?"],
        ],
        [Remark.Gift] =
        [
            ["Tieni, questo è per te.", "Prendi questo, in segno di pace."],
            ["Here, this is for you.", "Take this, as a sign of peace."],
            ["Toma, esto es para ti.", "Coge esto, en señal de paz."],
            ["Tiens, c'est pour toi.", "Prends ça, en signe de paix."],
            ["Toma, isto é para ti.", "Leva isto, em sinal de paz."],
            ["Держи, это тебе.", "Возьми это в знак мира."],
            ["Тримай, це тобі.", "Візьми це на знак миру."],
        ],
        [Remark.Object] =
        [
            ["Ma che ci parli a fare? Spariamogli e basta!", "Non mi fido di quello. Io non tratto.", "Stai perdendo tempo, appena ti giri ci spara!"],
            ["Why are you even talking to him? Let's just shoot!", "I don't trust that one. I don't negotiate.", "You're wasting time, he'll shoot as soon as you turn!"],
            ["¿Para qué hablas con él? ¡Disparemos y ya!", "No me fío de ese. Yo no negocio.", "¡Pierdes el tiempo, en cuanto te gires nos dispara!"],
            ["Pourquoi tu lui parles ? On tire et c'est tout !", "Je ne lui fais pas confiance. Moi, je ne négocie pas.", "Tu perds ton temps, il tirera dès que tu te retournes !"],
            ["Para que falas com ele? Vamos disparar e pronto!", "Não confio naquele. Eu não negoceio.", "Estás a perder tempo, mal te vires ele dispara!"],
            ["Зачем ты с ним говоришь? Стреляем, и всё!", "Я ему не верю. Я не договариваюсь.", "Зря тратишь время, отвернёшься, и он выстрелит!"],
            ["Нащо ти з ним говориш? Стріляймо, та й усе!", "Я йому не вірю. Я не домовляюся.", "Марно гаєш час, відвернешся, і він вистрелить!"],
        ],
        [Remark.Insult] =
        [
            ["Esci fuori, vigliacco di merda!", "Te la fai sotto, eh, pezzo di merda?", "Ti nascondi come un verme, bastardo!", "Chiudi quella bocca, idiota, o te la chiudo io!", "Vaffanculo tu e la tua tregua!"],
            ["Come out, you fucking coward!", "Shitting yourself, huh, you piece of shit?", "Hiding like a worm, you bastard!", "Shut your mouth, idiot, or I'll shut it for you!", "Fuck you and your truce!"],
            ["¡Sal de ahí, cobarde de mierda!", "Te estás cagando, ¿eh, pedazo de mierda?", "¡Te escondes como un gusano, cabrón!", "¡Cierra la boca, idiota, o te la cierro yo!", "¡A la mierda tú y tu tregua!"],
            ["Sors de là, sale lâche !", "Tu te chies dessus, hein, espèce de merde ?", "Tu te caches comme un ver, salaud !", "Ferme-la, idiot, ou c'est moi qui te la ferme !", "Va te faire foutre, toi et ta trêve !"],
            ["Sai daí, cobarde de merda!", "Estás a borrar-te todo, seu merdas?", "Escondes-te como um verme, cabrão!", "Cala a boca, idiota, ou calo-ta eu!", "Vai à merda, tu e a tua trégua!"],
            ["Выходи, трус поганый!", "Обосрался, да, кусок дерьма?", "Прячешься, как червяк, ублюдок!", "Закрой рот, идиот, или я сам его закрою!", "Пошёл ты со своим перемирием!"],
            ["Виходь, боягузе паршивий!", "Обісрався, так, шматок лайна?", "Ховаєшся, як хробак, виродку!", "Стули пельку, ідіоте, бо я сам її стулю!", "Пішов ти зі своїм перемир'ям!"],
        ],
        [Remark.Support] =
        [
            ["Fai bene a parlarci. Ti copro.", "Con calma, ci stai riuscendo."],
            ["Good call, talking. I've got you covered.", "Easy does it, it's working."],
            ["Haces bien en hablar. Te cubro.", "Con calma, lo estás logrando."],
            ["Tu fais bien de parler. Je te couvre.", "Doucement, tu y arrives."],
            ["Fazes bem em falar. Eu cubro-te.", "Com calma, estás a conseguir."],
            ["Правильно, что говоришь. Я прикрою.", "Спокойно, у тебя получается."],
            ["Правильно, що говориш. Я прикрию.", "Спокійно, у тебе виходить."],
        ],
        [Remark.NotYet] =
        [
            ["No, stavolta mi senti!", "Calmo un cazzo! Quello ci ammazza!"],
            ["No, this time you listen to me!", "Calm my ass! He'll kill us!"],
            ["¡No, esta vez me escuchas!", "¡Qué calma ni qué mierda! ¡Ese nos mata!"],
            ["Non, cette fois tu m'écoutes !", "Du calme, mon cul ! Il va nous tuer !"],
            ["Não, desta vez ouves-me!", "Calma o caraças! Ele mata-nos!"],
            ["Нет, на этот раз ты меня послушай!", "Какое, к чёрту, спокойно! Он нас убьёт!"],
            ["Ні, цього разу ти мене послухай!", "Який, до біса, спокій! Він нас уб'є!"],
        ],
        [Remark.Thinking] =
        [
            ["Allora...", "Senti...", "Aspetta...", "Dunque...", "Un attimo...", "Vediamo..."],
            ["Well...", "Listen...", "Hold on...", "Right...", "One second...", "Let's see..."],
            ["Bueno...", "Oye...", "Espera...", "Pues...", "Un momento...", "A ver..."],
            ["Alors...", "Écoute...", "Attends...", "Bon...", "Une seconde...", "Voyons..."],
            ["Bem...", "Olha...", "Espera...", "Pois...", "Um momento...", "Vejamos..."],
            ["Ну...", "Слушай...", "Подожди...", "Так...", "Секунду...", "Посмотрим..."],
            ["Ну...", "Слухай...", "Зачекай...", "Так...", "Секунду...", "Подивимось..."],
        ],
        [Remark.Demand] =
        [
            ["Prima abbassa l'arma!", "Giù l'arma, poi parliamo!"],
            ["Lower your weapon first!", "Gun down, then we talk!"],
            ["¡Primero baja el arma!", "¡Baja el arma y hablamos!"],
            ["Baisse ton arme d'abord !", "L'arme en bas, puis on parle !"],
            ["Primeiro baixa a arma!", "Arma para baixo, depois falamos!"],
            ["Сначала опусти оружие!", "Ствол вниз, потом поговорим!"],
            ["Спочатку опусти зброю!", "Зброю вниз, потім поговоримо!"],
        ],
        [Remark.Challenge] =
        [
            ["Fermo lì! Abbassa l'arma!", "Alt! Chi sei? Giù quell'arma!", "Ehi, tu! Giù l'arma o sparo!", "Non un passo! Abbassa l'arma e parla!", "Fermati! Metti giù quell'arma!", "Chi va là? Abbassa il ferro, subito!"],
            ["Stop right there! Lower your weapon!", "Halt! Who are you? Gun down!", "Hey, you! Gun down or I shoot!", "Not one step! Lower your weapon and talk!", "Hold it! Put that gun down!", "Who goes there? Lower it, right now!"],
            ["¡Quieto ahí! ¡Baja el arma!", "¡Alto! ¿Quién eres? ¡Baja esa arma!", "¡Eh, tú! ¡Baja el arma o disparo!", "¡Ni un paso! ¡Baja el arma y habla!", "¡Detente! ¡Baja ese trasto!", "¿Quién va? ¡Baja el arma ahora mismo!"],
            ["Bouge pas ! Baisse ton arme !", "Halte ! T'es qui ? Baisse cette arme !", "Hé, toi ! Baisse ton arme ou je tire !", "Pas un pas ! Baisse ton arme et parle !", "Arrête-toi ! Pose cette arme !", "Qui va là ? Baisse ça, tout de suite !"],
            ["Quieto aí! Baixa a arma!", "Alto! Quem és tu? Baixa essa arma!", "Ei, tu! Baixa a arma ou disparo!", "Nem um passo! Baixa a arma e fala!", "Para! Põe essa arma para baixo!", "Quem vem lá? Baixa isso, já!"],
            ["Стой на месте! Опусти оружие!", "Стой! Кто такой? Опусти ствол!", "Эй, ты! Опусти ствол, или стреляю!", "Ни шагу! Опусти оружие и говори!", "Замри! Убери ствол!", "Кто идёт? Опусти оружие, живо!"],
            ["Стій на місці! Опусти зброю!", "Стій! Хто такий? Опусти ствол!", "Гей, ти! Опусти зброю, бо стріляю!", "Ні кроку! Опусти зброю й говори!", "Завмри! Прибери ствол!", "Хто йде? Опусти зброю, швидко!"],
        ],
        [Remark.GiveUp] =
        [
            ["Non sparare! Vengo fuori, ho le mani alzate!", "Mi arrendo! Guarda, butto l'arma!", "Ti prego, non uccidermi! Ho le mani in alto!", "Basta, basta! Non voglio morire qui!"],
            ["Don't shoot! I'm coming out, my hands are up!", "I surrender! Look, I'm dropping the gun!", "Please don't kill me! My hands are up!", "Enough, enough! I don't want to die here!"],
            ["¡No dispares! ¡Salgo con las manos en alto!", "¡Me rindo! ¡Mira, tiro el arma!", "¡Por favor, no me mates! ¡Tengo las manos arriba!", "¡Basta, basta! ¡No quiero morir aquí!"],
            ["Ne tire pas ! Je sors les mains en l'air !", "Je me rends ! Regarde, je jette mon arme !", "Pitié, ne me tue pas ! J'ai les mains en l'air !", "Assez, assez ! Je veux pas mourir ici !"],
            ["Não dispares! Vou sair com as mãos no ar!", "Rendo-me! Olha, largo a arma!", "Por favor, não me mates! Tenho as mãos no ar!", "Chega, chega! Não quero morrer aqui!"],
            ["Не стреляй! Я выхожу, руки подняты!", "Сдаюсь! Смотри, бросаю ствол!", "Прошу, не убивай! Руки вверху!", "Всё, хватит! Я не хочу здесь подыхать!"],
            ["Не стріляй! Я виходжу, руки підняті!", "Здаюся! Дивись, кидаю зброю!", "Благаю, не вбивай! Руки вгорі!", "Усе, годі! Я не хочу тут помирати!"],
        ],
        [Remark.CallSurrender] =
        [
            ["Butta l'arma e arrenditi!", "Mani in alto! Sei circondato!", "Arrenditi e resti vivo!", "Giù il ferro, mani in vista!"],
            ["Drop the gun and surrender!", "Hands up! You're surrounded!", "Surrender and you'll live!", "Gun on the ground, hands where I can see them!"],
            ["¡Tira el arma y ríndete!", "¡Manos arriba! ¡Estás rodeado!", "¡Ríndete y vivirás!", "¡El arma al suelo, las manos a la vista!"],
            ["Jette ton arme et rends-toi !", "Les mains en l'air ! T'es encerclé !", "Rends-toi et tu vivras !", "L'arme par terre, les mains bien en vue !"],
            ["Larga a arma e rende-te!", "Mãos ao ar! Estás cercado!", "Rende-te e ficas vivo!", "Arma no chão, mãos à vista!"],
            ["Бросай оружие и сдавайся!", "Руки вверх! Ты окружён!", "Сдавайся, и будешь жить!", "Ствол на землю, руки на виду!"],
            ["Кидай зброю і здавайся!", "Руки вгору! Ти оточений!", "Здавайся, і житимеш!", "Ствол на землю, руки на видноті!"],
        ],
        [Remark.Defy] =
        [
            ["Arrendermi? Mai!", "Vieni a prendermi, se hai il coraggio!", "Col cazzo che mi arrendo!"],
            ["Surrender? Never!", "Come and get me, if you've got the guts!", "Like hell I'll surrender!"],
            ["¿Rendirme? ¡Nunca!", "¡Ven a por mí, si tienes huevos!", "¡Y una mierda me rindo!"],
            ["Me rendre ? Jamais !", "Viens me chercher, si t'as des tripes !", "Me rendre, mon cul !"],
            ["Render-me? Nunca!", "Vem buscar-me, se tens coragem!", "Render-me, o caralho!"],
            ["Сдаться? Никогда!", "Иди и возьми меня, если не трус!", "Хрен тебе, а не сдаться!"],
            ["Здатися? Ніколи!", "Йди й візьми мене, якщо не боягуз!", "Хрін тобі, а не здатися!"],
        ],
        [Remark.ScoldForPrisoner] =
        [
            ["Ma sei impazzito? Si era arreso!", "Che cazzo hai fatto? Aveva le mani alzate!", "Era disarmato, animale!"],
            ["Are you crazy? He had surrendered!", "What the fuck did you do? His hands were up!", "He was unarmed, you animal!"],
            ["¿Estás loco? ¡Se había rendido!", "¿Qué coño has hecho? ¡Tenía las manos arriba!", "¡Estaba desarmado, animal!"],
            ["T'es malade ? Il s'était rendu !", "Qu'est-ce que t'as foutu ? Il avait les mains en l'air !", "Il était désarmé, espèce d'animal !"],
            ["Estás maluco? Ele tinha-se rendido!", "Que merda fizeste? Ele tinha as mãos no ar!", "Estava desarmado, seu animal!"],
            ["Ты спятил? Он же сдался!", "Ты что натворил, мать твою? У него руки были подняты!", "Он был без оружия, скотина!"],
            ["Ти здурів? Він же здався!", "Ти що накоїв, чорт забирай? У нього руки були підняті!", "Він був без зброї, тварюко!"],
        ],
        [Remark.ScoldForShooting] =
        [
            ["Che cazzo spari? Ha detto di non sparare!", "Non si spara, idiota! Sei sordo?", "Cessa il fuoco! Ci fai ammazzare tutti!"],
            ["What the fuck are you shooting at? The order was to hold fire!", "Hold your fire, idiot! Are you deaf?", "Cease fire! You'll get us all killed!"],
            ["¿A qué coño disparas? ¡La orden era no disparar!", "¡No se dispara, idiota! ¿Estás sordo?", "¡Alto el fuego! ¡Vas a hacer que nos maten a todos!"],
            ["Pourquoi tu tires, bordel ? L'ordre, c'était de pas tirer !", "On tire pas, idiot ! T'es sourd ?", "Cesse le feu ! Tu vas tous nous faire tuer !"],
            ["Estás a disparar porquê, caralho? A ordem era não disparar!", "Não se dispara, idiota! És surdo?", "Cessa o fogo! Vais matar-nos a todos!"],
            ["Какого хрена ты стреляешь? Был приказ не стрелять!", "Не стрелять, идиот! Ты оглох?", "Прекрати огонь! Ты нас всех угробишь!"],
            ["Якого біса ти стріляєш? Був наказ не стріляти!", "Не стріляти, ідіоте! Ти оглух?", "Припини вогонь! Ти нас усіх угробиш!"],
        ],
        [Remark.ExcuseForPrisoner] =
        [
            ["Stava infilando la mano in tasca, giuro!", "Mi è partito un colpo... può succedere, no?", "Aveva una granata! Mi sembrava una granata...", "Mi guardava male."],
            ["He was reaching into his pocket, I swear!", "The gun just went off... it happens, right?", "He had a grenade! It looked like a grenade...", "He was looking at me funny."],
            ["¡Estaba metiendo la mano en el bolsillo, lo juro!", "Se me ha escapado un tiro... puede pasar, ¿no?", "¡Tenía una granada! Me pareció una granada...", "Me miraba mal."],
            ["Il mettait la main dans sa poche, je te jure !", "Le coup est parti tout seul... ça arrive, non ?", "Il avait une grenade ! On aurait dit une grenade...", "Il me regardait de travers."],
            ["Ele estava a meter a mão no bolso, juro!", "Escapou-me um tiro... pode acontecer, não?", "Ele tinha uma granada! Parecia uma granada...", "Estava a olhar-me de lado."],
            ["Он в карман полез, клянусь!", "Само выстрелило... бывает же, да?", "У него граната была! Ну, похоже на гранату...", "Он на меня косо смотрел."],
            ["Він у кишеню поліз, присягаюся!", "Воно саме вистрілило... буває ж, так?", "У нього граната була! Ну, схоже на гранату...", "Він на мене криво дивився."],
        ],
        [Remark.ExcuseForShooting] =
        [
            ["Mi aveva nel mirino, che dovevo fare?", "Credevo che valesse solo per gli altri!", "La radio gracchiava, avevo capito \"sparate\"!", "Mi è scivolato il dito, va bene?"],
            ["He had me in his sights, what was I supposed to do?", "I thought that was only for the others!", "The radio was crackling, I heard \"open fire\"!", "My finger slipped, all right?"],
            ["Me tenía en la mira, ¿qué iba a hacer?", "¡Creía que eso era solo para los demás!", "La radio hacía ruido, ¡entendí \"disparad\"!", "Se me resbaló el dedo, ¿vale?"],
            ["Il m'avait en joue, je devais faire quoi ?", "Je croyais que c'était que pour les autres !", "La radio grésillait, j'ai compris \"tirez\" !", "Mon doigt a glissé, ça va ?"],
            ["Ele tinha-me na mira, que havia eu de fazer?", "Pensei que isso era só para os outros!", "O rádio estava a chiar, percebi \"disparem\"!", "Escorregou-me o dedo, está bem?"],
            ["Он меня на мушке держал, что мне было делать?", "Я думал, это только для остальных!", "Рация трещала, мне послышалось \"огонь\"!", "Палец соскользнул, ясно?"],
            ["Він мене на мушці тримав, що мені було робити?", "Я думав, це тільки для інших!", "Рація тріщала, мені почулося \"вогонь\"!", "Палець зісковзнув, ясно?"],
        ],
        [Remark.LetGo] =
        [
            ["Sparisci, prima che cambi idea!", "Vattene. E non farti più vedere!", "Corri, e non voltarti!"],
            ["Get lost before I change my mind!", "Go. And don't let me see you again!", "Run, and don't look back!"],
            ["¡Lárgate antes de que cambie de idea!", "Vete. ¡Y que no te vuelva a ver!", "¡Corre y no mires atrás!"],
            ["Dégage avant que je change d'avis !", "Va-t'en. Et que je te revoie plus !", "Cours, et te retourne pas !"],
            ["Desaparece antes que eu mude de ideias!", "Vai-te embora. E não te quero ver mais!", "Corre e não olhes para trás!"],
            ["Проваливай, пока я не передумал!", "Уходи. И чтоб я тебя больше не видел!", "Беги и не оглядывайся!"],
            ["Щезни, поки я не передумав!", "Іди. І щоб я тебе більше не бачив!", "Біжи й не озирайся!"],
        ],
        [Remark.StayDown] =
        [
            ["Resta lì e non muoverti!", "Giù, e conta fino a cento!", "Fermo lì. Se ti alzi, sparo!"],
            ["Stay there and don't move!", "Down, and count to a hundred!", "Stay put. Get up and I shoot!"],
            ["¡Quédate ahí y no te muevas!", "¡Al suelo, y cuenta hasta cien!", "Quieto ahí. ¡Si te levantas, disparo!"],
            ["Reste là et bouge pas !", "À terre, et compte jusqu'à cent !", "Bouge pas de là. Si tu te lèves, je tire !"],
            ["Fica aí e não te mexas!", "Para baixo, e conta até cem!", "Quieto aí. Se te levantas, disparo!"],
            ["Сиди там и не двигайся!", "Вниз, и считай до ста!", "Замри там. Встанешь, стреляю!"],
            ["Сиди там і не рухайся!", "Униз, і рахуй до ста!", "Завмри там. Встанеш, стріляю!"],
        ],
        [Remark.NoMercy] =
        [
            ["Troppo tardi per arrendersi!", "Io non faccio prigionieri!"],
            ["Too late to surrender!", "I don't take prisoners!"],
            ["¡Demasiado tarde para rendirse!", "¡Yo no hago prisioneros!"],
            ["Trop tard pour se rendre !", "Moi, je fais pas de prisonniers !"],
            ["Tarde demais para te renderes!", "Eu não faço prisioneiros!"],
            ["Поздно сдаваться!", "Я пленных не беру!"],
            ["Пізно здаватися!", "Я полонених не беру!"],
        ],
        [Remark.Reminder] =
        [
            ["Ehi, non puntarmela addosso!", "Calma! Punta quella canna da un'altra parte!", "Non voglio spararti, ma smetti di mirarmi!"],
            ["Hey, don't point that at me!", "Easy! Point that barrel somewhere else!", "I don't want to shoot you, but stop aiming at me!"],
            ["¡Eh, no me apuntes!", "¡Calma! ¡Apunta ese cañón a otro lado!", "No quiero dispararte, ¡pero deja de apuntarme!"],
            ["Hé, pointe pas ça sur moi !", "Du calme ! Pointe ce canon ailleurs !", "Je veux pas te tirer dessus, mais arrête de me viser !"],
            ["Ei, não me apontes isso!", "Calma! Aponta esse cano para outro lado!", "Não quero disparar, mas para de me apontar!"],
            ["Эй, не целься в меня!", "Спокойно! Отведи ствол в сторону!", "Я не хочу стрелять, но хватит в меня целиться!"],
            ["Гей, не цілься в мене!", "Спокійно! Відведи ствол убік!", "Я не хочу стріляти, але годі в мене цілитися!"],
        ],
        [Remark.LastWarning] =
        [
            ["Ultimo avviso: abbassa l'arma!", "Abbassala subito, o sparo!"],
            ["Last warning: lower your weapon!", "Lower it now, or I shoot!"],
            ["Último aviso: ¡baja el arma!", "¡Bájala ya, o disparo!"],
            ["Dernier avertissement : baisse ton arme !", "Baisse-la tout de suite, ou je tire !"],
            ["Último aviso: baixa a arma!", "Baixa-a já, ou disparo!"],
            ["Последнее предупреждение: опусти оружие!", "Опусти сейчас же, или стреляю!"],
            ["Останнє попередження: опусти зброю!", "Опусти негайно, бо стріляю!"],
        ],
        [Remark.Satisfied] =
        [
            ["Bene, così. Nessuno si fa male.", "Va bene. Non sparo.", "Ecco, bravo. Tieni le mani calme.", "Meglio così. Oggi non muore nessuno.", "Ok, ok. Tu non spari, io non sparo."],
            ["Good, like that. Nobody gets hurt.", "All right. I won't shoot.", "That's it. Keep your hands calm.", "Better. Nobody dies today.", "Okay, okay. You don't shoot, I don't shoot."],
            ["Bien, así. Nadie sale herido.", "Está bien. No disparo.", "Eso es. Las manos tranquilas.", "Mejor así. Hoy no muere nadie.", "Vale, vale. Tú no disparas, yo no disparo."],
            ["Bien, comme ça. Personne n'est blessé.", "D'accord. Je ne tire pas.", "Voilà. Garde les mains calmes.", "C'est mieux. Personne ne meurt aujourd'hui.", "OK, OK. Tu tires pas, je tire pas."],
            ["Bem, assim. Ninguém se magoa.", "Está bem. Não disparo.", "Isso mesmo. Mãos quietas.", "Melhor assim. Hoje não morre ninguém.", "Está bem, está bem. Tu não disparas, eu não disparo."],
            ["Вот так, хорошо. Никто не пострадает.", "Ладно. Не стреляю.", "Вот, молодец. Руки держи спокойно.", "Так-то лучше. Сегодня никто не умрёт.", "Ладно, ладно. Ты не стреляешь, я не стреляю."],
            ["Отак, добре. Ніхто не постраждає.", "Гаразд. Не стріляю.", "Отак, молодець. Руки тримай спокійно.", "Так краще. Сьогодні ніхто не помре.", "Гаразд, гаразд. Ти не стріляєш, я не стріляю."],
        ],
        [Remark.WantBackpack] =
        [
            ["Lascia lo zaino e te ne vai vivo.", "Lo zaino resta qui. Mettilo a terra!"],
            ["Leave the backpack and you walk away alive.", "The backpack stays here. Put it down!"],
            ["Deja la mochila y te vas vivo.", "La mochila se queda aquí. ¡Déjala en el suelo!"],
            ["Laisse le sac et tu repars vivant.", "Le sac reste ici. Pose-le par terre !"],
            ["Deixa a mochila e sais daqui vivo.", "A mochila fica aqui. Põe-na no chão!"],
            ["Оставь рюкзак и уйдёшь живым.", "Рюкзак останется здесь. Клади на землю!"],
            ["Лишай рюкзак і підеш живим.", "Рюкзак лишиться тут. Клади на землю!"],
        ],
        [Remark.WantWeapon] =
        [
            ["L'altra arma la lasci qui, poi vai.", "Quella che hai sulla schiena resta qui. A terra!"],
            ["The other gun stays here, then you go.", "The one on your back stays here. On the ground!"],
            ["La otra arma la dejas aquí y te vas.", "La que llevas a la espalda se queda aquí. ¡Al suelo!"],
            ["L'autre arme, tu la laisses ici, puis tu pars.", "Celle que t'as dans le dos reste ici. Par terre !"],
            ["A outra arma deixas aqui e vais embora.", "A que tens às costas fica aqui. No chão!"],
            ["Второй ствол оставишь здесь и иди.", "То, что у тебя за спиной, останется здесь. На землю!"],
            ["Другу зброю лишиш тут і йди.", "Те, що в тебе за спиною, лишиться тут. На землю!"],
        ],
        [Remark.WantWarning] =
        [
            ["Allora? Mettilo a terra, non lo ripeto più!", "Ho finito la pazienza. A terra, subito!"],
            ["Well? Put it down, I won't say it again!", "I'm out of patience. On the ground, now!"],
            ["¿Y bien? ¡Al suelo, no lo repito más!", "Se me acabó la paciencia. ¡Al suelo, ya!"],
            ["Alors ? Pose ça par terre, je le répète pas !", "J'ai plus de patience. Par terre, tout de suite !"],
            ["Então? Põe isso no chão, não repito!", "Acabou-se a paciência. No chão, já!"],
            ["Ну? Клади на землю, повторять не буду!", "Терпение кончилось. На землю, живо!"],
            ["Ну? Клади на землю, повторювати не буду!", "Терпець урвався. На землю, негайно!"],
        ],
        [Remark.WantPaid] =
        [
            ["Bravo. Adesso sparisci, e non toccarlo più.", "Affare fatto. Non sparo."],
            ["Good. Now get lost, and don't touch it again.", "It's a deal. I won't shoot."],
            ["Bien. Ahora lárgate, y no lo toques más.", "Trato hecho. No disparo."],
            ["Bien. Maintenant dégage, et n'y touche plus.", "Marché conclu. Je ne tire pas."],
            ["Muito bem. Agora desaparece, e não lhe toques mais.", "Negócio fechado. Não disparo."],
            ["Молодец. Теперь исчезни и больше не трогай.", "Договорились. Не стреляю."],
            ["Молодець. Тепер зникни й більше не чіпай.", "Домовилися. Не стріляю."],
        ],
        [Remark.Hello] =
        [
            ["Ehi. Ciao.", "Salve. Tutto tranquillo?"],
            ["Hey. Hi.", "Hello. All quiet?"],
            ["Eh. Hola.", "Buenas. ¿Todo tranquilo?"],
            ["Hé. Salut.", "Salut. Tout est calme ?"],
            ["Ei. Olá.", "Olá. Tudo calmo?"],
            ["Эй. Привет.", "Здорово. Всё тихо?"],
            ["Гей. Привіт.", "Здоров. Усе тихо?"],
        ],
        [Remark.FingerLaugh] =
        [
            ["Ah ah! Che coraggio!", "Tutto qui? Mia nonna fa di peggio!"],
            ["Ha ha! So brave!", "That's all? My grandma does worse!"],
            ["¡Ja, ja! ¡Qué valor!", "¿Eso es todo? ¡Mi abuela lo hace peor!"],
            ["Ha ha ! Quel courage !", "C'est tout ? Ma grand-mère fait pire !"],
            ["Ah ah! Que coragem!", "Só isso? A minha avó faz pior!"],
            ["Ха-ха! Какой смелый!", "И это всё? Моя бабка и то хлеще!"],
            ["Ха-ха! Який сміливий!", "І це все? Моя баба й то крутіше!"],
        ],
        [Remark.FingerAnger] =
        [
            ["Quel dito te lo spezzo, stronzo!", "Fallo un'altra volta e ti ammazzo!"],
            ["I'll break that finger, asshole!", "Do that again and I'll kill you!"],
            ["¡Ese dedo te lo rompo, gilipollas!", "¡Hazlo otra vez y te mato!"],
            ["Ce doigt, je vais te le casser, connard !", "Refais ça et je te tue !"],
            ["Parto-te esse dedo, palhaço!", "Faz isso outra vez e mato-te!"],
            ["Я тебе этот палец сломаю, козёл!", "Ещё раз так сделаешь, убью!"],
            ["Я тобі той палець зламаю, козле!", "Ще раз так зробиш, уб'ю!"],
        ],
        [Remark.FingerFear] =
        [
            ["Ok, ok, me lo merito... Non voglio guai.", "Sì, sì, ho capito. Comandi tu.", "Offendi pure, basta che non spari."],
            ["Okay, okay, I had that coming... I don't want trouble.", "Yeah, yeah, I get it. You're in charge.", "Insult me all you want, just don't shoot."],
            ["Vale, vale, me lo merezco... No quiero líos.", "Sí, sí, entendido. Mandas tú.", "Insúltame lo que quieras, pero no dispares."],
            ["OK, OK, je l'ai mérité... Je veux pas d'ennuis.", "Oui, oui, j'ai compris. C'est toi qui commandes.", "Insulte-moi si tu veux, mais tire pas."],
            ["Está bem, está bem, eu mereço... Não quero sarilhos.", "Sim, sim, percebi. Mandas tu.", "Insulta à vontade, mas não dispares."],
            ["Ладно, ладно, заслужил... Мне проблемы не нужны.", "Да-да, понял. Ты главный.", "Обзывай сколько хочешь, только не стреляй."],
            ["Гаразд, гаразд, заслужив... Мені клопоту не треба.", "Так-так, зрозумів. Ти тут головний.", "Ображай скільки хочеш, тільки не стріляй."],
        ],
        [Remark.Taunt] =
        [
            ["Allora, non parli più?", "Vieni fuori, codardo!", "Hai qualcosa da offrirmi, o ti ammazzo e basta?", "Da qui non esci vivo!", "Dimmi perché non dovrei ammazzarti!"],
            ["What, nothing more to say?", "Come out, coward!", "Got something to offer me, or do I just kill you?", "You're not getting out of here alive!", "Tell me why I shouldn't kill you!"],
            ["¿Qué, ya no hablas?", "¡Sal de ahí, cobarde!", "¿Tienes algo que ofrecerme, o te mato y ya?", "¡De aquí no sales vivo!", "¡Dime por qué no debería matarte!"],
            ["Alors, tu dis plus rien ?", "Sors de là, lâche !", "T'as quelque chose à m'offrir, ou je te tue direct ?", "Tu sortiras pas d'ici vivant !", "Dis-moi pourquoi je devrais pas te tuer !"],
            ["Então, já não falas?", "Sai daí, cobarde!", "Tens algo para me oferecer, ou mato-te e pronto?", "Daqui não sais vivo!", "Diz-me porque não te devia matar!"],
            ["Ну что, больше не болтаешь?", "Выходи, трус!", "Есть что предложить, или мне тебя просто убить?", "Живым ты отсюда не уйдёшь!", "Скажи, почему мне тебя не убить!"],
            ["Ну що, більше не балакаєш?", "Виходь, боягузе!", "Маєш що запропонувати, чи мені тебе просто вбити?", "Живим ти звідси не вийдеш!", "Скажи, чому мені тебе не вбити!"],
        ],
        [Remark.Threat] =
        [
            ["Ti ho visto, sei morto!", "Hai sbagliato strada, stronzo!", "Questa è casa mia! Ti ammazzo!"],
            ["I see you, you're dead!", "Wrong way, asshole!", "This is my turf! I'll kill you!"],
            ["¡Te he visto, estás muerto!", "¡Te equivocaste de camino, cabrón!", "¡Esta es mi zona! ¡Te mato!"],
            ["Je t'ai vu, t'es mort !", "Tu t'es trompé de chemin, connard !", "Ici c'est chez moi ! Je vais te tuer !"],
            ["Já te vi, estás morto!", "Enganaste-te no caminho, cabrão!", "Esta zona é minha! Vou matar-te!"],
            ["Я тебя вижу, ты труп!", "Не туда зашёл, козёл!", "Это моя земля! Убью!"],
            ["Я тебе бачу, ти труп!", "Не туди зайшов, козле!", "Це моя земля! Уб'ю!"],
        ],
    };

    private static readonly Dictionary<string, string> Styles = Table
        .SelectMany(row => row.Value.SelectMany(lines => lines).Select(line => (line, Style: StyleOf(row.Key))))
        .GroupBy(row => row.line).ToDictionary(same => same.Key, same => same.First().Style);

    public static string StyleOf(Remark remark) => remark switch
    {
        Remark.Open => "shouting, desperate",
        Remark.GiveUp => "shouting, terrified, pleading",
        Remark.LetGo => "shouting, contemptuous",
        Remark.CallSurrender => "shouting, commanding",
        Remark.Defy => "shouting, defiant",
        Remark.ScoldForPrisoner or Remark.ScoldForShooting => "shouting, furious",
        Remark.ExcuseForPrisoner or Remark.ExcuseForShooting => "defensive, not convincing",
        Remark.StayDown => "shouting, commanding",
        Remark.NoMercy => "cold, cruel",
        Remark.Over or Remark.NoAnswer => "shouting, angry",
        Remark.Trick => "mocking, cruel",
        Remark.Gift => "low voice, wary",
        Remark.Object => "irritated, tense",
        Remark.Insult => "shouting, furious",
        Remark.Support => "low voice, calm",
        Remark.NotYet or Remark.KeepsShooting => "angry, stubborn",
        Remark.Thinking => "hesitant, tense",
        Remark.Demand or Remark.Challenge or Remark.Reminder => "shouting, tense",
        Remark.Hurry => "impatient, on edge",
        Remark.LastWarning or Remark.WantWarning => "shouting, threatening",
        Remark.WantBackpack or Remark.WantWeapon => "cold, threatening",
        Remark.Hello => "calm, a little wary",
        Remark.FingerLaugh => "laughing, mocking",
        Remark.FingerAnger => "shouting, furious",
        Remark.FingerFear => "low voice, humiliated",
        Remark.Threat or Remark.Taunt => "shouting, menacing",
        _ => "relieved, still wary",
    };

    /// <summary>How one of these lines is said. Null when it isn't one of them.</summary>
    public static string? StyleOf(string line) => Styles.GetValueOrDefault(line) ?? QuickCalls.StyleOf(line) ?? ReadyLines.StyleOf(line);

    /// <summary>What must come out at once, so is worth having spoken in advance.</summary>
    /// <param name="sparing">True when each one costs money: then only what fills the wait.</param>
    public static IEnumerable<string> Quick(string language, bool sparing = false) => sparing
        ? [For(Remark.Thinking, language)[0]]
        : new[] { Remark.Thinking, Remark.Challenge, Remark.Demand, Remark.LastWarning, Remark.Satisfied }.SelectMany(remark => For(remark, language));

    /// <summary>English for the languages that are missing.</summary>
    public static string[] For(Remark remark, string language) =>
        Table[remark][Array.IndexOf(Languages, language.ToLowerInvariant()) is >= 0 and var column ? column : 1];
}
