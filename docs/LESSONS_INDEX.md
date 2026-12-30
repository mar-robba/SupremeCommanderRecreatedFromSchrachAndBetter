# Indice delle lezioni, per situazione

Gli errori già fatti in questo progetto, raccolti per situazione: chi sta per fare una cosa legge la sezione di quella
cosa e sa dove si è già sbagliato. Il racconto intero (errore, soluzione, commit) resta in [LESSONS.org](LESSONS.org).

**Come si usa.** Trova la tua riga nella tabella, leggi solo quelle sezioni (`command grep -n '^## ' docs/LESSONS_INDEX.md`
dà le righe), prima di scrivere codice. Una lezione che ti riguarda si apre con un pezzo del suo titolo:
`command grep -n -A20 -F 'pezzo del titolo' docs/LESSONS.org`. Non leggere LESSONS.org intero (177 KB).
**(aperto)** = il difetto c'è ancora: aggirarlo, o chiuderlo se è nel tuo modulo.

**Come si tiene.** Una lezione nuova in LESSONS.org = una riga qui, nella sezione di chi la deve leggere:
`- **Titolo esatto**: regola in una riga`. Ogni lezione sta in una sezione sola. Un test della suite della simulazione
(`tools/test/test_lessons_index.py`) è rosso se manca una riga o se un titolo non esiste.

