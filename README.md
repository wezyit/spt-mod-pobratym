# Pobratym

Mod per SPT 5.0 che dà vita agli NPC con l'AI. Per ora: chat con i trader.

## AI

- **Claude** (predefinito, `claude-haiku-5-5`): serve una chiave da <https://platform.claude.com/settings/keys>.
- **Gemini**, **OpenAI**, **Groq** o un altro servizio compatibile OpenAI, con la propria chiave.
- **Qwen sul PC**, tramite Ollama: gratis e senza chiave, scarica 3-4 GB. Il nome del modello si cambia dal pannello.

## Installare

Estrai lo zip e apri `Installa Pobratym.bat`. Una procedura guidata trova SPT 5.0, chiede lingua, AI e chi capisce la tua voce,
poi copia i file e scarica i modelli. Se si interrompe, rilanciala: riparte da dove era arrivata.

Per aggiornare, premi "Aggiorna" nel pannello, sotto il nome, e scegli lo zip nuovo senza estrarlo. In alternativa apri l'installer della versione nuova,
che trova quella installata. Chiavi, impostazioni, squadra, foto e modelli restano.
Poi, in gioco, scrivi a un trader dai contatti del Messenger.

I trader compaiono come contatti separati dalla loro posta normale, perché il gioco non permette di scrivere in quella.

## Parlare agli scav

In raid, tieni premuto il tasto **voce** (J) e parla nella tua lingua a chi ti sta intorno: scav, PMC, guardie, boss o compagni.
Se uno sconosciuto ti può sentire risponde lui, e i tuoi compagni stanno zitti: per parlare a loro chiamali per nome, per numero
o con "ragazzi" o "squadra", dai un ordine chiaro ("seguitemi", "sparate"), oppure usa la radio. Puoi chiedere una tregua, dirgli di arrendersi,
farti dare lo zaino o mandarlo via. Valgono anche le frasi del menu del gioco, che non usano l'AI:
"cessate il fuoco" e "collaborazione" per la tregua, "fermo" per la resa.

- Lo scav non dice sempre di sì: contano la distanza, le ferite, i compagni, e se gli hai già sparato.
- Chi si arrende butta le armi e alza le mani finché non gli dici di andarsene. Alcuni si accovacciano dove sono, altri ti vengono incontro e si fermano a qualche metro.
- Uno scav rimasto solo, se è molto spaventato, può uscire con le mani alzate senza che tu gli dica niente.
- Vicino a te gli scav possono arrendersi anche a un PMC che non sei tu: il PMC può risparmiarli, mandarli via o sparargli, e tu fai in tempo a metterti in mezzo. Si spegne nelle impostazioni del plugin ("Si arrendono anche agli altri PMC").
- La tregua vale per tutto il suo gruppo e finisce se ne colpisci uno.
- PMC e guardie si convincono molto più difficilmente degli scav. I boss a volte accettano una tregua, ma non si arrendono mai.

### Trattare

- **L'incontro:** chi ti vede spesso non spara subito: si ferma e ti ordina di abbassare l'arma. Hai una quindicina di secondi per farlo (U) o per rispondere: quando perde la pazienza te lo grida, poi arriva un ultimo avviso. Se gli punti l'arma addosso si arrabbia molto prima: dopo circa 4 secondi l'ultimo avviso, dopo altri 3 spara. Con l'aggressività sotto 30 ha più pazienza: a 15, cioè in Facile, aspetta quasi mezzo minuto, ti dice due volte di non mirarlo e spara solo dopo una trentina di secondi con l'arma puntata. Succede più spesso con gli scav, meno con i PMC, di rado con guardie e boss. Chi hai già colpito, o ti sente sparare, attacca senza parlare. Chi ha già iniziato a parlarti non smette quando si spara: grida e risponde mentre combatte, e se gli offri qualcosa (per esempio lo zaino) può decidere di cessare il fuoco con tutto il suo gruppo. Chi decide di sparare di solito prima ti urla una minaccia. Chi ti vede da lontano spesso aspetta fino a un minuto e mezzo, e ti parla o ti minaccia quando sei più vicino. Vale anche se vede prima un tuo compagno. Quanto sono aggressivi si sceglie dal pannello o dal menu in raid (F8): più è alto, più spesso sparano prima di parlare e senza avvertirti; a 100 lo fanno tutti.
- **L'arma abbassata:** conta dove punta davvero la canna, non dove guardi. Se è verso terra o da un'altra parte, per loro è abbassata.
- **Il tuo equipaggiamento:** chi ti vede giudica arma, corazza, elmo, zaino e ferite, ma solo quello che può vedere da dove si trova; quanti colpi hai non lo sa. Chi è ben armato fa più paura, chi è messo male ne fa meno.
- **"Lo zaino resta qui":** se ti credono debole, per lasciarti andare possono volere lo zaino o l'arma che porti sulla schiena. Hai circa mezzo minuto per lasciarlo a terra, o per convincerli a voce. Se te lo riprendi davanti a loro, la tregua finisce.
- **I gesti del gioco:** entro 40 metri, da chi ti vede in faccia. Il saluto aiuta la tregua e di solito viene ricambiato. Il dito medio può far ridere, far arrabbiare o far sparare, secondo il carattere. Con l'arma puntata "fermo" chiede la resa, senza chiede una tregua. Per i compagni "vieni", "fermo" e "là" sono ordini. Si spengono da F12.
- **Lo stallo:** quando siete entrambi al riparo e nessuno spara, uno scav o un PMC può gridarti di non sparare. Puoi farlo anche tu, col tasto voce.
  Il suo gruppo si ferma e parlate, per qualche battuta e al massimo un minuto e mezzo. Se non vi accordate, te lo dice e si ricomincia.
