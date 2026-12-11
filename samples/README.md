# Sample databases / Database di esempio

All data in these files is **fictional**, generated at random from common first names and surnames.
Tutti i dati di questi file sono **inventati**, generati a caso da nomi e cognomi comuni.

| File | Language | Tables |
|---|---|---|
| `sample_members.mdb` | English | `members` (240 rows), `courses` |
| `esempio_iscrizioni.mdb` | Italiano | `iscritti` (240 righe), `corsi` |

They contain on purpose differently written values (`Downtown` / `downtown` / `*DOWNTOWN`, `First Avenue` / `1st avenue` / `Frist Avenue`,
`Via Primo Maggio` / `via 1 maggio` / `Via Pimo Maggio`…), an AutoNumber key, a date column, a memo and a hyperlink column, to try every feature.

`logo-esempio.png` / `sample-logo.png`: logos of a fictional organisation for the header.

`make-samples.ps1` recreates the databases on Windows with the Microsoft Jet 4.0 driver included in Windows (32-bit PowerShell):
`C:\Windows\SysWOW64\WindowsPowerShell\v1.0\powershell.exe -ExecutionPolicy Bypass -File samples\make-samples.ps1`