| Stai per... | Leggi |
|---|---|
| aggiungere un campo o una cache allo stato, toccare salvataggi, replay, migrazioni | [1](#1-salvataggi-e-caricamento), [2](#2-determinismo-stato-thread) |
| scrivere un sistema della simulazione, codice parallelo, matematica | [2](#2-determinismo-stato-thread), [12](#12-prestazioni-e-misure) |
| aggiungere o cambiare unità, armi, numeri, fazioni | [3](#3-blueprint-fazioni-numeri), [13](#13-test-gate-copertura) |
| toccare movimento, percorsi, formazioni, volo, navi | [4](#4-movimento-e-formazioni), [13](#13-test-gate-copertura) |
| toccare armi, danni, visibilità | [5](#5-combattimento-e-nebbia), [8](#8-snapshot-che-cosa-il-client-non-sa) |
| cambiare come gioca l'IA | [6](#6-ia), [13](#13-test-gate-copertura) |
| toccare lobby, turni, riconnessione, salvataggi di rete | [7](#7-rete) |
| mostrare o far sentire nel client un fatto della simulazione | [8](#8-snapshot-che-cosa-il-client-non-sa) |
| disegnare: modelli, effetti, shader, animazioni | [9](#9-disegno-e-animazione), [12](#12-prestazioni-e-misure) |
| aggiungere pannelli, tasti, opzioni, flag | [10](#10-interfaccia-tasti-opzioni) |
| toccare suoni, musica, mixer | [11](#11-audio) |
| ottimizzare o misurare | [12](#12-prestazioni-e-misure) |
| scrivere o riparare un test, una chiave di copertura, una riga del gate | [13](#13-test-gate-copertura) |
| fare uno strumento o una scena di prova, confrontare immagini | [14](#14-strumenti-di-prova) |
| toccare il generatore, i file di mappa, il terreno, le mappe grandi | [15](#15-mappe-e-terreno) |
| scrivere un brief, guidare agenti, aggiornare i documenti | [16](#16-brief-agenti-documenti) |

## 1. Salvataggi e caricamento
- **Stato della simulazione salvabile**: solo campi semplici, array e liste per mondo; niente statici mutabili né lambda (regola rigida 9).
- **Una cache pigra finita nel salvataggio**: ciò che si ricostruisce alla lettura è `[NoSave]`.
- **Un indice di lavoro che finisce nei salvataggi**: tutto ciò che è legato al mondo viene salvato, salvo dichiarazione contraria; `[NoSave]` si mette quando si scrive la cache.
- **Dati che si possono ricostruire finiti nei salvataggi**: chi tocca una struttura grande e vecchia controlla che cosa salva.
- **Un campo ~[NoSave]~ legge zero dopo un caricamento**: un valore predefinito diverso da zero si legge in un getter, non in un inizializzatore.
- **Un array nuovo di ~UnitStore~ è null nei salvataggi vecchi**: ciò che prepara il costruttore non esiste dopo un caricamento; provare con un salvataggio di formato vecchio.
- **Un campo nuovo in un oggetto senza costruttore vuoto rompe i salvataggi vecchi**: nello stesso commit il valore per i salvataggi vecchi e un test che ne carica uno.
- **Il registro delle modifiche agli oggetti era null dopo un caricamento**: lo stato `[NoSave]` o pigro si prepara anche in `IAfterLoad`; il test salva, carica e confronta il tick dopo.
- **Un campo di versione aggiunto dopo il salvataggio sembra aggiornato**: un campo di versione ha sempre il suo `OnMigrated`.
- **Il nome di un tipo salvato fa parte del formato**: chi cambia la forma di un tipo salvato ne cambia il nome o alza il formato.
- **Gli indici dei blueprint sono interi sparsi in tutta la simulazione**: un campo che contiene un indice di blueprint va in `BlueprintIndexFields`, che lo rimappa per id al caricamento.
- **Dati calcolati dai blueprint salvati come stato della partita**: ciò che si ricava dai blueprint non è stato; se viene salvato, va elencato tra i dati da ricostruire.
- **Gli oggetti condivisi erano numerati in ordine di visita**: un oggetto condiviso si salva con un nome stabile, mai con un numero d'ordine.
- **Gli array vuoti ~= []~ sono lo stesso oggetto per tutti**: `[]` è un oggetto unico condiviso; nel salvataggio ha un nome a parte.
- **Nomi di campi scritti a mano e mai controllati**: ogni nome di campo scritto come testo ha un test che lo risolve.
- **Il client ripeteva la regola del caricatore sui blueprint**: una domanda, una funzione (`SaveGame.BlueprintMismatch`), per caricatore e menu.
- **Il salvataggio che dipende dal generatore**: un salvataggio contiene i dati, non la ricetta per rifarli.
- **Un punto esclamativo sui dati letti da un file**: sui dati di un file il "non può essere null" non vale mai; ogni lettura controlla e dà l'errore del formato.

## 2. Determinismo, stato, thread
- **Liste temporanee statiche condivise tra più simulazioni**: una lista per thread, `[ThreadStatic, NoSave]`, creata al primo uso.
- **Matematica della simulazione diversa da un sistema operativo all'altro**: seni, potenze e logaritmi solo da `DMath`, mai da `MathF` (la libreria del sistema cambia l'ultimo bit).
- **Un valore predefinito che vive solo nel costruttore di una struct**: un campo nuovo di una struct si sceglie in modo che zero voglia dire "come prima".
- **Stato di visualizzazione salvato ma fuori da ~StateHash~**: il giorno che una regola di gioco lo legge, entra nell'hash nello stesso commit.
- **Un controllo troppo caro per farlo sempre**: un controllo che serve solo dopo un errore (i sotto-hash di un desync) si fa dopo l'errore, non a ogni tick.

## 3. Blueprint, fazioni, numeri
- **Indici dei blueprint**: un blueprint si cerca per id o per ruolo di fazione, mai per posizione.
- **Id delle unità scritti nel codice**: ruoli di fazione, `RoleBlueprint(faction, role)`, e -1 = la fazione non ne ha (regola rigida 10).
- **L'hash di riferimento cambia quando si aggiungono file di blueprint**: aggiungere file sposta gli indici e l'hash, non la partita; si prova rigiocando senza i file nuovi. (aperto)
- **Un valore nei blueprint che nessun codice leggeva**: un campo nel JSON senza codice che lo legge sembra un'impostazione che funziona; ogni campo ha un lettore.
- **Un limite fisso che scarta i dati senza dirlo**: ogni limite fisso (`MaxWeapons` = 4) si controlla dove i dati entrano, con un errore chiaro.
- **Un moltiplicatore per tipo di bersaglio scritto in ogni arma**: un effetto della coppia arma-bersaglio va in una tabella condivisa, non in ogni arma.
- **Unità mai provate una contro l'altra**: il bilanciamento si misura con i duelli prima di tarare l'IA.
- **Uno strumento di confronto che conta male le armi**: uno strumento che dà numeri di riferimento si prova a mano su due o tre unità note (armi doppie, salve) prima di fidarsi.
- **Un modulo di soli dati rompe test che nessuno aveva elencato**: chi cambia i numeri di molte unità lancia la suite della simulazione dopo ogni gruppo, non alla fine.
- **Il satellite copiato dagli aerei**: un'unità che somiglia a una vecchia si confronta con l'originale (FA) nel comportamento prima di riusarne il codice.

## 4. Movimento e formazioni
- **Grandi unità mobili**: `Radius` ≤ 3.0 per le unità mobili (decide il costo della separazione per tutte); le grandi usano `CrushRadius`.
- **Collisioni tra navi**: separazione a capsula di scafo tra le navi di tutti gli eserciti; i sottomarini solo tra loro.
- **Le navi che si incrociano non avevano una regola**: ognuna sterza alla propria destra, l'indice più alto frena; in un canale stretto gli scafi si sovrappongono ancora. (aperto)
- **Le navi giravano per sempre attorno a una meta affollata**: "bloccato" vuol dire "non si avvicina alla meta", non "non si muove".
- **L'ingombro era controllato con due regole diverse**: "ci sta?" ha una sola funzione (`PathService.Fits`) per tutti i sistemi.
- **Un ordine verso un punto in vista diretta non chiede mai un percorso**: una scorciatoia che salta il pianificatore salta anche tutto ciò che il pianificatore sa; va elencata accanto alle regole che aggira.
- **La separazione morbida comprime la folla invece di metterla in coda**: prima di costruire un segnale su un comportamento, misurare che il comportamento si presenti davvero.
- **Lo sterzo di E5 ha tolto lo schiacciamento agli sperimentali che camminano**: una regola generale di movimento elenca le unità a cui non si applica; il corpus di replay mostra gli effetti laterali.
- **Un riquadro misto con due capi**: un gruppo ha un solo passo; ogni pezzo che si muove per conto suo va legato agli altri.
- **Una manovra non può dipendere dal bersaglio dell'arma che la manovra stessa perde**: lo stato di una manovra si lega all'ordine, mai a uno stato che un altro sistema azzera durante la manovra.
- **Ordini che nessuna unità può completare**: ogni ordine di movimento deve poter finire anche quando il punto non è raggiungibile. **(aperto)**

## 5. Combattimento e nebbia
- **Antiaerea contro aerei che girano in cerchio**: la previsione d'anticipo tiene conto della virata, non solo della linea retta.
- **Attaccare bersagli persi nella nebbia**: si va all'ultima posizione nota, poi si abbandona l'ordine.
- **Esplosioni alla morte**: un danno nato mentre si scorre la lista dei danni si mette in coda per un tick successivo.
- **Avvicinamento a 0,9 × gittata contro una difesa con gittata simile**: una regola in frazione della propria gittata si controlla contro le gittate dei bersagli.
- **Riquadri d'impatto e bocche da fuoco hanno la X opposta**: un errore di lato non si vede su una forma simmetrica; il test usa un pezzo fuori centro su ogni asse.
- **Danno ad area misurato dal centro, colpi sullo scafo lungo**: colpo e danno ad area devono usare la stessa sagoma. **(aperto)**

## 6. IA
- **Partite che non finivano mai**: una partita finisce quando muore un comandante; a fine partita l'IA spinge verso l'ultima posizione nota di quello nemico.
- **Raggruppamento dopo una sortita**: provato e annullato; è la pressione continua, a ondate sparse, che fa finire le partite.
- **Composizione dell'esercito di Hard**: una composizione che vince quasi sempre è un exploit dei numeri, non una buona scelta; si ritara dopo il bilanciamento.
- **Tarare l'IA con i numeri invece che con le decisioni**: se tre o quattro leve diverse danno lo stesso risultato, il limite è nella struttura: basta matrici.

## 7. Rete
- **La schermata di caricamento scartava un "via" arrivato in anticipo**: un messaggio arrivato prima del previsto si conserva, non si scarta.
- **Il client controllava la lobby prima di sapere dov'è la sua cartella dei salvataggi**: ciò che serve al primo messaggio si passa alla creazione della sessione, non dopo.
- **Il client mostrava "ho il salvataggio" prima di averlo detto all'host**: un test di rete che ogni tanto va in "tempo scaduto" è un difetto di ordine, finché non si dimostra il contrario.
- **Il tick di salvataggio era calcolato sul giocatore più lento**: un evento deciso dall'host va dopo tutto ciò che un peer può avere già eseguito.
- **La resa aspettava il passo successivo della simulazione**: un comando come la resa deve valere anche mentre la partita è in attesa.
- **Una partita piena rifiutava chi entrava**: chi entra in una partita piena diventa osservatore.
- **Codificatori dei turni con stato per flusso e un buffer che lasciava passare avanti le espulsioni**: lo stato nascosto in un flusso (tabelle, contatori) si scrive nel contratto dell'area, per chi entra a metà.
- **L'identità della build rifiuta i salvataggi multiplayer dopo una build di test**: ricompilare il client prima di provare un caricamento. (aperto)
- **Un collaudo di rete che misura la CPU**: un collaudo accelerato prova la correttezza; per i tempi serve il ritmo reale.

## 8. Snapshot: che cosa il client non sa
- **Relitti e giacimenti visibili nella nebbia mai esplorata**: ogni dato nuovo dello snapshot passa dal filtro della visibilità nella simulazione, non nel disegno.
- **L'istantanea dei lanci non dice che missile è partito**: se il client indovina un fatto di gioco da un effetto visivo, manca un campo nello snapshot.
- **Un evento registrato solo per metà dei casi**: un evento si registra sempre, con un campo che dice di che tipo è; si filtra dove si legge.
- **Dedurre un evento dal confronto di due fotografie**: un evento si registra dove accade; dedotto da due stati, dipende da quanto spesso si guarda.
- **La morte di un comandante nemico nella nebbia non arriva al client**: gli eventi che tutti devono conoscere vogliono un canale non filtrato dalla nebbia. (aperto)
- **La vista dei lavori delle stazioni porta solo un punto**: per disegnare un effetto servono il punto di partenza e quello di arrivo: scriverlo nel brief.
- **Tutti gli oggetti della mappa a ogni tick**: un dato che quasi non cambia si manda quando cambia.
- **La coda ordini nello snapshot è tagliata**: un limite di gioco si calcola dal conteggio vero, non dalla lista copiata per il disegno.

## 9. Disegno e animazione
- **Un tone map da film su colori tarati a schermo**: una pipeline nuova lascia uguali i pixel che non devono cambiare; si confrontano le medie prima e dopo.
- **La luce lineare solo nella composizione**: gli overlay con lo shader di default di raylib tengono la scena in sRGB; la luce lineare vera chiede prima di toglierlo. (aperto)
- **Gli overlay 3D dopo la composizione costano una copia della profondità**: ciò che usa la profondità della scena si disegna dentro il passo della scena.
- **La profondità della scena in un renderbuffer**: un framebuffer condiviso si progetta anche per chi lo leggerà dopo.
- **Funzioni OpenGL caricate solo al primo uso**: le funzioni native si caricano all'inizializzazione, non nel primo percorso che le usa.
- **Una sola pila di matrici**: un passaggio di disegno fuori dal percorso normale rimette lo stato di raylib con chiamate esplicite, non con push / pop.
- **Un limite per cella scelto con un ordine globale fa vedere le celle**: ciò che non entra in una cella si sceglie con una misura presa nella cella, non con la forza globale.
- **Due texture sullo stesso posto: le luci non arrivavano al terreno**: un posto di texture scelto a mano vuole un test sui doppioni; un effetto si guarda su ogni superficie che lo riceve.
- **Un orologio fatto di fotogrammi**: ciò che si anima si lega al tempo di gioco, non al tempo reale.
- **Un'animazione legata all'ultimo cambiamento**: un'animazione parte dal tick del suo evento, non da un "ultima modifica" che altri eventi spostano.
- **Parti mobili segnate come intervalli di vertici**: una parte si nomina quando la si costruisce, non si ricava dopo dall'ordine dei vertici.
- **Un modello pieno di dettagli che da lontano è un mattone grigio**: un modello si giudica prima alla distanza di gioco; togliere dettagli ripetuti prima di aggiungerne.
- **Una regola di aspetto unica per famiglie che si vedono da distanze diverse**: una regola "per famiglia" vuole la famiglia giusta (per il terreno: strato × bioma); lo mostra `--shotlist`.
- **Una mesh senza colori dei vertici prende il colore di un altro**: se uno shader legge un attributo, ogni mesh che gli si dà deve averlo (`MeshBuilder` lo scrive, `GenMeshCube` no).
- **Una lista svuotata a mano in più posti**: svuotare e liberare passano da un metodo solo, che elenca tutto; un test per riflessione trova il campo dimenticato.
- **Attese di Vulkan senza una fine**: ogni attesa su qualcosa di esterno ha un massimo e un significato suo quando scade.
- **Una toppa che causava il guasto che doveva coprire**: prima di aggirare "il sistema" si registra la sequenza degli stati, nostra parte compresa.
- **Un margine dell'ombra legato alla profondità della luce**: una costante si scrive nell'unità di ciò che deve coprire, non come parte di un intervallo che può cambiare.
- **Immagini JPEG che sotto Vulkan nessuno decodifica**: sotto Vulkan le immagini non le decodifica raylib: ogni formato ammesso dal contratto si prova sul motore che disegna.

## 10. Interfaccia, tasti, opzioni
- **Conflitti tra tasti rapidi**: un tasto con più usi si decide in base alla selezione (`Input/SharedHotkeys.cs`).
- **Un tasto già preso in un altro ambito**: il controllo dei conflitti deve sapere quali ambiti sono attivi insieme.
- **Pannelli delle impostazioni ad altezza fissa**: un contenitore che altri moduli riempiono prende la misura dal contenuto.
- **Un layout che non sa quali pannelli ci sono**: un pannello nuovo si guarda alla scala più grande e alla risoluzione più piccola; `UiLayoutTests` vede solo le sovrapposizioni.
- **Lo stato dell'interfaccia passa per variabili statiche**: un layout usato da due chiamanti si calcola una volta e si passa, non si legge da statici.
- **Colori fissati una volta che nessuna opzione può cambiare**: un valore che un'opzione può cambiare si legge da una sorgente unica, tenendo l'originale da cui ricalcolarlo.
- **Le opzioni copiate campo per campo perdono quelle nuove**: un'opzione nuova va aggiunta anche alla copia; nessun test se ne accorge. (aperto)
- **Ogni flag avvia una partita**: `ClientOptions.Parse` avvia una partita per ogni flag fuori da un elenco a mano; un flag nuovo va controllato lì. (aperto)
- **"Nessun esercito" non si può esprimere nel client**: l'esercito locale è un indice di array, quindi un osservatore parte dalla vista dell'esercito 0. (aperto)
- **Un potenziamento per comando: la catena vive solo nel client**: la coda dei potenziamenti non è salvata; la casa giusta è la simulazione. (aperto)
- **Un vincitore per arrotondamento**: si confronta ciò che si mostra, non il valore interno.
- **Una stima di duello che vede solo DPS e salute**: una stima mostrata al giocatore dice che cosa ignora.
- **Un tasto del giocatore uguale alla base dello schema**: un'assegnazione propria si scarta solo se è uguale alla base in ogni schema, e si prova con salva, ricarica e ritorno.

## 11. Audio
- **Un filtro che parte da zero rompe la cucitura di un suono in loop**: un suono che si ripete si tratta con operazioni senza stato.
- **Il codice del thread audio compilato dal JIT dentro la callback**: il codice in tempo reale si scalda prima di avviare il thread; si misura anche la prima chiamata.
- **Una callback senza dati utente porta a uno statico**: lo stato globale imposto da un'API nativa sta in un punto solo, scritto nel documento dell'area.
- **Il suono deve ricavare dal disegno quello che la simulazione non dice**: un dato che serve a disegno e suono sta dove entrambi lo leggono.

## 12. Prestazioni e misure
- **Picchi del tick attribuiti al garbage collector**: prima di ottimizzare si misura per fase (`BENCH_ALLOC=1`); i picchi erano del JIT, non del GC.
- **Una misura letta nel momento sbagliato**: in uno strumento che misura più cose, ogni misura si prende lontano da quelle che la sporcano.
- **Un costo che cresce col quadrato del lato**: un calcolo fatto per ogni modello si misura sul più grande e su tutti insieme.
- **Il pannello delle unità allocava memoria a ogni frame**: le allocazioni si misurano anche con una selezione grande (`--select "everything@500"`).
- **Una chiamata nativa per unità non regge 500 unità**: ciò che si disegna per unità si misura con 500 selezionate; un lotto solo, non una chiamata nativa per unità.
- **Un registro per vittima che alloca a ogni colpo**: lo stato per unità che cresce in partita sta in un pool unico dal primo disegno; lo trova `perf.py`, non i test.
- **Il lavoro pesante sul filo sbagliato**: ciò che si può fare in anticipo va su un thread a parte; una cache si controlla da tutti i percorsi che la potrebbero usare.
- **Lo strumento che misura finisce dentro la misura**: unendo cattura e misura si guarda quale sta dentro l'altra; un "fotogramma peggiore" sempre nello stesso punto è lo strumento.
- **Misure prese di fila su un portatile che si scalda**: fresco si confronta con fresco, una pausa prima di ogni giro, gli orologi accanto al numero.
- **Lo strumento che stampa dentro il fotogramma che misura**: un massimo uguale in scene diverse è lo strumento, non il gioco.

## 13. Test, gate, copertura
- **Un controllo che prova la versione di prima**: se un errore corretto "torna", guardare prima quale eseguibile ha girato e quando è stato compilato.
- **Uno stallo attribuito alla causa sbagliata**: su un test rosso, togliere la causa sospettata e rimisurare prima di proporre una scelta.
- **I test dell'IA a seme fisso cambiano esito a ogni modifica del movimento**: un test su un solo seme misura la fortuna di quella partita; servono soglie su più semi.
- **Un test a cronometro nel collaudo che corre in parallelo**: un collaudo condiviso misura la correttezza; un tempo assoluto sotto carico misura il carico.
- **Un'attesa "entro il tick T" che passa prima che la cosa esista**: un'asserzione di assenza ("morto", "nessuno") prova prima che la cosa è esistita.
- **Un test che dà per libera una risorsa condivisa**: un tasto libero si sceglie dalla tabella dei tasti; uno strumento chiama un altro dalla sua riga di comando.
- **Il caso zero**: una struttura che cresce "quando serve" si prova anche vuota; il fuzz trova i casi che l'IA non tocca.
- **Tre liste parallele per una cosa sola**: una sola lista è la fonte, le altre si ricavano o si controllano all'avvio (un comando nuovo: anche i pesi del fuzz).
- **La prova legge l'albero vivo**: mentre un gate gira su un albero, nessuno scrive in quell'albero.
- **L'ordine dei lavori in parallelo**: si avvia per primo il lavoro che ne sblocca di più.
- **Shard di test pesati contando i test, non misurandoli**: un bilanciamento si fa sui tempi misurati, tenuti dove il gate li rilegge.
- **Contare un ordine per comando e per unità**: un contatore dice per che cosa conta (comando, unità, evento).
- **Il contatore nel punto sbagliato**: un contatore va nella funzione che fa il lavoro, non in uno dei chiamanti.
- **La chiave che non può accadere**: per ogni chiave richiesta controllare che esista il codice che la produce.
- **Una chiave di copertura appesa a un evento raro**: tra le richieste solo eventi che la matrice produce molte volte; uno raro va in uno scenario.
- **Una chiave di copertura che dipende dai numeri delle unità**: chi cambia i numeri guarda prima quante volte scatta ogni chiave (`--coverage`).
- **Una regola nuova cambia la partita, e un test di copertura perde il suo unico caso**: se una chiave sparisce, si confronta subito la stessa partita su main e sul ramo.
- **Una partita a seme fisso cambia e un requisito di copertura sparisce**: una chiave legata a una partita sola va coperta anche da uno scenario, prima di toglierla dai requisiti.
- **Quello che nessuna immagine dice di tasti e mouse**: prima di cambiare uno strato si scrive, sul codice vecchio, il test di ciò che la prova scelta non vede.

- **Un attributo di assembly in un file collegato**: `[assembly: CollectionBehavior(DisableTestParallelization)]` in un file compilato anche da un altro progetto ha reso seriale la suite del client per settimane (da 72db8a51) senza un test rosso; gli attributi di assembly stanno in un file non collegato (`Rts.Gpu.Tests/OneAtATime.cs`), e il parallelismo si vede dai tempi sovrapposti del trx, non dalla configurazione.
- **Un test che cambia uno stato di tutto il programma mentre altri lo leggono**: chi scrive `ShapeSwaps` o `CadCli` sta in `[Collection(ModelSwitches.Name)]`; `finally` non basta.
- **Un'uscita anticipata che salta un controllo**: azzera ciò che il controllo deve notare, in ogni ramo speciale.
- **Una rimozione silenziosa contata come morte**: una chiave di copertura si accende solo per il fatto che nomina. **(aperto)**
- **Uno strumento senza le sue librerie che "finisce bene"**: "SKIPPED" con uscita 0 non è una prova: `tools/models` si prova con il suo ambiente Python. (aperto)
- **Due commit automatici in fila e il confronto con HEAD^1**: un commit scritto da uno strumento sposta HEAD: chi conta da HEAD li salta tutti, e la prova ne usa due.
- **Il contatore grezzo delle allocazioni balla**: le allocazioni si misurano con `Allocations.Of`, non col contatore grezzo. (aperto)

## 14. Strumenti di prova
- **Lo strumento di prova con regole sue**: uno strumento che crea stato usa le stesse regole del gioco, tolta solo quella che deve togliere.
- **Un aggancio di test con una sua copia dello smistamento dei modelli**: un gancio di test chiama la funzione del gioco, non una sua copia. (aperto)
- **La prova che vive solo nei test**: una prova che deve girare dove gira il gioco va spedita con il gioco (`--verify-golden`).
- **Lo spawn del sandbox non ha una direzione**: un comando nato per un caso singolo si rilegge quando un modulo lo usa a blocchi. (aperto)
- **Una scena di prova che non si muove**: uno strumento di prova visiva dice che cosa non può mostrare.
- **Una scena di scenario ferma la simulazione**: uno scatto di scenario mostra lo stato, non gli effetti che durano un tick. (aperto)
- **Una tolleranza su tutta l'immagine non vede le unità sparite**: un controllo visivo si prova con il guasto che deve trovare prima di fissarne le soglie.
- **Le immagini del foglio delle scene dipendono dal carico della macchina**: una cattura da confrontare usa un tempo deterministico, non quello reale.
- **Uno strumento che scrive accanto alle sorgenti e cancella quello che trova**: si cancella solo ciò che si riconosce come proprio (file e hash nel rapporto); il nuovo si controlla in una cartella provvisoria e solo dopo prende il posto.
- **Un controllo geometrico che non poteva fallire**: un massimo si cerca, non si campiona; ogni controllo si vede fallire con un guasto messo apposta, anche quello appena scritto.
- **Miniature prese da una finestra tagliata dal desktop**: di un'immagine di riferimento si controlla la misura ottenuta, non quella chiesta.
- **Controlli verdi che non avevano confrontato niente**: un controllo dice quante cose ha confrontato e fallisce se sono zero.
- **Un test sulle allocazioni che misurava il silenzio**: chi ripete una misura e tiene la migliore dimostra che ogni ripetizione fa lo stesso lavoro.
- **Stesso profilo, stessa corrente, e i tempi saltano lo stesso**: accanto a un tempo stanno clock e temperatura; versioni alternate, giri con lo stesso clock.
- **Il passo della simulazione più lungo solo quando si misura senza vsync**: `--novsync` misura il fotogramma; quello che gira accanto si misura con vsync.
- **Due suite rosse con zero test falliti: la memoria era finita**: un processo di test che muore da solo si cerca prima in `journalctl` (`earlyoom`); file grossi mai in `/tmp`, che sta in memoria.
- **Strade d'errore che nessun test poteva percorrere**: chi avvolge una libreria esterna prepara subito il modo di farle dare risposte cattive.
- **Un file incluso rinominato e la compilazione restava verde**: una compilazione che salta il lavoro si prova con un file cambiato, uno aggiunto e uno tolto.
- **Lo schermo letto dopo lo scambio dei buffer**: l'immagine si legge prima di `EndDrawing`; una ripetizione a macchina scarica non prova che un risultato si ripete, servono più coppie sotto carico.
- **Un file fatto a mano non è quello dell'esportatore**: un lettore di file si prova anche con un file scritto dal programma che lo produrrà davvero.

## 15. Mappe e terreno
- **Il pacchetto di mappe non si rigenera più uguale**: riesportare le mappe cambia il loro hash e fa rifiutare salvataggi e replay fatti lì. (aperto)
- **Una scelta giusta per le mappe piccole**: un formato che cresce con l'area si misura anche alla taglia più grande promessa (4096).
- **Una funzione che nessuno chiama**: un valore che ora cambia per mappa si cerca in tutti i posti che lo leggono; una funzione senza chiamanti è un sintomo.
- **Dati del terreno in due posti**: occlusione e ombre proprie del terreno stanno ancora nei colori dei vertici: chi rifà la mesh (V14) le porta con sé. (aperto)

## 16. Brief, agenti, documenti
- **Il brief indicava una causa che nessuno aveva misurato**: in un brief si scrive la causa solo se misurata, altrimenti il sintomo.
- **Un modulo di 2.700 righe con un brief da 1.500**: uno strato di moto o un sistema nuovo conta come un modulo a sé.
- **La lettura iniziale ha riempito il contesto in 9 minuti**: l'elenco di lettura si stima in token prima del lancio; oltre ~80k il primo agente legge e scrive solo il piano.
- **Un avviso di contesto perso durante un /clear**: il controllo del tetto deve sopravvivere alle pause dell'orchestratore; un agente non si misura da solo in modo affidabile.
- **La misura di sé che si ferma dopo un /clear**: un agente si segue per id, non per file: dopo il `/clear` di chi l'ha lanciato scrive in una trascrizione nuova.
- **Un'attesa che trova sé stessa**: per un comando lungo `run_in_background` e la sua notifica; un `pgrep -f` in un ciclo trova anche sé stesso.
- **La descrizione dell'architettura si allontanava dal codice**: il documento dell'area cambia nello stesso commit del codice (regola rigida 11).
- **Una riga "Arch:" senza ragione in un commit vecchio blocca l'unione**: `arch.py review` dopo ogni commit con una riga `Arch:`, non solo alla fine.
- **I fatti scritti nei docs invecchiano senza che il controllo se ne accorga**: chi cambia un numero o una regola cerca il vecchio valore nei docs con `grep`: nessun controllo lo fa.
- **Un cambio di nomi fatto da uno script e un ramo aperto prima**: il risultato dello script sta da solo in un commit; l'ordine delle unioni si prova su un ramo vecchio.