- **Dopo l'accordo** ognuno va per la sua strada.
- **I regali:** se glielo chiedi, o in segno di pace, possono lasciarti a terra un oggetto vero, preso da tasche, rig o zaino. Non le cose di gran valore, a meno che non rischino la vita.
- **La fiducia:** se spari durante la trattativa o dopo una tregua, quel gruppo non tratta più con te fino alla fine del raid.
- **I bluff:** raramente la pace è finta. Dipende dal carattere, e lo scopri uscendo allo scoperto vicino a loro.
- **I compagni:** una testa calda (`hotHeaded` da 50 in su) discute con te via radio e insulta gli altri nella propria lingua, rendendo l'accordo più difficile.
  "Zitto" o "lasciami parlare" lo ferma, ma se è troppo caldo ci mette un po'. Uno calmo può sostenerti.

I sottotitoli mostrano nella tua lingua quello che dicono i personaggi. Si spengono dal pannello. Per le frasi di combattimento esistono in italiano
e inglese: con le altre lingue si vede l'inglese.

Se hai scaricato le voci, lo scav risponde ad alta voce e muove la bocca, quando non ha il viso coperto. I movimenti
vengono da una testa di prova che è già nei file del gioco: la mod li legge dal tuo PC, non li distribuisce.

### Segnali e menu in raid

- **Riquadro in basso:** quando tieni premuto un tasto mostra quale canale è aperto e il livello del microfono, poi cosa ha capito e chi risponde.
  Se qualcosa non va dice cosa: nessuno in ascolto, microfono muto, server spento, chiave dell'AI mancante. La radio fa un click all'inizio e alla fine.
- **All'avvio** un messaggio conferma che Pobratym è attivo. Se non compare, il plugin non è partito.
- **Menu (F8):** compagni con salute, distanza e cosa stanno facendo, ordini con un click (a tutti o a uno solo), voci, sottotitoli, volume e
  spegnimento. Il gioco non si ferma. Si chiude con lo stesso tasto o con Esc, e da solo dopo un ordine.

