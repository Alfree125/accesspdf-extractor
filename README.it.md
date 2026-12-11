# AccessPDF Extractor

**Estrazione filtrata da database Microsoft Access (`.mdb` / `.accdb`) a PDF protetto — per Windows e Linux.**

[English](README.md) · [Manuale (PDF)](docs/AccessPDF-Extractor-Manuale.pdf) · [User manual (PDF)](docs/AccessPDF-Extractor-Manual.pdf)

![Finestra principale](docs/images/it/finestra-principale.png)

AccessPDF Extractor apre un database Access **in sola lettura** (senza Access installato e senza driver ODBC), ti fa scegliere esattamente i record e le colonne che servono e crea un PDF ordinato e **protetto con cifratura AES-256**. Le scelte si salvano nei profili, così lo stesso elenco si rifà con un clic, o in automatico da riga di comando.

## Funzioni

- **Legge direttamente `.mdb` e `.accdb`**: lettore integrato, verificato campo per campo con il driver Microsoft Jet. Il database non viene mai modificato.
- **Filtri**: valori da spuntare per categoria (maiuscole, spazi e `*` iniziale non contano), ricerca libera, condizioni su date (`da 2026`, `fino a 12/2026`, anni scolastici) e testi.
- **Valori simili (sperimentale)**: unisce valori scritti in modo diverso ma con lo stesso significato (accenti, doppie, numeri in lettere o romani: *Via Primo Maggio* = *Via 1 Maggio*, *XXV Aprile* = *25 Aprile*; *San* = *S.*), con equivalenze scritte a mano e proposte per gli errori di battitura.
- **Evidenziazione delle novità**: le righe nuove o modificate dopo una data sono colorate nell'anteprima e nel PDF (con lettere per la stampa in bianco e nero). Le novità vengono riconosciute dallo storico delle fotografie del database o da una colonna data; si possono anche evidenziare righe a mano.
- **Lavoro di gruppo su NAS**: lo storico sta in una cartella nascosta accanto al database ed è condiviso in sicurezza da più computer (Windows e Linux) grazie a un file di blocco e a scritture atomiche. Un servizio facoltativo in background fotografa il database poco dopo ogni modifica.
- **PDF personalizzabile**: logo e testo d'intestazione, valore preso dai dati, raggruppamenti (anche un gruppo per pagina), ordinamento, maiuscole/minuscole, e **ogni testo stampato, nome di colonna e colore**.
- **PDF protetto**: cifratura AES-256 con password di protezione casuale; modifica, annotazioni, moduli e riorganizzazione delle pagine non consentite; password di apertura facoltativa; stampa e copia a scelta.
- **Guida integrata**: manuale completo con immagini (F1), risoluzione dei problemi collegata ai messaggi d'errore, manuale PDF generato dal programma.
- Interfaccia, manuale e testi del PDF in **italiano e inglese**.
- **Riga di comando** per le attività pianificate: `--profile`, `--pdf`, `--snapshot`, `--service`, `--manual-pdf`.

| Novità evidenziate | PDF generato |
|---|---|
| ![Novità](docs/images/it/novita.png) | ![PDF](docs/images/it/pdf-esempio.png) |

## Scaricare e installare

I pacchetti sono nella pagina [Releases](../../releases).

| Sistema | File | Come |
|---|---|---|
| Windows 10/11 x64 | `AccessPDF-Extractor-Setup.msi` | Doppio clic. Installa per l'utente corrente, senza diritti di amministratore. Reparto informatico: `msiexec /i AccessPDF-Extractor-Setup.msi ALLUSERS=1 /qn` |
| Windows (portatile) | `AccessPDF-Extractor-win-x64.exe` | File unico, basta avviarlo. |
| Linux x64 | `AccessPDF-Extractor-linux-x64.tar.gz` | Estrai, poi `sh install.sh` (aggiunge la voce al menu). Per creare i PDF servono i font Liberation o DejaVu (`sudo apt install fonts-liberation`). |

Non serve il runtime .NET: gli eseguibili sono autosufficienti.

**Per provarlo**: la cartella [`samples`](samples) contiene due database con dati inventati (`esempio_iscrizioni.mdb` in italiano, `sample_members.mdb` in inglese).

## Riga di comando

```
AccessPdfExtractor --profile "Profili/Nuoto.json" --pdf "elenchi/nuoto.pdf" --db "dati/iscrizioni.mdb" [--password PW] [--log registro.txt] [--lang it|en]
AccessPdfExtractor --snapshot --db "dati/iscrizioni.mdb" [--table iscritti]
AccessPdfExtractor --service
AccessPdfExtractor --manual-pdf manuale.pdf --lang it
```

In caso di errore il codice di uscita è 1. Vedi il manuale, capitolo *Riga di comando*.

## Compilare dai sorgenti

Serve il [.NET SDK 10](https://dotnet.microsoft.com/download).

```
dotnet run --project tests/AccessPdfExtractor.Tests -c Release   # test
dotnet run --project src/AccessPdfExtractor                      # avvia il programma
./build.ps1                                                      # Windows: exe, MSI e pacchetto Linux in dist/
sh ./build.sh                                                    # Linux: pacchetto Linux in dist/
```

L'MSI si crea con WiX Toolset 5 (ripristinato come strumento .NET locale). GitHub Actions compila e prova su Windows e Linux a ogni modifica e pubblica una release per ogni tag `v*`. Struttura del progetto, traduzioni e rigenerazione del manuale: vedi [README.md](README.md#building-from-source) e [CONTRIBUTING.md](CONTRIBUTING.md).

## Riservatezza

Tutto avviene sul computer; nessun dato viene inviato in rete. Lo storico facoltativo contiene copie delle tabelle (comprese le righe poi cancellate) per i mesi scelti: quello in comune ha le stesse autorizzazioni del database, quello locale è cifrato (DPAPI su Windows, AES-GCM con chiave personale su Linux).

## Licenza

Copyright (C) 2026 AccessPDF Extractor contributors.

Questo programma è software libero: puoi ridistribuirlo e/o modificarlo secondo i termini della **GNU General Public License versione 3** pubblicata dalla Free Software Foundation. È distribuito nella speranza che sia utile, ma **senza alcuna garanzia**. Vedi [LICENSE](LICENSE).

Componenti di terze parti: [Avalonia](https://avaloniaui.net/) (MIT), [PDFsharp](https://www.pdfsharp.net/) 6.2 (MIT), [WiX Toolset](https://wixtoolset.org/) 5 (MS-RL, solo per la compilazione). Il lettore del formato Access è un'implementazione indipendente basata sulla documentazione pubblica dei progetti [mdbtools](https://github.com/mdbtools/mdbtools) e [Jackcess](https://jackcess.sourceforge.io/).

*Microsoft Access è un marchio di Microsoft Corporation. Questo progetto non è affiliato a Microsoft.*
