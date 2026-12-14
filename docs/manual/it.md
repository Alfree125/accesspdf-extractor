# Introduzione {#introduzione}

**AccessPDF Extractor** legge un database Microsoft Access (file `.mdb` o `.accdb`), ti permette di scegliere con calma quali dati estrarre e produce un **PDF protetto**, pronto da stampare o da inviare. Funziona su **Windows** e **Linux**, in italiano e in inglese.

![La finestra principale con un database di esempio aperto](finestra-principale.png)

## A cosa serve {#a-cosa-serve}

Pensa a un archivio Access che cresce nel tempo: iscrizioni, pratiche, prenotazioni, inventari, elenchi di persone. Spesso serve stamparne solo una parte (gli iscritti a un corso, le pratiche in scadenza, le righe aggiunte nell'ultima settimana) con un aspetto ordinato e senza che chi riceve il documento possa modificarlo. AccessPDF Extractor fa esattamente questo:

- apre il database **in sola lettura**: non lo modifica mai e non serve avere Access installato;
- filtra i record per categoria, con condizioni sulle date e con ricerca libera;
- unisce i valori scritti in modi diversi ma con lo stesso significato (sperimentale);
- evidenzia le righe **nuove o modificate** dopo una certa data;
- impagina un PDF con intestazione, logo, raggruppamenti e testi personalizzabili;
- protegge il PDF con cifratura AES-256 e permessi ristretti;
- ricorda le scelte nei **profili**, per rifare lo stesso elenco con un clic o in automatico.

## Novità della versione 3 {#novita-versione-3}

- Nuovo nome e programma generico, adatto a qualunque database Access.
- Funziona su Windows e su Linux; interfaccia in italiano e in inglese.
- Guida integrata (questo manuale), con risoluzione dei problemi collegata ai messaggi d'errore.
- Manuale in PDF con indice, generato dal programma stesso.

## Riservatezza {#riservatezza}

Tutto avviene sul tuo computer: nessun dato viene inviato in rete. Le uniche cose scritte fuori dal PDF sono le impostazioni, i profili che salvi e, se lo attivi, lo storico delle fotografie del database (vedi [Storico](#storico)).

> **Nota.** Lo storico contiene gli stessi dati del database, comprese le righe poi cancellate, per il numero di mesi che scegli. Tienine conto se il database contiene dati personali.

# Installazione {#installazione}

## Requisiti {#requisiti}

- **Windows** 10 o 11 a 64 bit, oppure **Linux** a 64 bit (x86-64) con un desktop grafico (GNOME, KDE, XFCE…).
- Un database Access in formato 2000–2003 (`.mdb`) oppure `.accdb` non cifrato. Il formato Access 97 non è supportato.
- Non servono Microsoft Access, driver ODBC o il runtime .NET: il programma è un file unico autosufficiente.
- Su Linux, per creare i PDF servono i font **Liberation** o **DejaVu** (sono già installati in quasi tutte le distribuzioni).

## Windows: installer {#windows-installer}

1. Scarica `AccessPDF-Extractor-Setup.msi` dalla pagina *Releases* del progetto.
2. Fai doppio clic sul file. L'installazione avviene per il tuo utente, **senza diritti di amministratore**, nella cartella `%LOCALAPPDATA%\Programs\AccessPDF Extractor`.
3. Trovi *AccessPDF Extractor* nel menu Start e sul desktop.

Per disinstallare usa *Impostazioni › App*. Le versioni successive si installano sopra la precedente.

> **Per il reparto informatico.** Per installarlo per tutti gli utenti del PC: `msiexec /i AccessPDF-Extractor-Setup.msi ALLUSERS=1 /qn`.

## Windows: versione portatile {#windows-portatile}

`AccessPDF-Extractor-win-x64.exe` è un file unico: copialo dove vuoi (anche su una chiavetta o accanto al database) e avvialo. Se accanto all'eseguibile crei una cartella `Profiles`, i profili vengono salvati lì.

## Linux {#linux}

1. Scarica `AccessPDF-Extractor-linux-x64.tar.gz` ed estrailo.
2. Esegui `./install.sh`: copia il programma in `~/.local/bin` e aggiunge la voce *AccessPDF Extractor* al menu delle applicazioni.
3. In alternativa avvia direttamente `./AccessPdfExtractor` dalla cartella estratta.

Se il PDF non si crea per mancanza di font, installa il pacchetto dei font (ad esempio `sudo apt install fonts-liberation` su Debian e Ubuntu, `sudo dnf install liberation-fonts` su Fedora).

## Primo avvio {#primo-avvio}

All'avvio il programma prova ad aprire, nell'ordine: l'ultimo database usato, i [percorsi fissi](#percorsi-fissi), un file `.mdb`/`.accdb` nella cartella del programma. Se non ne trova, scegli il database con **Sfoglia…**.

La lingua segue quella del sistema (italiano se il sistema è in italiano, altrimenti inglese); puoi cambiarla nelle [impostazioni](#impostazioni) o dal menu **? Guida › Lingua / Language**.

> **Per provare.** Nella cartella `samples` del progetto trovi due database di esempio con dati inventati: `esempio_iscrizioni.mdb` (in italiano) e `sample_members.mdb` (in inglese). Le immagini di questo manuale sono state ottenute con questi file.

# La finestra principale {#finestra-principale}

La finestra è divisa in quattro zone.

- **In alto**: il database e la tabella da leggere, il pulsante **⟳ Aggiorna**, i **percorsi fissi**, il menu **? Guida**; nella seconda riga i **profili**.
- **A sinistra**: sei schede in cui imposti cosa estrarre e come stamparlo.
- **A destra**: l'**anteprima**, che mostra in tempo reale i record che finiranno nel PDF, con i colori delle novità.
- **In basso**: la barra di stato e il pulsante **Genera PDF…**.

![La finestra principale: barra superiore, schede, anteprima e barra inferiore](finestra-principale.png)

## Le sei schede {#le-sei-schede}

1. **Categorie**: scegli i valori da includere campo per campo; unione dei valori simili.
2. **Condizioni**: asterisco, ricerca libera, condizioni su date e testi.
3. **Colonne e ordine**: colonne del PDF, ordinamento, raggruppamento.
4. **Intestazione**: titolo, note, logo, testo d'intestazione, valore preso dai dati, testi e colori personalizzati.
5. **Opzioni PDF**: orientamento, carattere, maiuscole/minuscole, protezione.
6. **Novità**: evidenziazione delle righe nuove o modificate, storico, servizio di controllo.

## L'anteprima {#anteprima}

L'anteprima mostra al massimo i primi 1.000 record, con le colonne scelte nella scheda 3 e nello stesso ordine del PDF. Sopra la tabella trovi quanti record corrispondono ai filtri, quanti gruppi ci sono e quante righe sono evidenziate. Le colonne si possono allargare trascinando il bordo dell'intestazione.

Con il **clic destro** su una o più righe puoi evidenziarle o escluderle a mano dall'evidenziazione (vedi [Evidenziazione manuale](#evidenziazione-manuale)).

## Scorciatoie {#scorciatoie}

- **F1** apre questa guida.
- **Invio** conferma le finestre di dialogo, **Esc** le chiude.
- Nell'anteprima, **Ctrl** + clic e **Maiusc** + clic selezionano più righe.

# Aprire un database {#aprire-database}

Usa **Sfoglia…** e scegli un file `.mdb` o `.accdb`. Il programma legge l'elenco delle tabelle e apre la prima (o quella usata l'ultima volta); puoi cambiarla con il menu **Tabella**.

Il database viene aperto **in sola lettura** e può restare aperto in Access mentre usi il programma. Vengono letti i dati salvati in quel momento: per vedere le modifiche fatte dopo, premi **⟳ Aggiorna**.

## Il pulsante Aggiorna {#aggiorna}

**⟳ Aggiorna** rilegge il database e l'elenco dei profili **mantenendo** filtri, colonne e opzioni. A programma aperto il database viene anche controllato ogni minuto: se qualcuno lo modifica, la barra di stato ti avvisa di premere **Aggiorna**.

## Percorsi fissi {#percorsi-fissi}

Se usi sempre gli stessi database (magari su una cartella di rete), aggiungili ai **percorsi fissi**: compariranno nel menu a tendina **Database** e basterà sceglierli.

![La finestra «Percorsi fissi» per database e profili](percorsi.png)

- **Database**: un percorso per riga. *Aggiungi file…* apre la scelta dei file; *Aggiungi il database aperto* inserisce quello in uso.
- **Profili**: file `.json` oppure cartelle che li contengono. I profili trovati compaiono nel menu **Profilo**.

Sono ammessi i percorsi di rete: `\\server\cartella\archivio.mdb` su Windows, `/mnt/nas/archivio.mdb` su Linux.

> **Per il reparto informatico.** I percorsi validi per tutti gli utenti del PC si scrivono nel file `accesspdf-paths.txt` nella cartella del programma, con le sezioni `[database]` e `[profiles]`. Le righe che iniziano con `#` sono commenti; si possono usare variabili d'ambiente come `%USERPROFILE%`.

```
[database]
\\nas\ufficio\iscrizioni.mdb

[profiles]
\\nas\ufficio\Profili
```

# Filtri per categoria {#categorie}

Nella scheda **1. Categorie** scegli un campo nell'elenco **Campi** e spunta, nell'elenco **Valori**, quelli da includere. Un campo senza valori spuntati non filtra.

![Scheda Categorie: campo «corso» con due valori spuntati](categorie.png)

- I numeri a destra dicono quanti record hanno quel valore **tenendo conto degli altri filtri**.
- Maiuscole e minuscole, spazi in più e asterisco iniziale non contano: «Centro», «centro» e «\*CENTRO» sono lo stesso valore.
- **Cerca…** filtra l'elenco dei valori; **Spunta visibili** spunta tutti quelli mostrati; **Togli spunte** azzera il campo.
- **Solo valori presenti** nasconde i valori che non compaiono nei record rimasti dopo gli altri filtri.
- **Ordina** per nome o per quantità.
- Nell'elenco dei campi, quelli con filtri attivi sono in grassetto con il numero di valori spuntati.

Filtri su campi diversi si sommano (devono valere tutti); valori spuntati nello stesso campo si alternano (basta uno).

## Valori simili (sperimentale) {#valori-simili}

Negli archivi lo stesso valore è spesso scritto in modi diversi. Con **Unisci automaticamente i valori simili** il programma li considera uguali quando differiscono solo per:

- accenti, punteggiatura e spazi;
- lettere doppie («Belavista» e «Bellavista»);
- numeri scritti in lettere, in cifre o in numeri romani («Primo Maggio» e «1 Maggio», «XXV Aprile» e «25 Aprile»);
- «San», «Santa», «S.» (in inglese «Saint» e «St.»);
- articoli e preposizioni («Scuola dell'Infanzia» e «Scuola Infanzia»).

I numeri diversi restano diversi: «Sede 12» e «Sede 13» non vengono mai uniti.

![Valori uniti: accanto al nome compare il numero di varianti riunite](valori-simili.png)

Un valore unito compare una sola volta con la scritta «(+N varianti)»; passando sopra con il mouse vedi tutte le grafie riunite. I valori uniti valgono per filtri, conteggi, condizioni «è uguale a», raggruppamenti e intestazione. Nella tabella del PDF ogni record mantiene la propria grafia originale.

## Equivalenze e proposte {#equivalenze}

Per i casi che l'unione automatica non riconosce (errori di battitura, sinonimi) apri **Equivalenze e proposte…**.

![Equivalenze scritte a mano e proposte di valori simili](equivalenze.png)

- **Equivalenze**: una regola per riga, con i valori separati da `=`. Esempio: `Via Pimo Maggio = Via 1 Maggio`. Le regole valgono in tutte le colonne.
- **Proposte**: scegli una colonna e premi **Trova valori simili**. Il programma propone i valori che differiscono per una lettera, per due lettere scambiate o per un numero scritto male («Pimo» al posto di «Primo»). Seleziona quelle giuste e premi **Aggiungi le selezionate alle equivalenze**.

> **Attenzione.** Controlla sempre le proposte: due valori davvero diversi con nomi simili (due persone, due sedi) vanno lasciati separati.

Le regole e la scelta di unire i valori simili vengono ricordate e salvate nei profili.

# Condizioni e ricerca {#condizioni}

La scheda **2. Condizioni** raccoglie i filtri che non riguardano un singolo valore.

![Scheda Condizioni con due condizioni sulle date](condizioni.png)

## Asterisco {#asterisco}

Molti archivi usano un asterisco iniziale per contrassegnare alcuni record (ad esempio «\*ROSSI»). Puoi scegliere **Tutti i record**, **Solo con \*** oppure **Solo senza \***. Nella scheda 5 puoi anche togliere l'asterisco dai valori stampati.

## Ricerca libera {#ricerca-libera}

Scrivi una o più parole: restano i record che le contengono **tutte**, in qualunque campo, senza distinguere maiuscole e minuscole.

## Condizioni sui campi {#condizioni-sui-campi}

Premi **+ Aggiungi condizione** e scegli campo, operatore e valore. Il campo può anche essere «(qualsiasi campo)». Operatori disponibili:

- **contiene**, **non contiene**, **è uguale a**, **è diverso da**, **inizia con**;
- **è vuoto**, **non è vuoto** (senza valore);
- **da** e **fino a** (anno o mese/anno), per le date.

Con **da** e **fino a** il programma legge i valori come anno (`2026`), mese e anno (`09/2026`, `9/26`), data (`30/11/2026`) o anno scolastico (`2020/21`, da settembre 2020 ad agosto 2021). I valori che non sono date, come «libera» o «non scade», vengono esclusi da queste condizioni.

Scegli se le condizioni **devono valere tutte (E)** o se **basta che ne valga una (O)**. Una condizione senza valore viene ignorata; il pulsante **×** la toglie.

# Colonne, ordinamento e gruppi {#colonne}

Nella scheda **3. Colonne e ordine** decidi come è fatta la tabella del PDF.

![Scheda Colonne e ordine: colonne, due criteri di ordinamento, raggruppamento per corso](colonne.png)

- **Colonne**: spunta quelle da stampare e cambiane l'ordine con **Sposta su** e **Sposta giù**. **Tutte** e **Nessuna** spuntano o tolgono tutto.
- **Ordinamento**: fino a tre criteri, ognuno anche **decrescente**. L'ordinamento è «naturale»: le date vengono ordinate come date e i numeri come numeri («Sede 2» prima di «Sede 10»). I valori vuoti finiscono in fondo.
- **Raggruppamento**: i record vengono divisi in gruppi con un titolo, ad esempio uno per corso o per sede; con **ogni gruppo su una nuova pagina** ogni gruppo inizia in una pagina nuova.

I nomi con cui le colonne compaiono nel PDF si cambiano dalla scheda 4 (vedi [Testi, nomi e colori](#testi-personalizzati)).

# Intestazione e testi {#intestazione}

La scheda **4. Intestazione** controlla tutto ciò che sta intorno alla tabella.

![Scheda Intestazione con logo, testo e valore preso dai dati](intestazione.png)

## Titolo e note {#titolo-note}

Il **titolo** compare in grande nella prima pagina e in piccolo in alto su ogni pagina. Le **note** sono un testo libero sotto il titolo, ad esempio per spiegare a cosa serve l'elenco.

## Logo e testo d'intestazione {#logo}

Con **Scegli logo…** puoi aggiungere un'immagine PNG o JPG (il logo della tua organizzazione) in alto a sinistra su ogni pagina; accanto compaiono le righe del **testo** d'intestazione, la prima in grassetto. Logo e testo vengono ricordati per i PDF successivi e salvati nei profili.

> **Suggerimento.** Usa un logo con sfondo trasparente e proporzioni orizzontali: viene ridotto a circa 15 mm di altezza.

## Valore preso dai dati {#valore-intestazione}

Puoi aggiungere in intestazione una riga come «Corso: Nuoto». Scegli la **colonna** e il **valore**:

- un valore preciso, scelto dall'elenco o scritto a mano;
- oppure «(valori dei record estratti)»: il programma riporta da solo i valori presenti nell'elenco (fino a sei, poi «… (+N)»).

Con **Mostra solo i valori dei record già filtrati** il menu propone solo i valori dei record che passano i filtri.

## Informazioni stampate {#informazioni-stampate}

- **Mostra le informazioni d'origine**: nome del file, tabella, totale dei record del database e nome del programma, nel testo e nelle proprietà del PDF. Togli la spunta per non farle comparire.
- **Riepilogo dei filtri e dell'ordinamento**: elenca nella prima pagina i filtri usati.

## Testi, nomi e colori {#testi-personalizzati}

**Personalizza testi, nomi delle colonne e colori…** apre una finestra con tre schede.

![I testi stampati nel PDF, tutti modificabili](testi.png)

- **Testi**: ogni scritta del PDF (etichette del riepilogo, legenda, lettere delle righe evidenziate, titoli dei gruppi, piè di pagina, «Pagina X di Y»…). Le parole tra graffe, come `{n}`, `{data}` o `{pagina}`, vengono sostituite al momento della stampa; un testo **vuoto** non viene stampato. I testi cambiati sono in grassetto.
- **Nomi delle colonne**: il nome con cui ogni colonna compare nella tabella, nei gruppi, nel riepilogo e nell'anteprima.
- **Colori**: titoli e linee, intestazione della tabella, righe alterne e colori delle novità. Scrivi il codice `#RRGGBB` o scegli dalla tavolozza.

![I colori del PDF e della tavolozza](colori.png)

**Ripristina i predefiniti di questa scheda** riporta ai valori iniziali. Testi, nomi e colori vengono ricordati e salvati nei profili.

# Opzioni PDF e protezione {#opzioni-pdf}

![Scheda Opzioni PDF](opzioni-pdf.png)

## Impaginazione {#impaginazione}

- **Orientamento**: *automatico* sceglie verticale o orizzontale in base alla larghezza delle colonne.
- **Carattere**: *automatica* sceglie la dimensione più grande che permette alle colonne di stare nella pagina.
- **Maiuscole/minuscole**: *Come nel database*, *TUTTO MAIUSCOLO*, *tutto minuscolo* oppure *Iniziali Maiuscole* («d'ANGELO» diventa «D'Angelo»). Vale per anteprima, tabella, gruppi e intestazione.
- **Numera le righe**: aggiunge la colonna con il numero di riga (si riparte da 1 in ogni gruppo).
- **Togli l'asterisco iniziale dai valori**.

## Protezione {#protezione}

Ogni PDF viene cifrato con **AES-256** usando una password di protezione casuale, mai salvata. Nei lettori PDF risultano **non consentite** la modifica, l'aggiunta di commenti, la compilazione di moduli e la riorganizzazione delle pagine. Puoi scegliere se consentire **la stampa** e **la copia del testo**.

Con una **password di apertura** il PDF non si apre senza di essa: utile se lo invii per e-mail. La password non viene mai salvata nei profili.

> **Limite da conoscere.** I permessi sono rispettati dai normali lettori PDF, ma alcuni programmi specializzati possono ignorarli. Per una prova legale che il documento non è stato alterato serve una firma digitale.

# Novità ed evidenziazione {#novita}

La scheda **6. Novità** colora nell'anteprima e nel PDF le righe **nuove** o **modificate** dopo una certa data.

![Scheda Novità: righe nuove in verde, modificate in giallo, caselle modificate in arancio](novita.png)

## Periodo e cosa evidenziare {#periodo}

- **negli ultimi N giorni**: si aggiorna da solo, comodo nei profili e nelle generazioni automatiche. Una riga aggiunta 3 giorni fa è evidenziata con «ultimi 3 giorni» o più, non con «ultimi 2».
- **dal giorno …**: una data fissa.
- **righe nuove** (verde, lettera **N** accanto al numero di riga), **righe modificate** (giallo, **M**), **caselle modificate** (arancio; nell'anteprima, passando con il mouse, vedi il valore precedente).
- **Mostra solo le righe evidenziate**: anteprima e PDF contengono solo le novità.

Nel PDF compare una legenda con i colori e i conteggi. Le lettere servono quando il PDF viene stampato in bianco e nero.

## Come vengono riconosciute {#come-riconosciute}

- **Storico (più preciso)**: il programma confronta i dati di oggi con una fotografia del database alla data scelta (vedi [Storico](#storico)). Per riconoscere una riga modificata serve una **colonna che identifichi la riga**, di norma il contatore di Access, scelto automaticamente. Senza, una riga modificata risulta come nuova.
- **Colonna con la data di inserimento (meno preciso)**: se la tabella ha un campo con la data di inserimento (ed eventualmente uno con la data di modifica), vengono evidenziate le righe con data uguale o successiva a quella scelta. Dipende da come il campo viene compilato; i valori non leggibili come data vengono contati e segnalati.

Le due modalità si possono usare insieme.

## Evidenziazione manuale {#evidenziazione-manuale}

Nell'anteprima seleziona una o più righe e fai **clic destro**:

- **Evidenzia**: la riga viene evidenziata in viola (lettera **E**) anche se non è nuova;
- **Non evidenziare**: la riga non viene evidenziata anche se è nuova o modificata;
- **Evidenziazione automatica**: torna al comportamento normale.

Le scelte valgono per quel database e quella tabella, in tutti i profili; con lo storico in comune sono condivise con gli altri utenti. **Togli tutte le scelte manuali** le cancella.

# Storico e lavoro di gruppo {#storico}

Lo storico è l'insieme delle **fotografie** del database: copie compresse delle tabelle, salvate ogni volta che il programma legge il database e lo trova cambiato. Servono per riconoscere le novità.

![Impostazioni dello storico e del servizio di controllo](storico.png)

## Impostazioni {#impostazioni-storico}

- **Conserva lo storico**: attivo di norma. Togliendo la spunta non vengono salvate altre fotografie.
- **Mesi di fotografie da conservare**: da 1 a 120 (6 di norma). Viene tenuta anche la fotografia più recente prima di quel limite, che serve come confronto.
- **Fotografa adesso**, **Apri il registro**, **Cancella lo storico di questa tabella**.

## Dove si trova {#dove-si-trova}

- **Accanto al database, in comune** (scelta predefinita): una cartella nascosta vicino al file, ad esempio `\\nas\ufficio\.iscrizioni.mdb.accesspdf\`. Contiene `config.json` (impostazioni comuni e computer collegati), `log.txt` (chi ha fatto cosa e quando) e una sottocartella per tabella con le fotografie e le scelte manuali.
- **Solo su questo computer**: nella cartella dei dati dell'utente, **cifrato** (con l'account Windows su Windows, con una chiave personale su Linux). Viene usato automaticamente anche quando la cartella del database non è scrivibile.

> **Riservatezza.** Lo storico in comune ha le stesse autorizzazioni del database: chi può leggere il database può leggere lo storico, che non è cifrato. Se serve maggiore riservatezza scegli *Solo su questo computer*.

## Più persone sullo stesso database {#lavoro-di-gruppo}

Lo storico in comune è pensato per un database su una cartella di rete (NAS) usato da più persone, anche con Windows e Linux insieme:

- ogni scrittura avviene tenendo un **file di blocco** esclusivo: gli altri computer aspettano qualche istante;
- prima di scrivere il programma rilegge lo stato più recente, poi sostituisce il file in un colpo solo;
- se un computer si spegne o perde la rete mentre scrive, dopo 30 secondi il blocco viene considerato abbandonato e liberato;
- le evidenziazioni manuali di una persona si sommano a quelle degli altri;
- lo stesso stato del database viene fotografato una sola volta, anche se lo controllano in tanti.

Nella scheda vedi quali computer hanno usato lo storico negli ultimi 15 minuti.

## Servizio di controllo {#servizio}

Con **Controlla questo database in background** si avvia un piccolo programma senza finestra (icona accanto all'orologio) che controlla il database **ogni minuto** e lo fotografa circa 45 secondi dopo l'ultima modifica, anche quando AccessPDF Extractor è chiuso. Più le fotografie sono frequenti, più è precisa la data delle novità.

- **Avvia il servizio all'accesso**: lo fa partire da solo quando entri nel computer (su Windows nella chiave *Esegui* dell'utente, su Linux con un file in `~/.config/autostart`), senza diritti di amministratore.
- **Avvia** e **Ferma**; dal menu dell'icona: *Controlla adesso*, *Apri il registro*, *Ferma il servizio*.
- Ogni persona può tenerlo attivo sul proprio computer: lavorano insieme sulla stessa cartella senza duplicare le fotografie.

> **Nota.** Non è un «servizio di sistema»: quelli girano come utente di sistema, senza accesso alle cartelle di rete dell'utente, e richiedono l'amministratore. Su un server Linux senza desktop il servizio funziona comunque, senza icona.

# Profili {#profili}

Un **profilo** è un file `.json` con tutte le scelte: tabella, colonne, filtri, condizioni, ordinamento, raggruppamento, intestazione, testi e colori, valori equivalenti, evidenziazione. Le password non vengono mai salvate.

- **Salva profilo…** salva le scelte attuali.
- Il menu **Profilo** elenca i profili della cartella dei profili e dei [percorsi fissi](#percorsi-fissi): sceglierne uno lo applica subito.
- **Apri…** apre un profilo da qualunque cartella.
- **Azzera tutto** torna alle impostazioni iniziali.

La cartella dei profili si sceglie nelle [impostazioni](#impostazioni); se non la scegli è `Documenti/AccessPDF Extractor/Profiles`, oppure la cartella `Profiles` accanto al programma se esiste (versione portatile). I profili creati con le versioni precedenti si aprono senza modifiche.

## Profili su un altro computer {#profili-portabili}

Un profilo salvato contiene anche una **copia del logo**. Se lo apri su un computer dove il file del logo non c'è (o è in una cartella non raggiungibile), il programma usa la copia, salvata una volta nella cartella dei dati di quel computer. Puoi quindi inviare un profilo per e-mail o metterlo su una cartella di rete.

## Esportare solo l'aspetto del PDF {#esporta-aspetto}

**Esporta aspetto PDF…** salva un file con il solo aspetto del PDF: intestazione, logo, testi, nomi delle colonne, colori, opzioni di impaginazione e di protezione. Non contiene tabella, colonne, filtri né titolo, quindi si può applicare a **qualsiasi database**: aprilo con **Apri…** o dal menu **Profilo** e cambia solo l'aspetto, lasciando i dati scelti.

Funziona anche senza nessun database aperto. Così puoi preparare un'intestazione comune (ad esempio con il logo dell'organizzazione) e distribuirla a chi usa database diversi.

## Profili senza database aperto {#profili-senza-database}

Puoi aprire un profilo anche quando nessun database è aperto: le opzioni del PDF si applicano subito e il resto (tabella, colonne, filtri) viene applicato al primo database che apri. Se lo salvi senza database, viene salvato solo l'aspetto del PDF.

# Impostazioni {#impostazioni}

Il pulsante **⚙ Impostazioni**, in alto a destra, apre la pagina delle impostazioni generali:

- **Lingua** del programma e dei testi predefiniti del PDF (automatica, italiano o inglese);
- **Cartella dei profili**: i profili che contiene compaiono nel menu **Profilo**; vuota = cartella predefinita;
- **Percorsi fissi di database e profili…** (vedi [Percorsi fissi](#percorsi-fissi));
- **Cartelle del programma**: dove stanno le impostazioni e i dati di questo computer, con il pulsante **Apri** (utile per una copia di sicurezza);
- versione del programma.

![La pagina delle impostazioni](impostazioni.png)

Storico, servizio di controllo ed evidenziazione delle novità dipendono dal database aperto e si impostano nella scheda [6. Novità](#novita).

# Generare il PDF {#generare-pdf}

Premi **Genera PDF…**, scegli dove salvarlo e il nome (viene proposto il titolo con la data). Al termine puoi aprire subito il PDF.

![Esempio di PDF: intestazione con logo, riepilogo, legenda delle novità, tabella raggruppata](pdf-esempio.png)

Il PDF contiene:

- in alto su ogni pagina il logo, il testo d'intestazione, il titolo, la data di generazione e l'eventuale valore preso dai dati;
- nella prima pagina il titolo, le note, il riepilogo (record estratti, origine, filtri, ordinamento, novità) e la legenda;
- la tabella, con intestazione ripetuta a ogni pagina, righe alterne, eventuali gruppi e i colori delle novità;
- in basso il piè di pagina e «Pagina X di Y».

# Riga di comando {#riga-di-comando}

Tutto quello che fai con la finestra si può fare anche da riga di comando, ad esempio da un'attività pianificata di Windows o da `cron` su Linux.

```
AccessPdfExtractor --profile "Profili/Iscritti nuoto.json" --pdf "C:/Elenchi/nuoto.pdf" --db "C:/Dati/iscrizioni.mdb" --log "C:/Elenchi/registro.txt"
```

- `--profile`: il profilo da usare (obbligatorio).
- `--pdf`: il PDF da creare (obbligatorio).
- `--db`: il database; se manca, l'ultimo usato.
- `--password`: password di apertura del PDF.
- `--log`: file di testo a cui aggiungere una riga con l'esito.
- `--lang it` oppure `--lang en`: lingua dei testi del PDF e dei messaggi.

Altri comandi:

```
AccessPdfExtractor --snapshot --db "C:/Dati/iscrizioni.mdb" [--table iscritti]
AccessPdfExtractor --service
AccessPdfExtractor --manual-pdf manuale.pdf --lang it
AccessPdfExtractor --help
```

In caso di errore il codice di uscita è 1. Sono accettati anche i nomi italiani `--profilo`, `--fotografia`, `--tabella`, `--servizio`.

# Impostazioni e file {#file}

- **Impostazioni**: Windows `%APPDATA%\AccessPDF-Extractor\settings.json`, Linux `~/.config/AccessPDF-Extractor/settings.json`.
- **Dati locali** (storico solo su questo computer, loghi dei profili aperti da altri computer, chiave di cifratura su Linux): Windows `%LOCALAPPDATA%\AccessPDF-Extractor`, Linux `~/.local/share/AccessPDF-Extractor`.
- **Profili**: vedi [Profili](#profili).
- **Storico in comune**: cartella nascosta `.NOME.mdb.accesspdf` accanto al database.
- **Percorsi per tutti gli utenti**: `accesspdf-paths.txt` nella cartella del programma.

Le variabili d'ambiente `ACCESSPDF_SETTINGS_DIR` e `ACCESSPDF_DATA_DIR` sostituiscono le cartelle delle impostazioni e dei dati locali (utile per una versione completamente portatile).

# Risoluzione dei problemi {#problemi}

Quando compare un messaggio d'errore con il pulsante **Come risolvere…**, si apre direttamente la voce giusta di questo capitolo.

![Un messaggio d'errore con il pulsante «Come risolvere…»](errore.png)

## Il database non si apre {#problemi-database}

Il messaggio dice «Impossibile leggere il database» oppure «Il file non sembra un database Microsoft Access».

1. Controlla che il file sia davvero un `.mdb` o `.accdb` e non una scorciatoia, un backup compresso o un file di un altro programma.
2. Se il database è protetto da password o cifrato in Access, toglila da Access (*File › Informazioni › Decrittografa database*) e salva una copia.
3. Se è in formato **Access 97**, aprilo con Access e salvalo in formato 2000–2003 (`.mdb`) o `.accdb`.
4. Se il file è su una cartella di rete, controlla di poterlo aprire con Esplora file (o con il file manager su Linux): la rete potrebbe non essere raggiungibile.
5. Se compare «file danneggiato?», apri il database con Access ed esegui *Compatta e ripristina database*.

→ [Aprire un database](#aprire-database)

## La tabella non compare o è vuota {#problemi-tabella}

Vengono elencate solo le tabelle dei dati; quelle di sistema di Access e le **query** non compaiono. Se ti serve il risultato di una query, crea in Access una tabella con *Query di creazione tabella*. Se la tabella risulta vuota, controlla che in Access i dati siano stati salvati e premi **⟳ Aggiorna**.

## I dati non sono aggiornati {#problemi-aggiornamento}

Il programma legge i dati salvati nel momento in cui apri il database. Premi **⟳ Aggiorna** dopo aver salvato in Access. Se Access tiene aperta una modifica non salvata, i nuovi dati arriveranno solo dopo il salvataggio.

## Il PDF non viene salvato {#problemi-pdf-aperto}

Il messaggio dice «Impossibile scrivere il file».

1. Il PDF con lo stesso nome è probabilmente **aperto** nel lettore PDF: chiudilo e riprova, oppure scegli un altro nome.
2. Controlla di poter scrivere nella cartella scelta (le cartelle di sistema o di altri utenti non sono scrivibili).
3. Su una cartella di rete controlla che sia raggiungibile e che ci sia spazio.

## Mancano i font per il PDF (Linux) {#problemi-font}

Il messaggio dice «Nessun font adatto al PDF». Installa i font Liberation o DejaVu e riprova:

```
sudo apt install fonts-liberation     # Debian, Ubuntu, Mint
sudo dnf install liberation-fonts     # Fedora
sudo pacman -S ttf-liberation         # Arch
```

## Il logo non viene accettato {#problemi-logo}

Usa un'immagine **PNG** o **JPG** non danneggiata. Se l'immagine viene da una pagina web, aprila con un programma di grafica e salvala di nuovo come PNG. Se il logo è su una cartella di rete non raggiungibile, il programma continua senza logo e lo segnala nella barra di stato.

## Il profilo non si apre {#problemi-profilo}

Il messaggio dice «Profilo non valido». Il file è probabilmente stato modificato a mano e contiene un errore di sintassi JSON, oppure non è un profilo. Se il profilo si apre ma compaiono avvisi come «Colonne non presenti», il database è cambiato: le parti che non corrispondono vengono ignorate; controlla le schede e salva di nuovo il profilo.

## Righe o caselle modificate non evidenziate {#problemi-novita}

1. Controlla che **Evidenzia le righe nuove o modificate** sia spuntato e che il periodo sia giusto.
2. Lo storico deve contenere una fotografia **precedente** alle novità: la prima volta che apri un database non c'è niente da confrontare. Il messaggio «Storico vuoto» o «Storico disponibile solo dal…» lo segnala.
3. Se le righe modificate risultano come nuove, la tabella non ha una colonna identificativa riconosciuta: sceglila in **Colonna che identifica la riga**.
4. Le fotografie salvate da una versione precedente del programma, nella cartella nascosta accanto al database, vengono importate da sole la prima volta che apri la tabella (dalla versione 3.0.1). Lo storico salvato solo su un computer (non condiviso) dalla versione precedente non viene importato.
5. Per una data più precisa attiva il [servizio di controllo](#servizio).

## Lo storico è occupato {#problemi-storico-occupato}

Il messaggio dice «Lo storico del database è occupato da un altro computer da troppo tempo». Un altro computer sta scrivendo nello storico in comune, oppure si è spento durante una scrittura. Riprova dopo qualche secondo: un blocco abbandonato viene liberato da solo dopo 30 secondi. Se il problema continua, controlla la connessione alla cartella di rete.

## Il servizio non parte o non fotografa {#problemi-servizio}

1. Nella scheda 6 la scritta accanto ai pulsanti dice se il servizio è in esecuzione; premi **Avvia**.
2. Il servizio controlla solo i database con **Controlla questo database in background** spuntato.
3. Apri il registro (**Apri il registro**) per vedere cosa ha fatto e gli eventuali errori.
4. Su Linux, se il desktop non mostra le icone di notifica (ad esempio GNOME senza l'estensione *AppIndicator*), il servizio funziona comunque ma senza icona.

## La finestra è troppo grande o i testi sono tagliati {#problemi-finestra}

Ingrandisci la finestra o riduci la colonna delle schede trascinando il bordo tra schede e anteprima. Le impostazioni di dimensione vengono ricordate; per tornare a quelle iniziali chiudi il programma ed elimina la voce `window` dal file delle impostazioni.

## Il PDF si può comunque modificare {#problemi-protezione}

I permessi del PDF sono rispettati dai normali lettori (Acrobat Reader, Edge, Chrome, Firefox, Evince, Okular), ma alcuni programmi specializzati possono ignorarli. Per una garanzia legale di integrità serve una firma digitale, che il programma non applica.

## Altri problemi {#problemi-altro}

Annota il messaggio esatto, la versione del programma (menu **? Guida › Informazioni**) e i passi per ripetere il problema, poi apri una segnalazione nella pagina *Issues* del progetto. Non allegare database con dati personali: riproduci il problema con un database di prova.

# Glossario {#glossario}

- **Campo**: una colonna della tabella Access.
- **Record**: una riga della tabella.
- **Filtro per categoria**: scelta dei valori ammessi per un campo.
- **Profilo**: file con tutte le scelte, per rifare lo stesso PDF.
- **Fotografia**: copia della tabella in un certo momento, usata per riconoscere le novità.
- **Storico**: l'insieme delle fotografie di un database.
- **Colonna identificativa**: campo che identifica ogni riga in modo univoco (di norma il contatore di Access).
- **Servizio di controllo**: programma in background che fotografa il database quando cambia.
- **Equivalenza**: regola che rende uguali due o più valori scritti in modo diverso.

# Informazioni e licenza {#licenza}

AccessPDF Extractor è **software libero** distribuito con licenza **GNU General Public License versione 3** (GPL-3.0): puoi usarlo, studiarlo, modificarlo e ridistribuirlo alle condizioni della licenza. È fornito **senza alcuna garanzia**.

Usa le librerie Avalonia (interfaccia grafica, licenza MIT) e PDFsharp (creazione dei PDF, licenza MIT). Il lettore dei file Access è scritto da zero, senza driver esterni, sulla base della documentazione pubblica del formato (progetti mdbtools e Jackcess).

Codice sorgente, segnalazioni e nuove versioni: pagina GitHub del progetto.