- **Protezioni, nel pannello:** una pagina per comporre in 3D caschi e giubbotti. Sul casco monti visiera, mandibola, cuffie e visori, anche di altre mod, lo salvi e lo dai a te o a un compagno. Nel giubbotto metti e togli le piastre, guardi attraverso e sistemi le tasche: il contenuto è steso davanti, perché i caricatori che si vedono sul giubbotto fanno parte del modello del gioco. "I tuoi, veri" mostra quelli che hai addosso o nello stash con la loro usura, e li ripara ai prezzi dei trader.
- **Copia l'arma che hai in mano (F9, o il pulsante nel menu F8):** salva nell'Armeria del pannello la configurazione dell'arma che impugni, pezzo per pezzo, anche se l'hai trovata in raid o viene da un'altra mod. Funziona anche nel rifugio. Copia la ricetta, non l'oggetto: munizioni e usura restano fuori. Se ne hai già una identica te lo dice e non ne crea un'altra. Dal pannello la rinomini, la cambi o la dai a te o a un compagno.
- **Mappa (M, o il pulsante nel menu F8):** grande per guardarsi attorno, con la rotella per ingrandire e il trascinamento per spostarsi; premendo
  ancora diventa piccola in un angolo e ti segue mentre cammini; la terza volta si chiude. Il nord è in alto. Mostra dove sei e dove guardi, i compagni,
  le uscite del tuo raid (verdi se aperte, color sabbia se hanno una condizione, scritta nell'elenco), i passaggi ad altre mappe e i mercanti che sono
  fisicamente in quella mappa. Le uscite segrete compaiono solo dopo averle trovate, i nemici mai. Al chiuso mostra il piano in cui sei.
  La mod non contiene disegni: la prima volta che entri in un luogo lo misura con le collisioni del gioco, poi lo conserva in `BepInEx/cache/Pobratym/mappe`.
- **"Abbassa l'arma" (U):** se qualcuno farebbe pace ma vuole prima vedere l'arma giù, il riquadro dice cosa fare e quanto tempo resta.
  Conta anche non mirare e guardare chiaramente altrove, o non avere un'arma in mano. Prima di sparare avvisa un'ultima volta.
- **Tempi delle risposte:** a ogni risposta il plugin scrive nel log i secondi di ogni passaggio (riga "Seconds after the key").

Tasti e lingua si cambiano dal pannello. Voce, labiale, microfono sempre attivo, disponibilità degli scav e loro richieste di trattare si cambiano in gioco con F12.

## Compagni di team

I compagni attivi entrano in raid accanto a te e combattono dalla tua parte, quando giochi col tuo PMC. Nei raid da scav c'è un'altra squadra, qui sotto.
All'inizio la squadra ha tre compagni e tutti e tre entrano in raid; se ne possono portare fino a quattro.

Ognuno ha un'origine: ucraini e americani portano la divisa USEC, i russi quella BEAR. In raid stanno comunque tutti con te.

Ogni compagno ha una scheda personale (`dossier` in `team.json`): famiglia, servizio, fedina penale, carattere e foto, da mettere nella
cartella `foto/`. Si può riscrivere, e l'AI la usa per decidere come parla e reagisce. Le persone della squadra iniziale sono inventate.

Da scav ti accompagna una squadra diversa (`scavs` in `team.json`): Kapral, ex militare; Zek, ex carcerato; Batya, che combatte per la famiglia;
Dok, medico radiato. Sono tutti e quattro attivi, con roba povera che si può cambiare. Lasciano stare gli altri scav finché nessuno attacca te o uno di loro.

- **Missioni:** i compagni conoscono quelle che hai accettato dai trader, con obiettivi e progressi del momento. Chiedi "cosa dobbiamo fare?", "dov'è l'obiettivo?" o "cosa ci manca?": partono da ciò che si può fare su questa mappa. Le parole sono quelle del gioco; i passi che il gioco tiene nascosti non li dicono. Uno di loro la ricorda a inizio raid e dice due parole quando completi un obiettivo, mai in combattimento o mentre qualcuno parla.
- **Medico:** "curami", o la frase del gioco "mi serve un medikit". Chi è medico (`medic`: Dok e Bereza) viene da te e ti cura in pochi secondi, finché ha medicinali.
- **Radio:** tieni premuto il tasto **radio** (K) e di' "seguimi", "fermo qui" o "vai là" (il punto che stai guardando). Col nome davanti, "Vuk, aspetta", vale solo per lui.
- **Ordini dal menu del gioco:** "seguimi", "raggruppiamoci", "coprimi", "mantieni la posizione", "fermo", "avanti", "al riparo".
- Ti sentono solo i compagni, a qualsiasi distanza, e rispondono via radio. Con il tasto voce ti sentono solo se sono vicini.
- Se non è un ordine, rispondono con l'AI e con la loro voce.
- **"Venite da me"**, "tornate", "vieni qui": arrivano fino a te. Finché sono lontani lo dicono ("Arrivo, sono a 60 metri"). Chi resta incastrato cerca un'altra strada, dopo 6 secondi viene rimesso sul punto percorribile più vicino e dopo 12 ricompare alle tue spalle. Se lo stai guardando aspetta, ma dopo 21 secondi ricompare comunque. Richiamarlo non fa ripartire il conto. Quando entri in un'uscita, chi è indietro viene chiamato da solo.
- **"Copritemi"**, "guardami le spalle": si mettono intorno a te, ognuno con un lato diverso da guardare, prima le porte e i passaggi. Restano finché non ti sposti di 8 metri o dai un altro ordine.
- **Formazioni:** "in colonna", "in linea", "a cuneo", oppure "rompete la formazione". Vale finché non la cambi, e dove non c'è spazio diventa una colonna. "Tornate in formazione" richiama tutti, anche da un altro piano o da un posto da tenere; se non ne hai scelta una, è il cuneo.
- **"Ripulite la stanza"** guardando la porta: si mettono ai lati, la aprono, uno entra da una parte e uno dall'altra, gli altri restano sulla porta a guardare dietro. "Libera!" lo dicono solo se hanno guardato ogni punto della stanza; se no lo ammettono. Se dentro c'è qualcuno a cui non possono sparare te lo dicono e lo tengono d'occhio. Con **"alla porta"** si preparano e aspettano il tuo **"entrate"**. Se è chiusa a chiave aspettano che la apra tu.
- **"Copri dietro":** l'ultimo cammina guardando alle spalle. **"Attraversate"**, guardando dove andare: uno copre l'apertura e gli altri passano uno alla volta. **"Coprite le scale":** uno tiene la rampa, gli altri salgono, poi vai tu. Stanno anche nel menu F8, pagina CQB.
- **Scale e piani:** se scendi o sali, ti seguono subito fin dove sei, anche se in linea d'aria sono vicini.
- **Uscita:** chi è entro 50 metri da te in pianta esce con te, anche se è su un altro piano. Alla fine leggi in quanti siete usciti, chi è rimasto indietro e chi è caduto.
- **"Non sparare" con la voce (J):** lo dici al possibile nemico. I compagni che ti sentono non sparano per primi a lui e al suo gruppo, ma se spara lui, o se spari tu, sparano subito anche loro. Vale per quell'incontro.
- **Regole d'ingaggio:** "non sparate" via radio, o detto a loro ("ragazzi, non sparate"), vale per tutto il raid: rispondono solo a chi spara a te o a loro. "Sparate" e "fuoco" lo sospendono per quello scontro, "fuoco libero" lo toglie. "Contatto" è una segnalazione e non cambia gli ordini. Chi sta trattando o è in tregua non viene mai colpito; chi si è arreso può esserlo solo dal compagno dal grilletto facile.
- **Intimano la resa da soli:** un compagno che vede un nemico entro 30 metri può gridargli di arrendersi, senza aspettare te. Finché non risponde nessuno spara. Se si arrende butta le armi, se rifiuta si combatte. I prudenti lo fanno quasi sempre, le teste calde preferiscono sparare; con "non sparate" lo fanno più spesso, e non sparano per primi. Non lo fanno se hai detto "zitti", mentre parli o tratti, con i cecchini e con i boss. Si spegne da F12 ("Intimano la resa da soli").
- **Grilletto facile:** un compagno molto testa calda (`hotHeaded` da 60 in su) a volte spara anche dopo "non sparate", o a chi si è già arreso. Gli altri lo sgridano e lui trova una scusa. A 70 succede a circa un prigioniero su sei, al massimo una volta ogni 4 minuti. Se il nemico risponde al fuoco comincia uno scontro vero, e gli amici armati di un prigioniero colpito riprendono a combattere. Ripetere "non sparate" lo ferma subito. Si spegne da F12 ("Grilletto facile").
- **RAI, reazione automatica istantanea:** quando sparano alla squadra rispondono subito, senza ordini. Poi due tengono impegnato il nemico e uno lo aggira, e lo dice ("Giro a destra, copritemi!"). Chi ha una granata la lancia dopo averlo gridato, mai con uno dei vostri o un estraneo vicino. A voce o dal menu: "reazione immediata" (si capisce meglio di "RAI", troppo corto), "tirate una granata", "aggirate", "copri a destra", "copri a sinistra".
- **Nemico abbattuto:** chi lo stende lo annuncia ("Uno a terra!"). Se lo abbatti tu, lo conferma un compagno che l'ha visto cadere. Parla uno solo, più caduti insieme stanno in una frase, e chi è lontano usa la radio. Dopo qualche secondo senza altri nemici noti uno dice "Area libera, per ora": vale per quello che hanno visto loro. Stanno zitti se hai detto "zitti", mentre parli o tratti.
- **Granate:** gridano e scappano, qualunque ordine abbiano, poi tornano a quello che facevano.
- **Contro i boss:** quando un boss o le sue guardie vi sparano, tutti attaccano al massimo, qualunque carattere abbiano: fuoco pieno, aggiramenti e granate una dopo l'altra, finché ne hanno. Restano la tregua, la distanza di sicurezza e la regola di non colpire te o un compagno.
- **Salute:** i compagni resistono quanto un boss tipico del gioco (960 punti in tutto, contro i circa 440 di un PMC). Dipende dal livello di difficoltà.
- Rispettano la tregua che fai con gli scav.
- In combattimento decide il cervello del gioco, o SAIN se è installato. ORBIT li lascia stare.
- "Al riparo" o "copriti": vanno dietro il riparo libero più vicino e ci restano. 
- **Prima gli ordini:** finché un compagno ne esegue uno, il cervello del gioco aspetta e non lo porta di pattuglia o a frugare un corpo. In uno scontro decide il gioco, ma non oltre 20, 35 o 60 metri da te secondo il carattere: più lontano di così lascia perdere e torna, a meno che gli stiano sparando. Un ordine dato in mezzo a uno scontro vale per 12 secondi. Granate, gas e BTR vengono sempre prima.
- **"Aiutami", "mi stanno sparando":** vengono da te e combattono, anche se avevi detto di non sparare.
- Quando ti seguono, ognuno ha il suo posto dietro di te.
- **Ruoli:** tu sei sempre il team leader e gli altri si dispongono intorno a te. Il ruolo (`style` in `team.json`) non cambia mai a chi si può sparare: "non sparate" e le regole di ingaggio valgono per tutti.
  - **Assaltatore** (`Assault`): ti sta vicino, ai lati. Entra per primo nelle stanze ed è il primo scelto per aggirare il nemico.
  - **Cecchino** (`Marksman`): resta più indietro e chiude la formazione. Quando ti fermi cerca un punto con la vista libera, entro 22 metri e da cui ti vede, e sorveglia da lì. Aggira solo se glielo chiedi, e su chi è nascosto spara colpi singoli.
  - **Mitragliere** (`Support`): tiene giù la testa a chi vi attacca, con raffiche lunghe, anche quando nessuno aggira. Se sorvegliate un posto chiuso prende il lato da cui si può entrare.
  - Si possono chiamare per ruolo: "mitragliere, coprimi", "cecchino, guarda la strada", "assaltatore, vai avanti".
  - Ogni ruolo ha la sua arma di partenza: AK-74M o M4A1, SV-98 o G28 con ottica, PKM o M60. Un'arma scelta o composta da te non viene mai sostituita senza chiedere.
- **Comportamento di ciascuno** (`tactics` in `team.json`): `distance` è la distanza da te in metri (da 3 a 40), `chase` fin dove insegue (da 10 a 150). Se mancano, contano ruolo e carattere. `fire` dice quando spara: `Free` a ogni nemico, `WhenAttacked` solo se sparano alla squadra o spari tu, `OnOrder` solo dopo "fuoco". Chi viene colpito si difende sempre. `initiative` dice cosa fa quando stai fermo: `Low` resta al suo posto, `Medium` cerca un riparo vicino, `High` si allarga di più e cambia riparo ogni tanto.
- **Tengono d'occhio te:** a scontro finito, se sei alle ultime cartucce un compagno che ha almeno due caricatori adatti alla tua arma te ne porta uno e lo lascia a terra. Se sei ferito il medico viene da solo, altrimenti te lo dicono e basta. Parlano di rado: almeno 2 minuti tra un avviso e l'altro, 5 per lo stesso motivo, e mai durante una trattativa.
- **Come arrivano gli ordini:** ogni compagno ha un nostro posto nel cervello del gioco (`Team/BrainLayer.cs`), sopra il combattimento e la pattuglia e sotto la fuga da granate e mine. Se il gioco non lo accetta, o non lo segue per 5 secondi, il cervello viene messo in attesa come prima (`Team/Reins.cs`). Se il gioco si chiude male nel primo minuto, all'avvio dopo si usa solo il secondo modo.
- **[BigBrain](https://github.com/DrakiaXYZ/SPT-BigBrain)** (dalla versione 2.0.0) non serve per gli ordini, ma serve a SAIN e ad altre mod. Se c'è, passano da lui e il nostro posto non si usa.

Squadra ed equipaggiamento stanno in `SPT_Runtime/user/mods/Pobratym/team.json`, che si può cambiare anche a server spento.
Gli oggetti tra cui scegliere sono in `catalog.json`, che il server riscrive a ogni avvio con tutto ciò che ha davvero, anche dalle altre mod.
L'equipaggiamento dei compagni non consuma il tuo stash. Puoi preparare un equipaggiamento anche per te: quanto costa lo dice il livello di difficoltà. Con `player.wearOrder` il server lo mette direttamente addosso al tuo PMC
insieme a vestiti e tasca segreta: salva una copia del profilo in `backup/`, sposta nello stash ciò che era in quei posti e cambia tutto o niente.
Se nello stash non c'è spazio si ferma e lo dice. Lo fa subito a gioco chiuso, oppure quando il gioco è nel menu principale: il plugin fa ricaricare il profilo.
Se il ricaricamento non riesce, il file `BepInEx/cache/Pobratym/ricarica-in-prova` lo ricorda e da lì in poi si aspetta che il gioco sia chiuso; cancellalo per riprovare.
Gli slot speciali accanto alle tue tasche si scelgono con `player.special`, per nome (`SpecialSlot1`, `SpecialSlot2`, `SpecialSlot3`): uno che manca resta com'è, `""` lo svuota e quello che c'era va nello stash. Gli oggetti di missione e quelli che hai bloccato nel gioco non si toccano. Le tasche sono quelle vere del tuo personaggio, che in alcune edizioni sono più grandi.

Anche il tuo scav si può equipaggiare, con `playerScav`: `wearOrder` cambia quello che hai ora, `always` veste così ogni nuovo scav che il gioco crea dopo un raid. Ciò che lo scav aveva viene sostituito, perché non ha uno stash.
In alternativa, solo dove è gratis, con `player.order` arriva nei messaggi del gioco, da cui passa allo stash. L'esito è in `deliveries.json`.

Ogni oggetto può avere un posto preciso in tasche, corpetto e zaino (`contents`: contenitore, scomparto, colonna, riga). Prima si mettono quelli, poi caricatori di scorta e medicine dove resta spazio.
Le piastre di corpetti e giubbotti si scelgono con `plates`, il vestiario dei compagni con `outfit`. Gli equipaggiamenti salvati con un nome stanno in `profiles` e si possono mettere a chiunque. Ognuno dei compagni iniziali ha già un volto e dei vestiti suoi, per riconoscerlo da lontano.
Vestiario, volto e tasca segreta del tuo PMC (`player.outfit`, `player.secureContainer`, `player.secureContents`) si scrivono nel profilo: il server aspetta che il gioco sia chiuso, salva una copia in `backup/` e cambia tutto o niente. Ciò che era nella tasca segreta e non ci sta più va nello stash.
`squadProfiles` salva l'equipaggiamento di tutta la squadra con un nome.
Quando ricevi un equipaggiamento, ciò che non entra in quello che indossi arriva a parte, nello stesso messaggio.

Le armi configurate da te stanno in `builds`, sempre in `team.json`: ogni pezzo ha il suo posto, per esempio `mod_reciever/mod_barrel`.
Se a una configurazione manca un pezzo indispensabile, il compagno riceve l'arma standard. Con "copia dello stash" le armi restano come sono nello stash.

Quando la difficoltà chiede "solo dallo stash", scegli tra ciò che possiedi: l'equipaggiamento viene spostato dallo stash addosso a te,
e quello che portavi torna nello stash, a gioco chiuso. I compagni usano una copia di quello che hai nello stash, usura compresa,
e il tuo resta lì; caricatori di riserva e munizioni non vengono contati.

### Difficoltà

Si sceglie nella pagina Difficoltà del pannello, e resta in `difficolta.json` nella cartella della mod (`level`: `Easy`, `Normal`, `Hard`, `Realistic` o `Custom`).

| | Facile | Normale | Difficile | Realistico |
|---|---|---|---|---|
| Equipaggiamento del tuo PMC che non hai nello stash | gratis | a prezzo pieno | a prezzo pieno | a prezzo pieno |
| Equipaggiamento del tuo scav | gratis | quello del gioco | quello del gioco | quello del gioco |
| Equipaggiamento dei compagni PMC che non hai nello stash | gratis | a metà prezzo | a prezzo pieno | a prezzo pieno |
| Roba presa dal corpo di un compagno | resta tua | sparisce a fine raid | sparisce | sparisce |
| Compagni in raid, al massimo | 4 | 4 | 3 | 2 |
| Salute dei compagni | da boss | da boss | a metà | da PMC |
| Mira dei compagni | alta | alta | media | media |
| Cure di ogni medico, per raid | 500 | 500 | 250 | 100 |
| Aggressività di chi incontri | 15 | 30 | 55 | 80 |
| Mappa in raid | completa | completa | senza posizioni | nessuna |
| Conto alla rovescia quando tratti | sì | no | no | no |
| Nome sopra la testa dei compagni che guardi | sì | no | no | no |
| Regole automatiche del mercatino che lavorano insieme | tutte | 6 | 3 | solo avvisi |

- Su Personalizzato il nome sopra la testa dei compagni parte acceso, anche per chi aggiorna.
- Cambiando una sola regola si passa a **Personalizzato** (`custom`), e le altre restano com'erano nel livello.
- Chi installa la mod da zero parte da Normale. Chi aggiorna resta su Personalizzato con le impostazioni che aveva: `onlyOwned` e `toughness` di `team.json` e `Aggressiveness` di `config.json` vengono letti una volta sola, poi conta `difficolta.json`.
- La salute e la mira dei nemici restano quelle del gioco a ogni livello.
- **Prezzi** (`prices`, in percento del listino del gioco, 0 = gratis): quello che è già nello stash non costa. Per il tuo personaggio si usa, per i compagni se ne fa una copia: un pezzo nello stash ne fa una sola. Il totale si vede nella pagina Squadra prima di confermare, e senza abbastanza rubli non cambia nulla. Per il tuo personaggio il prezzo non scende mai sotto quello del gioco, altrimenti si potrebbe rivendere guadagnandoci.
- Per i compagni ogni pezzo si paga una volta sola, anche se muoiono. Quello che possiedono è in `lockers.json`; ciò che indossavano prima che ci fossero i prezzi è già loro. Finché il nuovo equipaggiamento non è pagato entrano con quello di prima, e chi non ne ha mai avuto uno resta a casa.
- Vestiti e volti sono gratis a ogni livello.
- La squadra degli scav usa sempre roba sua, mai una copia del tuo stash.

I compagni si tolgono dal raid con F12, "Compagni in raid".

#### Mappe dei raid

Nella stessa pagina si sceglie quali mappe sono aperte (`maps` in `difficolta.json`). Non dipende dal livello, e cambiarla non porta a Personalizzato.

| `maps` | Cosa fa |
|---|---|
| `Open` (di serie) | si entra in tutte le mappe da subito, senza tessera del laboratorio o altri oggetti d'ingresso |
| `WithItems` | si entra in tutte, ma dove il gioco chiede un oggetto d'ingresso lo chiede ancora |
| `AsInGame` | le mappe si aprono una alla volta con la storia |

- Cambia solo ciò che il server in funzione dice al gioco su ogni mappa (`server/OpenMaps.cs`): profilo, storia e missioni non vengono toccati, e tornando a `AsInGame` resta aperto solo ciò che la storia ha già aperto.
- Il gioco rilegge le mappe quando si avvia e alla fine di ogni raid.
- Il Terminal resta chiuso: è il finale della storia. Il Labirinto, dove il gioco fa entrare solo a piedi da Shoreline, si può scegliere come le altre.

#### Chi trovi in raid

Nella stessa pagina si toglie dai raid chi non si vuole incontrare (`spawns` in `difficolta.json`, tutti `true` di serie). Non dipende dal livello, vale dal raid successivo.

| `spawns` | Chi comprende |
|---|---|
| `bosses` | i boss con le loro guardie, e i cultisti |
| `pmcs` | i BEAR e gli USEC nemici |
| `scavs` | gli scav, cecchini compresi |
| `soldiers` | raider, Rogue, Black Division e mitraglieri. Quelli che fanno da guardia a un boss seguono il boss |

- Chi è acceso segue le regole del gioco: probabilità, numeri, luoghi e tempi.
- Il plugin toglie i gruppi nel momento in cui il gioco crea il raid (`client/Pobratym.Client/Raid/Strangers.cs`), e li rimette prima del raid dopo. Il server fa lo stesso sulla copia della mappa che prepara per ogni raid (`server/RaidPopulation.cs`), ma da solo non basta. Non serve riavviare niente.
- I compagni entrano comunque, perché li porta il plugin.
- Il primo raid di un personaggio nuovo e il Terminal restano come nel gioco. Gli zombi degli eventi non dipendono da queste scelte.

## Stash

La pagina Stash del pannello mostra lo stash del PMC con le sue caselle. Si trascina, si gira (R), si uniscono le pile, si aprono casse e zaini, si elimina, si
annulla (Ctrl+Z). "Riordina" propone un ordine per categoria, spazio o valore, unisce le pile e riempie le casse adatte: si vede prima il risultato.

Nel gioco non cambia nulla fino ad "Applica al gioco", che scrive `stash.json`. Il server lo esegue a gioco chiuso, o con il gioco nel menu principale: salva una
copia del profilo, poi cambia tutto o niente. Se nel frattempo lo stash è cambiato e le modifiche non ci stanno più, rifiuta e lo dice. Non si eliminano gli oggetti
delle missioni e quelli protetti; "Proteggi" è il blocco del gioco stesso, e il riordino li lascia dove sono.

### Vendere e riparare

Con un oggetto o più scelti, la pagina mostra quanto dà ogni trader e quanto rende il mercatino tolta la commissione, con l'offerta migliore in alto; "Vendi" chiede
conferma con il riepilogo. Lo stesso per le riparazioni, con costo e durata che resta. Prezzi, livelli, commissioni e perdita di durata sono quelli del server: niente è più
conveniente che nel gioco. Il pannello li chiede con `stash-prices-asked.txt` e il server risponde in `stash-prices.json`, quindi serve il server acceso. Prima di vendere il server
rifà i conti: se il prezzo è peggiorato, o mancano i rubli, non cambia nulla. I trader pagano subito; dal mercatino i soldi arrivano nei messaggi quando l'offerta si vende.
Oggetti protetti, delle missioni e contenitori pieni non si vendono.

### Ricaricare munizioni

La pressa dell'Armeria fa le munizioni del banco da lavoro del rifugio. Il pannello chiede le ricette con `reload-asked.txt` e il server risponde in `reload-recipes.json`: materiali,
livello del banco e prezzo di ciò che manca, cioè il più basso fra i trader aperti al tuo livello e le offerte del mercatino (se lo hai sbloccato). Ciò che nessuno ti vende deve essere
nello stash. Quanto costa lo decide il livello di difficoltà (`Prices` in `difficolta.json`, in percento dei prezzi del gioco; 0 è gratis); con `ReloadNeedsBench` servono anche
il livello del banco e le ricette sbloccate nel gioco. Gli attrezzi mancanti si comprano sempre a prezzo pieno e restano tuoi, e i limiti d'acquisto dei trader sono gli stessi del gioco.
La produzione passa per lo stesso ordine dello stash: tutto o niente, dopo una copia del profilo. Gli oggetti protetti non si usano, e le munizioni fatte non contano come trovate in raid.
Se fermi la produzione a metà (`rounds` nell'ordine) ricevi le munizioni già fatte e paghi solo i materiali che hanno usato, in proporzione e arrotondati per eccesso.

## Mercatino

La pagina Mercatino compra e vende fuori dal gioco. Offerte, livelli, limiti dei trader, commissioni e numero di offerte sono quelli del server SPT: il pannello li chiede con
`market-asked.txt` e la risposta è in `market.json`, quindi serve il server acceso. Il carrello passa per lo stesso ordine dello stash (`stash.json`): a gioco chiuso o dal menu principale,
dopo una copia del profilo, tutto o niente. Il server sceglie le offerte più economiche del momento e si ferma se il prezzo è salito più del 5%, se mancano i soldi o se nello stash non c'è
posto. Gli oggetti usati, sotto il 95% delle condizioni, si comprano solo se lo chiedi. Baratti, pacchi venduti interi e Fence restano al gioco.

### Automatismi

Le regole sono in `mercato.json`: **scorta** (tienine sempre N), **affare** (compra sotto un prezzo), **missioni e nascondiglio**, **doppioni** (vendi quelli oltre i primi N) e
**equipaggiamento** (ricompra ciò che manca a un profilo). Partono spente. Il server le guarda ogni 10 minuti, mai in raid, e quello che fanno, con il motivo, resta in `mercato-storia.json`.

- Non spendono più del limite al giorno e lasciano sempre sul conto la cifra scelta. Usano solo rubli.
- Ogni acquisto o vendita sta in piedi da solo: se uno non riesce viene annullato e gli altri proseguono, e quella regola riprova dopo un'ora.
- Non vendono oggetti protetti, delle missioni o richiesti dal nascondiglio, né ciò che una regola ha comprato.
- "Prova senza comprare" scrive nello storico cosa farebbero, senza toccare il profilo. Se `mercato.json` è rovinato non lavora nessuna regola.

### Prezzi del gioco vero e rete

Con "Gioco vero" il mercatino segue i prezzi medi delle ultime 24 ore del gioco. È spento finché non lo scegli, perché va su internet: ogni ora il server legge
`https://json.tarkov.dev/regular/prices`, il servizio gratuito di [tarkov.dev](https://tarkov.dev), senza inviare niente su di te o sul tuo profilo. Gli ultimi prezzi restano in `prezzi-veri.json`
e valgono al massimo 7 giorni; senza rete si usano quelli, poi quelli di SPT. Cambiano i prezzi del server, quindi gioco, Stash e Mercatino dicono lo stesso; tornando a "SPT" si rimette tutto com'era.

## Copie del profilo

Prima di mandarti equipaggiamento o di cambiare vestiti, contenitore sicuro e stash, il server salva il profilo in `user/mods/Pobratym/backup/` (le ultime 10 copie, più le ultime 5 fatte prima degli automatismi del mercatino). La pagina **Copie del profilo** del pannello ne rimette una al suo posto: lo fa il server, a gioco chiuso.

## Le voci del gioco

Le frasi che i personaggi dicono da soli ("granata!", "ricarico!") sono silenziate e dette dalle nostre voci.
Con te ognuno parla la tua lingua, col suo accento. Da solo, coi suoi e in combattimento parla la propria: russo per scav, BEAR e boss,
inglese o ucraino per gli USEC. Il tuo personaggio parla la tua lingua (per queste frasi: italiano o inglese).

Il plugin prepara le frasi un po' alla volta mentre sei nel menu e le conserva in `BepInEx/cache/Pobratym`. Con le voci online ogni frase nuova costa: prepara solo le grida di combattimento, e ogni motore vocale ha i suoi file. Anche le frasi fisse dette al giocatore ("Alt! Chi sei?", "Ti seguo.", "Contatto a est, 25 metri!" fino a circa 100 metri, le risposte a "contatto", "granata" ed "ehi") si conservano la prima volta e poi si riusano; quelle scritte dall'AI no. In conversazione l'AI può rispondere con una delle circa 500 frasi pronte (`Talks/ReadyLines*.cs`, italiano e inglese): quanto preferirle si sceglie nella pagina "Voce degli NPC", e a fine raid il log conta le frasi riusate e quelle pagate.
Finché una frase non è pronta, o se mancano le voci, si sente quella originale. Respiri, colpi di tosse e urla di dolore restano
quelli del gioco. La sostituzione si spegne dal pannello.

## Impostazioni

Il pannello è un programma a parte: si apre dal collegamento "Pobratym", anche a server spento. Se il server è acceso, le modifiche valgono entro un paio di secondi. Si scelgono servizio AI, modello, chiave e trader attivi.
La chiave resta in `SPT_Runtime/user/mods/Pobratym/config.json`, in chiaro: non condividere quel file.

La voce viene trascritta da Whisper sul PC (predefinito, modello da 190 MB, dal pannello o dall'installer), da Groq o da Deepgram, con una chiave propria.
La lingua del giocatore è una sola impostazione (`Language`): italiano, inglese, spagnolo, francese o portoghese. Vale per AI, ascolto, voci e chat dei trader.
Le voci sono generate da un'AI sul PC (500 MB, dal pannello o dall'installer): Kokoro per gli americani, Supertonic 3 per russi e ucraini, che parlano la propria lingua oppure quella del giocatore con il loro accento. L'elenco è in `core/NpcVoice.cs`.
Al loro posto si possono scegliere voci online che recitano, ElevenLabs o Gemini, con la propria chiave. L'AI scrive il tono all'inizio della battuta, tra parentesi quadre e in inglese (`[whispering, scared] Non sparare...`); come suona ogni tipo di personaggio è in `core/VoiceCast.cs`. Se il servizio non risponde o finisce il credito, parlano le voci sul PC. Il conto del mese è nel pannello.
Quanto tempo prendono trascrizione, AI e voce è scritto nel log del server, nelle righe `[Pobratym] Tempi`.

## Spegnere tutto

L'icona vicino all'orologio dice quanta memoria usano i modelli e permette di:

- **Spegnere:** il server SPT toglie dalla memoria Whisper e le voci, e Ollama il modello che Pobratym gli ha fatto caricare. In raid tornano le voci del gioco.
- **Riaccendere:** se il gioco è aperto i modelli si ricaricano da soli in pochi secondi, altrimenti quando si apre.
- **Spegnere tutto e uscire:** si chiude anche il pannello. La mod si riaccende riaprendo Pobratym o riavviando il server SPT.

Per provare lo spegnimento senza icona: il file vuoto `spento` nella cartella della mod la tiene spenta (`core/Power.cs`).

## Pannello di controllo

`panel/` è il pannello come programma separato da SPT: `PobratymPannello.exe` apre una finestra sua (Edge o Chrome in modalità app, altrimenti il browser predefinito) e funziona anche a server spento.
Va in `SPT_Runtime/user/mods/Pobratym/pannello/` e legge e scrive `config.json` nella cartella sopra; il server acceso rilegge il file da solo.
Risponde solo su `127.0.0.1:47615`. Chiusa la finestra, resta l'icona vicino all'orologio. Usa il runtime .NET 10 che serve già a SPT.

Per provarlo senza SPT: `dotnet run --project panel -- --resta --mod <cartella con config.json>`, poi apri <http://127.0.0.1:47615>.

## Anteprima 3D

`panel/Preview/viewer.js` disegna nel pannello un'arma con i suoi pezzi o un personaggio vestito, con three.js.
I modelli e le texture li legge `models/` dalla copia del gioco che è già sul PC (`EscapeFromTarkov_Data/StreamingAssets/Windows`)
e dalle mod con un `bundles.json`: i modelli non vengono copiati né distribuiti, e non serve né il gioco né il server acceso.
In cima a `viewer.js` c'è come si usa.

Le immagini piccole degli oggetti si mettono con `<pob-icona item="id">` (`panel/Preview/icone.js`). La pagina le disegna la prima volta
che si vedono, girate come nelle icone del gioco, e il pannello le conserva nella cartella `icone` della mod. La cartella si può cancellare: si riempie di nuovo.

Non mostra le mesh compresse da Unity e le texture in formato Crunch, che finora non ho trovato negli oggetti del gioco ma che una mod può contenere.

## Struttura

- `core/`: AI, voce e impostazioni, senza dipendenze da SPT; le usano la mod e il pannello
- `models/`: legge i modelli 3D dai file del gioco e delle mod
- `server/Traders/`: chat con i trader
- `server/Api/`: rotte `POST /pobratym/npc/talk`, `/transcribe` e `/speak` (con `/talk/stream` e `/speak/stream`, che rispondono un pezzo alla volta), `GET /pobratym/npc/settings` e `/voices`, per il plugin client
- `server/Team/`: rotte `GET /pobratym/team` e `POST /client/pobratym/squad`, che crea i compagni per il raid
- `team/`: `team.json`, elenco degli oggetti e composizione dell'equipaggiamento, senza dipendenze; la usano la mod e il pannello
- `client/`: plugin per il gioco, con i suoi test
- `installer/`: file che avvia l'installazione; la procedura guidata è in `panel/Setup/`, la stessa app del pannello avviata con `--installa`
- `panel/Tray/`: icona vicino all'orologio

## Compilare

Serve il .NET 10 SDK. `./build.sh` crea lo zip in `dist/`.

Il server non richiede file del gioco. Il plugin sì: imposta `BEPINEX_DIR` con la cartella `BepInEx` di una SPT 5.0
avviata almeno una volta, altrimenti lo zip non lo contiene. Test: `dotnet test client/Pobratym.Client.Tests`,
`dotnet test tests/Pobratym.Core.Tests` e `dotnet test team/Pobratym.Team.Tests`; con `SPT_RUNTIME` sulla cartella di SPT gli ultimi provano anche tutti gli oggetti del gioco.

## Componenti di terzi

- Kokoro-82M e sherpa-onnx (Apache 2.0), Whisper.net e whisper.cpp (MIT), SDK Anthropic (MIT), AssetsTools.NET (MIT), three.js (MIT).
- Supertonic 3 (OpenRAIL-M): la licenza, con i suoi limiti d'uso, è in `licenze/` e va nello zip.
- eSpeak NG (GPL 3), dentro `sherpa-onnx-c-api.dll`: calcola la pronuncia. Chi distribuisce la mod deve rispettarne la licenza.
