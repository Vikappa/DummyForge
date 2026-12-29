# DummyForge

![DummyForge](icon_workshop.png)

Mod per Terraria 1.4.4.9 e tModLoader 2026.10.3.1 (ramo 1.4.4), con interfaccia in italiano, inglese, tedesco, spagnolo, francese, portoghese brasiliano, russo e cinese semplificato. Aggiunge abitanti personalizzabili, con 150 slot indipendenti per mondo e riutilizzabili tramite reset.

## Installazione

Il pacchetto compilato è `artifacts/DummyForge.tmod`. Copialo nella cartella `Mods` di tModLoader, apri il gioco e abilita DummyForge. In multiplayer il server e ogni client devono avere la stessa versione della mod. DummyForge non richiede Calamity.

## Uso

1. Fabbrica la DummyForge presso una Hellforge con 10 anime della luce, 10 anime della notte e 1 manichino. Piazzala su un piano di due blocchi e interagisci con il tasto destro.
2. Clicca su uno slot con un oggetto dell’inventario per copiarlo. Testa, torso e gambe accettano armature e abiti cosmetici. Ali e tre monili hanno slot dedicati. Ciascun pezzo ha una tinta facoltativa. Il clic destro rimuove la selezione. Tutti gli oggetti sono facoltativi.
3. Regola **Statistiche base**. La barra imposta insieme attacco (8–50) e difesa (15–27). La vita base è 250. Un nuovo abitante parte da 20 di attacco e 18 di difesa. L’arma abilita il combattimento e determina animazione, cadenza, proiettili ed effetti. Il vestiario è puramente estetico.
4. Premi **Crea**. Si apre l'editor nativo di creazione personaggio di Terraria, con le categorie, le acconciature disponibili, gli stili del corpo, i colori HSL, la randomizzazione e i modelli vanilla. La sezione informazioni contiene il nome, fino a sei dialoghi personalizzati (il pulsante «+» aggiunge un'altra finestra di dialogo e «-» la rimuove) e la scheda **Info Bestiario** con bioma preferito e resistenze ai debuff scelti da menu preimpostati. Conferma con il pulsante di creazione.
5. La forgia cerca un'abitazione valida e libera, prima nei dintorni e poi nel resto del mondo. L'abitante non viene teletrasportato dentro: compare vicino alla forgia e da lì raggiunge a piedi la casa assegnata, come qualunque cittadino. Se manca una casa, il profilo resta nell'editor per consentire di riprovare.
6. Dal pulsante **Abitanti** accedi ai 150 slot. Il reset richiede un secondo clic di conferma e libera sia lo slot sia l'abitazione. In un mondo aperto puoi consultare il **Catalogo abitanti** da **Mod Configuration → DummyForge**. Chi ospita il mondo può anche eliminare gli slot da quel pannello.
7. In alternativa puoi creare l'**Anima del manichino** alla Hellforge con 1 Fiordigiorno, 1 Anima della luce e 1 Anima della notte. Equipaggiala su un manichino collocato e chiudi il pannello di personalizzazione: il manichino prende vita come abitante con i vestiti, le ali e i monili che portava (tranne l'Anima del manichino), la stessa pelle del giocatore, occhi e colori di base casuali e statistiche medie. Il manichino, la sua tile e tutto ciò che indossava — Anima del manichino compresa — vengono consumati dalla trasformazione e non tornano disponibili come oggetti: l'abitante ne indossa una copia puramente estetica e compare esattamente al posto del manichino sacrificato, in una breve animazione. Anche in questo caso serve una casa libera, cercata a partire dal manichino, ma l'abitante non viene teletrasportato dentro: vi raggiunge a piedi come qualunque cittadino.

Gli estremi dell’attacco corrispondono ai colpi dell’Infermiera e del Pirata a distanza ravvicinata. La scala di difesa va dalla difesa normale della Guida al valore che raggiunge con i due manuali di combattimento. I bonus del mondo e gli effetti delle armi possono modificare i valori in combattimento. Si applicano le immunità dei cittadini previste dalle mod attive, inclusa Calamity.

