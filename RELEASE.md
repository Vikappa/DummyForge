# DummyForge — pubblicazione su Steam Workshop

## Versione pronta per la verifica finale

| Voce | Valore |
| --- | --- |
| Nome pubblico e identificativo interno | DummyForge |
| Autore | Vincenzo |
| Versione | 1.3.0 |
| Terraria | 1.4.4.9 |
| tModLoader di compilazione | 2026.10.3.1, ramo stabile 1.4.4 |
| Lato | Both (client e server) |
| Dipendenze obbligatorie | Nessuna |
| Lingue | Italiano, inglese, tedesco, spagnolo, francese, portoghese brasiliano, russo e cinese semplificato |
| Pacchetto | [DummyForge.tmod](artifacts/DummyForge.tmod) |

La versione 1.3.0 aggiunge il Maestro dello shimmer, un quinto lavoro facoltativo: il suo pulsante nella scheda Lavoro completa la griglia dei lavori in una terza riga e, parlando con l'abitante, si apre un menu di ispezione dello shimmer in stile menu ricette della Guida che rivela ciò che un oggetto diventerebbe gettato nello shimmer — trasformazioni, fortuna dalle monete, creature liberate o restituzioni del decrafting — con i comandi dello slot della guida vanilla. La versione 1.2.0 aggiunge la gestione del bestiario e i lavori degli NPC creati. Il bestiario di ogni abitante mostra il nome reale, il ritratto con il burattino in marcia nella scena del bioma preferito, una descrizione flavor, le resistenze ai debuff con icone e tooltip, l'etichetta del bioma e le stelle in base al rango debole-forte, tutto modificabile dalla scheda Info Bestiario. La scheda Lavoro assegna fino a un lavoro facoltativo per abitante: Guida (ispezione ricette vanilla, senza la debolezza al wall of flesh), Infermiere (cura e rimozione debuff al prezzo vanilla), Ingegnere (menu reforga al prezzo del goblin) e Mercante Ambulante (shop personale giornaliero con l'algoritmo vanilla del mercante, indipendente per abitante); ricliccando il lavoro selezionato si torna ad "Abitante" e il nome del lavoro compare in hover, mappa e bestiario. La versione 1.0.22 corregge il bestiario: le voci degli slot non usati sono nascoste, ogni voce mostra il nome reale dell'abitante e l'icona della voce è il ritratto della testa, aggiornato quando il personaggio viene modificato. I pulsanti della riga inferiore dell'editor non si sovrappongono più e i campi bioma e resistenze ai debuff diventano menu di scelta preimpostata: il bioma elenca tutti i biome del mondo (vanilla, Thorium, Calamity e altre mod), i debuff offre le resistenze vanilla di base. Rimosso il campo Casa aggiunto nella 1.0.21: gli abitanti riappaiono di nuovo nella prima casa disponibile. La versione 1.0.21 aggiungeva alla scheda Personaggio dell'editor un campo Casa: inserendo le coordinate (X, Y) di una stanza valida si assegna quella casa all'abitante; alla morte questi ora riappare nella casa assegnata invece della prima casa libera disponibile. La casa è salvata nel file del mondo e sincronizzata in multiplayer. La versione 1.0.20 aggiungeva la scheda Info Bestiario all'editor: bioma preferito, resistenze ai debuff e una descrizione del bestiario, quest'ultima usata come testo flavor della pagina del bestiario e con il bioma come etichetta in fondo alla pagina. La versione 1.0.19 aggiunge l'Anima del manichino: si crea alla Hellforge con 1 Fiordigiorno, 1 Anima della luce e 1 Anima della notte, si equipaggia su un manichino collocato e, alla chiusura del pannello di personalizzazione, lo trasforma in un abitante con il suo vestito, la pelle del giocatore, occhi e colori di base casuali e statistiche medie. Il manichino, la sua tile e tutto ciò che indossava — Anima del manichino compresa — vengono consumati dalla trasformazione senza che alcun oggetto torni disponibile: l'abitante compare esattamente al posto del manichino sacrificato, dietro un breve effetto, e poi raggiunge a piedi la casa assegnata; nella stessa versione gli abitanti creati alla forgia compaiono accanto ad essa invece di essere teletrasportati dentro la casa assegnata. La stessa versione introduce anche i dialoghi multipli: fino a sei righe per abitante, aggiunte o rimosse nell'editor con i pulsanti + e -, dette a rotazione una per conversazione; i salvataggi precedenti conservano la loro riga unica. La stessa versione aggiunge la paginazione alla pagina degli abitanti dell'inventario — quando i ritratti superano le tre colonne vengono divisi in pagine con i pulsanti < e > e l'indicatore x/y, altrimenti la schermata resta identica a vanilla — e corregge il contorno bianco in mappa delle teste degli abitanti, ora uguale a quello dei citizen vanilla. La versione 1.0.18 aggiungeva la traduzione in russo per la forgia, l'editor degli abitanti e il catalogo, accanto a italiano, inglese, tedesco, spagnolo, francese, portoghese brasiliano e cinese semplificato. La versione 1.0.17 aggiungeva le interfacce in tedesco, spagnolo, francese, portoghese brasiliano e cinese semplificato, accanto a italiano e inglese. La versione 1.0.16 spostava la modifica degli abitanti dentro il mondo: interagendo con un abitante compare nella finestra di dialogo nativa il pulsante «Modifica» (solo per l'host), che riapre lo stesso flusso di armadio e designer usato alla prima creazione — trascinamento degli oggetti, barra della forza, aspetto, nome e dialogo — e al salvataggio sovrascrive il profilo in place (stesso slot, alloggio e posizione nel catalogo). La configurazione mod torna sola con l'eliminazione degli slot. La 1.0.15 unificava gli slot estetici, aggiungeva una barra per attacco e difesa, correggeva i colori dell'anteprima nell'editor e integrava il combattimento cittadino con le armi, animazioni, proiettili ed effetti reali di Terraria; rispetto alla 1.0.13 ripristinava le prestazioni (i proiettili comuni tornano alla gestione di Terraria e la copia dei buff tra arma, abitante e proprietario privato è rimossa) e limitava la barra della forza alle etichette «debole» e «forte» ai suoi estremi. I nomi accettano fino a 64 caratteri, senza caratteri di controllo. Include il catalogo verticale degli abitanti e i ritratti personalizzati. I sorgenti sono raggiungibili dal menu Develop Mods mediante il collegamento `ModSources/DummyForge` al progetto originale.

## Materiali pronti

- [ ] Verificare che il nome autore **Vincenzo** sia quello da mostrare pubblicamente.
- [ ] Confermare di avere i diritti per pubblicare le texture, l'icona e gli altri materiali della mod.
- [x] [build.txt](build.txt) con identificativo, versione e supporto client/server.
- [x] [description.txt](description.txt) per il menu delle mod in gioco.
- [x] [description_workshop.txt](description_workshop.txt) con descrizione in inglese e italiano, formattata per Steam.
- [x] [icon.png](icon.png) (80 × 80), [icon_small.png](icon_small.png) (30 × 30) e [icon_workshop.png](icon_workshop.png) (1254 × 1254), dall'arte approvata: le icone in gioco ritagliano la scena con manichino e forgia, la card Workshop include la cornice in legno e il numero di versione.
- [x] [changelog.txt](changelog.txt) con le sole novità della 1.3.0.
- [x] Pacchetto compilato e verificato, con le risorse e le otto localizzazioni. I file dei test temporanei e i salvataggi sono esclusi.

La documentazione ufficiale descrive questi file e le proprietà di compilazione. [Guida tModLoader](https://github.com/tModLoader/tModLoader/wiki/Basic-tModLoader-Modding-Guide), [riferimento build.txt](https://github.com/tModLoader/tModLoader/wiki/build.txt).

## Checklist tecnica

### Verifiche svolte

- [x] Compilazione per tModLoader 2026.10.3.1 con zero errori. La compilazione locale della 1.0.21 ha prodotto il solito avviso ChangeMagicNumberToID in `Systems/ResidentWeapon.cs` (uno) e in `UI/NPCHousingPages.cs` (tre, stessa natura).
- [x] Pacchetto ricompilato dalla 1.0.20 con build riuscita; verificata la presenza delle nuove voci (localizzazione russa, Anima del manichino con la sua texture aggiornata all'arte più recente) nell'archivio e l'esclusione del png sorgente della root: il filtro `buildIgnore` riguarda solo il file alla radice, mentre la texture in `Content/Items` viene impacchettata. La 1.0.21 ha aggiunto il campo Casa in tutte le otto lingue (chiavi `Home` e `HomePlaceholder`), verificate in ogni file.
- [x] Assegnazione della casa: il campo Casa dell'editor salva le coordinate nel profilo (`homeX`/`homeY`), sincronizza con la rete (`ResidentProfile.Write/Read`) e il hook `PostUpdateNPCs` ripristina la casa salvata quando l'abitante risulta homeless, così alla morte riappare nella casa assegnata invece della prima libera.
- [x] Paginazione della pagina NPC dell'inventario: hook MonoMod (`MonoModHooks.Add`) su `Main.DrawNPCHousesInUI` con compatibilità di firma verificata; guardie di bound sulle teste mod; layout identico a vanilla quando tutti gli slot stanno in tre colonne.
- [x] Caricamento su server dedicato di prova e lettura di un mondo copiato con NPC, abitazioni e forgia già salvati.
- [x] Registrazione dei 150 tipi di abitante e delle rispettive icone per la gestione delle case.
- [x] Accesso dell'host, rifiuto della creazione e di entrambe le forme di reset da parte di un ospite simulato, eliminazione da parte dell'host e riutilizzo dello slot liberato.
- [x] Accettazione della Cappa invernale come monile, separazione dalle ali e conservazione di ali, tre monili e rispettive tinte nel profilo serializzato.
- [x] Verifica dei limiti della barra, salvataggio dei valori, serializzazione per la rete e indipendenza delle statistiche dagli slot estetici.
- [x] Gestione del limite globale di 200 NPC attivi e rifiuto della creazione quando il limite è raggiunto.
- [x] Verifica delle prestazioni del combattimento: zero eccezioni nel loop dei 1000 slot proiettili (0,035 ms/tick contro i 104 ms/tick della build con il difetto) e proiettili NPC ordinari lasciati a Terraria.
- [x] La barra della forza nella creazione del personaggio mostra l'indicazione localizzata «debole»/«forte» ai due estremi al posto dei valori numerici di vita, difesa e attacco.
- [x] Controllata la corrispondenza delle chiavi delle otto lingue con il file inglese (79 chiavi per lingua, incluse quelle dell'Anima del manichino e del campo Casa) e verificati i testi inclusi nel pacchetto della 1.0.21.
- [x] Scheda Info Bestiario (1.0.20): la descrizione dell'abitante appare come flavor text nella pagina del bestiario, il bioma preferito come etichetta in fondo; le chiavi del bestiario sono salvate nel file del mondo e i mondi precedenti caricano normalmente con la descrizione vuota.
- [x] Avviato un server locale con DummyForge 1.0.17, Thorium Mod 1.7.3.0, Calamity Mod 2.2.4, Calamity Mod Music 2.1, AlchemistNPC Lite 1.9.9, Npcs Live In Evils 0.1.1 e Bosses As NPCs 0.2.16. Nel test di combattimento un abitante con la Nullification Pistol ha generato tre `NullShot` e un `NullFlash`. Verificati anche la gestione dei proiettili e i relativi eventi di impatto.

I test server sono stati eseguiti su mondi temporanei. Il pacchetto di distribuzione contiene solo DummyForge. Le altre mod sono facoltative.

### Verifiche in gioco da completare

Usare un mondo di prova nuovo o una copia di un mondo esistente, con almeno due case valide e libere. Questi controlli richiedono il client grafico e, per il multiplayer, un secondo giocatore.

- [ ] Con la sola DummyForge attiva, confrontare due abitanti esposti brevemente alla lava. Assegnare **A fuoco!** a uno solo e controllare che soltanto l'altro continui a perdere vita per la bruciatura dopo il contatto. Aggiungere la stessa immunità durante la bruciatura e verificare che cessi.
- [ ] Riaprire l'editor dopo un cambio di lingua e controllare che nomi e icone corrispondano alle scelte salvate. Ripetere con host e client in lingue diverse, dopo una rinascita e dopo aver rimosso una resistenza.
- [ ] Creare la forgia alla Hellforge usando 10 Anime della luce, 10 Anime della notte e un Manichino.
- [ ] Aprire il pannello, creare un NPC senza equipaggiamento e uno con abiti estetici, armatura, ali, tre monili e tinte individuali. Controllare nomi e dialoghi nell'editor. Verificare che l'abitante compaia accanto alla forgia e raggiunga a piedi la casa assegnata, senza essere teletrasportato dentro.
- [ ] Verificare il colore originale di un completo vanilla e di un completo di altre mod senza alcuna tinta. Aggiungere una tinta e confrontare il risultato. Controllare Cappa invernale e ali nell'anteprima e nel mondo.
- [ ] Provare con Calamity, Thorium e Fancy Lighting attive, prestando attenzione a texture, shader e accessori provenienti dai loro cataloghi.
- [ ] Trascinare la barra fino ai due estremi, verificare i valori e tornare indietro dall’editor. Controllare che l’arma compaia solo in combattimento e che armature, ali e monili abbiano funzione estetica.
- [ ] Verificare i ritratti personalizzati nel menu delle abitazioni e sulla mappa; in mappa le teste degli abitanti devono avere il contorno bianco come i citizen vanilla. Creare due abitanti con capelli o copricapi diversi, poi resettare e riutilizzare uno slot.
- [ ] Salvare, uscire e rientrare per controllare nomi, dialoghi, abiti, tinte, armi, accessori e case. Aprire un secondo mondo e verificare che abbia il proprio catalogo.
- [ ] Provare il caso senza case disponibili. Scorrere il catalogo verticale nella configurazione della mod e resettare uno slot dalla relativa riga. Verificare che la casa torni disponibile.
- [ ] Modificare un abitante interagendoci nel mondo: nella finestra di dialogo compare «Modifica» (solo host); essa riapre l'armadio e l'editor; salvare sovrascrive in place. Verificare il nuovo nome e aspetto nell'insegna dell'NPC, nel catalogo e dopo il salvataggio del mondo; casa e posizione dello slot non devono cambiare. Gli ospiti non devono vedere il pulsante.
- [ ] Creare l'Anima del manichino alla Hellforge con 1 Fiordigiorno, 1 Anima della luce e 1 Anima della notte. Equipaggiarla su un manichino collocato e verificare che NON trasformi nulla finché il pannello resta aperto né se l'accessorio viene tolto; chiudere il pannello (Esc o clic destro sul manichino) e verificare che diventi un abitante con vestiti, ali e monili come copia estetica (senza l'Anima del manichino tra i monili), pelle del giocatore, occhi e colori casuali, statistiche medie e la casa libera cercata dal manichino; l'Anima del manichino e gli altri oggetti del manichino devono essere consumati del tutto senza che alcun oggetto torni nell'inventario, l'abitante deve comparire esattamente al posto della bambola con una breve animazione e poi raggiungere a piedi la casa assegnata. Allontanandosi oltre la portata il pannello deve chiudersi senza trasformare il manichino. Con una casa mancante o lo slot pieno il manichino deve restare intatto. In multiplayer solo l'host deve riuscire; l'ospite deve ricevere il rifiuto. Controllare infine l'icona in gioco dell'Anima del manichino: sfera viola con il manichino al centro, tappo dorato con gemma e catena, su fondo trasparente.
- [ ] Verificare i dialoghi multipli: nell'editor aggiungere e rimuovere righe fino al limite di sei, salvarle e riascoltarle a rotazione, una per conversazione. Caricare un mondo salvato con una versione precedente: la riga unica deve sopravvivere come primo dialogo.
- [ ] Verificare il campo Bestiary Description: inseriscilo nell'editor, salva e apri la pagina del bestiario dell'abitante dopo avergli parlato; il testo deve apparire come flavor text sotto al ritratto e il Biome come etichetta in fondo alla pagina. Caricare un mondo salvato con una versione precedente: la descrizione deve restare vuota finché non viene inserita.
- [ ] Verificare l'assegnazione della casa: nell'editor della scheda Personaggio inserire le coordinate (X, Y) di una stanza valida nel campo Casa, salvare e uccidere l'abitante; deve riappare nella casa assegnata e non in un'altra. Ripetere dopo salvataggio e riavvio del mondo, e in Host & Play per il sincronismo con il client. Caricare un mondo salvato con una versione precedente: l'abitante resta senzatetto finché non viene assegnata una casa.
- [ ] Verificare la paginazione della pagina degli abitanti dell'inventario: con abbastanza town NPC attivi da superare le tre colonne compaiono i pulsanti < e > e l'indicatore x/y in basso; con pochi abitanti la schermata deve restare identica a vanilla. Il clic sui ritratti e sull'icona Housing Query deve funzionare come prima.
- [ ] Avviare Host & Play con un amico. Controllare che l'host possa creare e resettare, mentre l'ospite vede il catalogo in sola lettura e non può utilizzare la forgia. Confrontare aspetto e dialoghi sui due client, anche dopo riconnessione.
- [ ] Controllare che la UI sia leggibile in tutte le lingue supportate (italiano, inglese, tedesco, spagnolo, francese, portoghese brasiliano, russo e cinese semplificato) e con la scala dell'interfaccia usata durante il gioco.

## Istruzioni di pubblicazione

1. Avvia tModLoader dalla libreria Steam sul ramo stabile usato per la compilazione. Nel menu Mods verifica che DummyForge 1.0.21 sia abilitata.
2. Nel menu principale apri **Workshop → Develop Mods** (Sviluppa mod). Troverai DummyForge tra i sorgenti. Il progetto è già collegato alla cartella di tModLoader, quindi puoi lavorare direttamente dal menu.
3. Se il pulsante **Publish** (Pubblica) è assente, usa **Build + Reload** sulla riga di DummyForge. Attendi che il caricamento finisca e torna a Develop Mods. Se il gioco ha aggiornato la propria versione nel frattempo, usa Build + Reload prima della pubblicazione.
4. Premi **Publish** sulla riga di DummyForge. Verifica nella schermata di pubblicazione il nome, l'anteprima e la versione. L'immagine prevista è `icon_workshop.png`. La descrizione e le note di versione vengono lette dai file del progetto.
5. Seleziona il tag **New Content** e i tag linguistici delle lingue supportate (inglese, italiano, tedesco, spagnolo, francese, portoghese brasiliano, russo e cinese semplificato). Controlla anche i tag selezionati automaticamente. Scegli la visibilità desiderata. **Friends Only** permette una prima prova condivisa con gli amici prima di rendere la pagina pubblica.
6. Leggi e accetta, se richiesto, le condizioni del Workshop e le regole specifiche di tModLoader dal tuo account Steam. Conferma la pubblicazione e attendi l'esito dell'upload. [Regole tModLoader su Steam](https://store.steampowered.com/workshopeula/1281930/).
7. Apri la [sezione Workshop di tModLoader](https://steamcommunity.com/app/1281930/workshop/), poi i tuoi contenuti pubblicati. Controlla che l'articolo DummyForge abbia descrizione, icona e tag corretti. Conserva l'URL della pagina, necessario per ritrovare lo stesso articolo negli aggiornamenti.
8. Aggiungi schermate reali di gioco del pannello della forgia, dell'editor e di un villaggio con abitanti. Conclusi i test con gli amici, imposta la visibilità **Public** dalla pagina del Workshop quando vuoi rendere disponibile la mod a tutti.

### Controllo dopo l'upload

- [ ] Pubblicazione riuscita dal proprio account Steam e nome interno accettato dal Workshop.
- [ ] Pagina leggibile con icona, descrizione, versione, changelog e tag corretti.
- [ ] Sottoscrizione da un altro account o da un'installazione di prova funzionante. Controllare la versione scaricata dal Workshop, senza affidarsi alla copia locale di sviluppo.
- [ ] Prova Host & Play con la stessa versione scaricata da entrambi i giocatori.
- [ ] Screenshot aggiunti e visibilità pubblica impostata quando desiderato.
- [ ] Abilitati gli eventuali contatti per segnalazioni e salvato il link del Workshop.

## Aggiornamenti successivi

1. Modifica i sorgenti nel progetto mantenendo il nome interno DummyForge, così gli abitanti già salvati conservano l'associazione con la mod.
2. Incrementa `version` in `build.txt` (per esempio da 1.0.13 a 1.0.14) e aggiorna `changelog.txt` con le novità effettive.
3. Ripeti le verifiche di compilazione, caricamento e compatibilità dei salvataggi. Conserva una copia del pacchetto precedente e dei mondi di test.
4. Da Develop Mods usa **Build + Reload**, quindi **Publish** con lo stesso account proprietario. Verifica che la pubblicazione aggiorni l'articolo Workshop esistente.
5. Attendi che l'aggiornamento sia disponibile per gli iscritti e verifica il numero di versione su client e server.

## Se la pubblicazione non riesce

Se DummyForge non compare in Develop Mods, usa **Open Sources** e verifica il collegamento `ModSources/DummyForge`. Se non appare Publish, controlla che la mod sia abilitata, caricata e compilata con la versione stabile in uso. Per errori di upload usa l'account Steam proprietario e verifica l'accettazione delle condizioni del Workshop. Annota l'errore esatto e consulta `tModLoader-Logs/client.log` nella cartella di installazione del gioco.
