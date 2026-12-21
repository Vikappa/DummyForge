# DummyForge

Mod per Terraria 1.4.4.9 e tModLoader 2026.10.3.1 (ramo 1.4.4), con interfaccia italiana e inglese. Aggiunge abitanti personalizzabili, con 150 slot indipendenti per mondo e riutilizzabili tramite reset.

## Installazione

Il pacchetto compilato è `artifacts/DummyForge.tmod`. Copialo nella cartella `Mods` di tModLoader, apri il gioco e abilita DummyForge. In multiplayer il server e ogni client devono avere la stessa versione della mod. DummyForge non richiede Calamity.

## Uso

1. Fabbrica la DummyForge presso una Hellforge con 10 anime della luce, 10 anime della notte e 1 manichino. Piazzala su un piano di due blocchi e interagisci con il tasto destro.
2. Prendi un oggetto dall'inventario e clicca sullo slot appropriato. Puoi scegliere tre pezzi di armatura funzionale, tre pezzi estetici separati, tre tinte, un'arma, uno slot per le ali e tre slot per i monili decorativi (come la Cappa invernale); ogni accessorio ha una tinta dedicata e i monili sono puramente estetici, non aggiungono difesa. Tutti gli slot sono facoltativi. L'armatura aggiunge difesa e gli oggetti estetici sovrascrivono l'aspetto. Le tinte si applicano esclusivamente quando selezionate negli appositi slot. Il clic destro sullo slot rimuove la selezione. L'equipaggiamento viene copiato per poter creare più abitanti con gli stessi oggetti.
3. Premi **Crea**. Si apre l'editor nativo di creazione personaggio di Terraria, con le categorie, le acconciature disponibili, gli stili del corpo, i colori HSL, la randomizzazione e i modelli vanilla. La sezione informazioni contiene nome e dialogo personalizzato. Conferma con il pulsante di creazione.
4. La forgia cerca un'abitazione valida e libera, prima nei dintorni e poi nel resto del mondo. L'abitante compare immediatamente all'interno. Se manca una casa, il profilo resta nell'editor per consentire di riprovare.
5. Dal pulsante **Abitanti** accedi ai 150 slot. Il reset richiede un secondo clic di conferma e libera sia lo slot sia l'abitazione. In un mondo aperto puoi consultare il **Catalogo abitanti** da **Mod Configuration → DummyForge**. Chi ospita il mondo può anche eliminare gli slot da quel pannello.

Gli abitanti camminano, usano le normali case di Terraria e dialogano con il testo scelto. Se muoiono il profilo resta salvato: il sistema vanilla di spawn dei PNG cittadini può farli resuscitare in qualunque abitazione libera e valida trovano; se al momento del respawn non trova case, l'abitante resta in coda come gli altri PNG cittadino senza casa e il tentativo riprende successivamente. Se il mondo è al tetto di 200 NPC, il resuscitare è rinviato finché non si libera uno slot: l'abitante non genera spawn fantasma e ritenta alla finestra di spawn successiva. Questo meccanismo non vale alla creazione iniziale: la forgia esige subito una casa libera e, se non la trova, gestisce l'errore senza creare nulla (il profilo resta nell'editor per riprovare). Le armi assegnate permettono di difendersi da nemici vicini mediante attacchi semplici basati su danno, portata e cadenza. Le armi da distanza usano un attacco con linea di vista. Gli attacchi hanno limiti ragionevoli di danno e frequenza per la compatibilità con gli altri mod.

## Multiplayer e salvataggi

Il server conserva i profili, esegue creazione, reset, assegnazione delle case e combattimento. I client ricevono i profili completi al collegamento e dopo ogni modifica. Abbigliamento, tinte, armi, colori e personalizzazione vengono salvati nel file del mondo moddato. Ogni slot è un tipo di NPC stabile, con le proprie assegnazioni di casa e un'icona abitativa vanilla. Si applica il limite globale di 200 NPC attivi di Terraria, condiviso con i PNG vanilla, i nemici e gli NPC delle altre mod; quando il tetto è raggiunto la forgia mostra un errore esplicito che lo ricorda. I mondi salvati con le versioni che introducono ali e monili (1.0.6 e successive) contengono anche quelle chiavi: un downgrade a versioni precedenti le ignora e i dati degli accessori si perdono al salvataggio successivo. Disattivare la mod non corrompe il salvataggio del mondo: i profili restano conservati da tModLoader anche nei salvataggi fatti con la mod disattivata; mentre è disattivata gli abitanti semplicemente non esistono nel mondo (senza errori) e le tile della forgia cambiano temporaneamente aspetto, mentre riattivandola tutto torna esattamente com'era: profili, abitanti, case e tile.

In multiplayer la forgia e il reset degli slot sono riservati all'host, riconosciuto dal server tramite i permessi nativi di Terraria. Gli ospiti possono consultare il catalogo in sola lettura. Su server dedicato Terraria riconosce come host le connessioni locali alla macchina del server. In giocatore singolo la gestione è sempre disponibile.

## Compilazione

Copia i sorgenti nella cartella `ModSources/DummyForge` di tModLoader e usa **Build + Reload**. Per compilare da un'altra posizione con MSBuild, imposta la proprietà `TmlTargets` al percorso del file `tMLMod.targets` dell'installazione di tModLoader.

Per il rilascio sul Workshop di Steam consulta [RELEASE.md](RELEASE.md), con la checklist di validazione, la procedura di pubblicazione e gli aggiornamenti successivi.

La texture originale della forgia trae ispirazione dalle stazioni industriali del bioma della peste di Calamity. L'editor e i personaggi sono renderizzati con gli asset del gioco.