Gli abitanti camminano, usano le normali case di Terraria e, quando li parli, dicono a rotazione una delle battute personalizzate (una per conversazione). Se muoiono il profilo resta salvato: l'abitante rinasce in qualunque abitazione libera e valida trovano; se al momento del respawn non trova case, l'abitante resta in coda come gli altri PNG cittadino senza casa e il tentativo riprende successivamente. Se il mondo è al tetto di 200 NPC, il resuscitare è rinviato finché non si libera uno slot: l'abitante non genera spawn fantasma e ritenta alla finestra di spawn successiva. Questo meccanismo non vale alla creazione iniziale: la forgia esige subito una casa libera e, se non la trova, gestisce l'errore senza creare nulla (il profilo resta nell'editor per riprovare). Gli abitanti si difendono dai nemici vicini con l’IA cittadina di Terraria. L’arma assegnata è visibile durante il combattimento, usa i suoi proiettili ed effetti reali e dispone di munizioni infinite. I buff e i debuff sono gestiti dalle API degli NPC. Le evocazioni sono associate al singolo abitante.

### Resistenze ai debuff

In **Info Bestiario → Resistenze ai debuff** puoi scegliere fino a otto voci tra undici immunità e **Respirazione subacquea**. Premi **+** e scegli la voce con l’icona di **Branchie** per permettere all’abitante di restare sott’acqua senza annegare. Se rimuovi la voce e salvi, l’abitante torna a consumare aria normalmente.

Ogni immunità blocca il debuff specifico e, al salvataggio, lo rimuove se è già attivo. Per esempio, **A fuoco!** impedisce la bruciatura successiva al contatto con la lava. Il danno diretto del contatto resta. **Ricoperto d'olio** protegge dai danni aggiuntivi dell'olio quando l'abitante brucia o subisce un'ustione da gelo.

Le scelte restano valide cambiando lingua. L'editor mostra anche le resistenze salvate nelle versioni precedenti, che puoi rimuovere o sostituire. I testi liberi che il gioco non riconosce restano nel profilo e non conferiscono immunità. Le altre mod possono già rendere gli abitanti immuni ad alcuni effetti.

## Multiplayer e salvataggi

Il server conserva i profili, esegue creazione, reset, assegnazione delle case e combattimento. I client ricevono i profili completi al collegamento e dopo ogni modifica. Statistiche, abbigliamento, tinte, armi, colori, coordinate della casa e personalizzazione vengono salvati nel file del mondo moddato. Ogni slot è un tipo di NPC stabile, con le proprie assegnazioni di casa e un'icona abitativa vanilla. Si applica il limite globale di 200 NPC attivi di Terraria, condiviso con i PNG vanilla, i nemici e gli NPC delle altre mod; quando il tetto è raggiunto la forgia mostra un errore esplicito che lo ricorda. I mondi salvati con le versioni che introducono ali e monili (1.0.6 e successive) contengono anche quelle chiavi; un downgrade a versioni precedenti ignora le chiavi sconosciute e i dati degli accessori si perdono al salvataggio successivo. Disattivare la mod non corrompe il salvataggio del mondo: i profili restano conservati da tModLoader anche nei salvataggi fatti con la mod disattivata; mentre è disattivata gli abitanti semplicemente non esistono nel mondo (senza errori) e le tile della forgia cambiano temporaneamente aspetto, mentre riattivandola tutto torna esattamente com'era: profili, abitanti, case e tile.

In multiplayer la forgia e il reset degli slot sono riservati all'host, riconosciuto dal server tramite i permessi nativi di Terraria. Gli ospiti possono consultare il catalogo in sola lettura. Su server dedicato Terraria riconosce come host le connessioni locali alla macchina del server. In giocatore singolo la gestione è sempre disponibile.

### Boss a segmenti

Terraria usa un posto NPC per ciascun segmento. Per l'Eater of Worlds e il Devourer of Gods di Calamity, quando mancano posti, DummyForge sospende temporaneamente gli abitanti necessari. I profili restano nel catalogo e le case restano assegnate. Il server aspetta 30 tick senza parti di questi boss, poi fa rientrare fino a cinque abitanti per tick. Se un altro NPC occupa un posto, l'abitante aspetta che si liberi. Un profilo eliminato nel frattempo non viene ricreato.

Con 150 abitanti e nessun altro NPC, in modalità Classica si assentano 17 abitanti per l'Eater of Worlds e 52 per il Devourer of Gods di Calamity 2.2.4. Altri NPC presenti aumentano il numero di sospensioni. Gli NPC estranei a DummyForge restano al loro posto.

## Collaudo

Esegui `dotnet run --project tests/Sim -c Release` per simulare server e client. Su Linux, `bash tests/run.sh --calamity` aggiunge i controlli in tModLoader e le evocazioni dei due boss. Vedi la [guida ai test multiplayer](tests/README.md) per prerequisiti, prove riproducibili e verifiche con client reali.

## Compilazione

Copia i sorgenti nella cartella `ModSources/DummyForge` di tModLoader e usa **Build + Reload**. Per compilare da un'altra posizione con MSBuild, imposta la proprietà `TmlTargets` al percorso del file `tMLMod.targets` dell'installazione di tModLoader.

Per il rilascio sul Workshop di Steam consulta [RELEASE.md](RELEASE.md), con la checklist di validazione, la procedura di pubblicazione e gli aggiornamenti successivi.

La texture originale della forgia trae ispirazione dalle stazioni industriali del bioma della peste di Calamity. L'editor e i personaggi sono renderizzati con gli asset del gioco.
