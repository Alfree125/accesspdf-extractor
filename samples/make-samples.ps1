# AccessPDF Extractor - crea i database di esempio (dati inventati) / creates the sample databases (fictional data)
# Richiede Windows con il driver Microsoft Jet 4.0 (incluso in Windows, a 32 bit):
#   C:\Windows\SysWOW64\WindowsPowerShell\v1.0\powershell.exe -ExecutionPolicy Bypass -File samples\make-samples.ps1
param([string]$OutDir = $PSScriptRoot)
$ErrorActionPreference = 'Stop'

function New-Sample([string]$path, [string]$lang) {
  if (Test-Path $path) { Remove-Item $path }
  $cs = "Provider=Microsoft.Jet.OLEDB.4.0;Data Source=$path"
  $cat = New-Object -ComObject ADOX.Catalog
  $cat.Create($cs) | Out-Null
  $cn = New-Object -ComObject ADODB.Connection
  $cn.Open($cs)
  if ($lang -eq 'it') {
    $t = 'iscritti'; $t2 = 'corsi'
    $c = @('sede','cognome','nome','anno_nascita','corso','livello','data_iscrizione','scadenza','note','documento')
    $sedi = @('Centro','centro','*CENTRO','Via Primo Maggio','via 1 maggio','Via Pimo Maggio','San Lazzaro','S. Lazzaro','Borgo Nuovo','Borgo Nuovo')
    $corsi = @('Nuoto','Yoga','Pilates','Ginnastica dolce','Acquagym','Tennis')
    $livelli = @('Base','Intermedio','Avanzato')
    $cognomi = @('Rossi','Bianchi','Romano','Colombo','Ricci','Marino','Greco','Bruno','Gallo','Conti','De Luca','Mancini','Costa','Giordano','Rizzo','Lombardi','Moretti','Barbieri','Fontana','Santoro','Mariani','Rinaldi','Caruso','Ferrara','Galli','Martini','Leone','Longo','Gentile','Martinelli','Vitale','Serra','Coppola','De Santis','D''Angelo','Marchetti','Parisi','Villa','Conte','Ferraro')
    $nomi = @('Giulia','Marco','Sofia','Luca','Aurora','Matteo','Alice','Andrea','Ginevra','Francesco','Emma','Lorenzo','Giorgia','Alessandro','Beatrice','Leonardo','Anna','Tommaso','Chiara','Riccardo','Martina','Gabriele','Sara','Davide','Elena','Filippo','Nicole','Pietro','Viola','Edoardo')
    $scad = @('06/2027','12/2026','09/2026','libera','03/2027','non scade')
    $notes = @('Certificato medico consegnato','Pagamento in due rate','Richiede corsia lenta','')
    $doc = '#\\server\iscrizioni\modulo-{0}.pdf#'
    $cn.Execute("CREATE TABLE [corsi] ([codice] TEXT(10), [descrizione] TEXT(60), [sede] TEXT(40))") | Out-Null
    foreach ($r in @(@('NUO','Nuoto','Centro'),@('YOG','Yoga','San Lazzaro'),@('PIL','Pilates','Via Primo Maggio'),@('GIN','Ginnastica dolce','Borgo Nuovo'),@('ACQ','Acquagym','Centro'),@('TEN','Tennis','Borgo Nuovo'))) {
      $cn.Execute("INSERT INTO [corsi] VALUES ('$($r[0])','$($r[1])','$($r[2])')") | Out-Null }
  } else {
    $t = 'members'; $t2 = 'courses'
    $c = @('branch','last_name','first_name','birth_year','course','level','enrolled_on','expires','notes','document')
    $sedi = @('Downtown','downtown','*DOWNTOWN','First Avenue','1st avenue','Frist Avenue','Saint Mark','St. Mark','Riverside','Riverside')
    $corsi = @('Swimming','Yoga','Pilates','Gentle gym','Aqua aerobics','Tennis')
    $livelli = @('Beginner','Intermediate','Advanced')
    $cognomi = @('Smith','Johnson','Williams','Brown','Jones','Garcia','Miller','Davis','Wilson','Anderson','Taylor','Thomas','Moore','Jackson','Martin','Lee','Thompson','White','Harris','Clark','Lewis','Robinson','Walker','Young','Allen','King','Wright','Scott','Hill','Green','Adams','Baker','Nelson','Carter','Mitchell','Roberts','Turner','Phillips','Campbell','Parker')
    $nomi = @('Olivia','Liam','Emma','Noah','Ava','Oliver','Sophia','Elijah','Isabella','James','Mia','William','Amelia','Benjamin','Harper','Lucas','Evelyn','Henry','Abigail','Alexander','Emily','Jack','Ella','Daniel','Grace','Michael','Chloe','Samuel','Lily','Owen')
    $scad = @('06/2027','12/2026','09/2026','open','03/2027','no expiry')
    $notes = @('Medical certificate received','Pays in two instalments','Needs the slow lane','')
    $doc = '#\\server\enrollment\form-{0}.pdf#'
    $cn.Execute("CREATE TABLE [courses] ([code] TEXT(10), [description] TEXT(60), [branch] TEXT(40))") | Out-Null
    foreach ($r in @(@('SWI','Swimming','Downtown'),@('YOG','Yoga','Saint Mark'),@('PIL','Pilates','First Avenue'),@('GYM','Gentle gym','Riverside'),@('AQU','Aqua aerobics','Downtown'),@('TEN','Tennis','Riverside'))) {
      $cn.Execute("INSERT INTO [courses] VALUES ('$($r[0])','$($r[1])','$($r[2])')") | Out-Null }
  }
  $cn.Execute("CREATE TABLE [$t] ([id] COUNTER PRIMARY KEY, [$($c[0])] TEXT(40), [$($c[1])] TEXT(60), [$($c[2])] TEXT(60), [$($c[3])] TEXT(10), [$($c[4])] TEXT(40), [$($c[5])] TEXT(20), [$($c[6])] DATETIME, [$($c[7])] TEXT(20), [$($c[8])] MEMO)") | Out-Null
  $cn.Close()
  $cat.ActiveConnection = $cs
  $col = New-Object -ComObject ADOX.Column
  $col.Name = $c[9]; $col.Type = 203; $col.ParentCatalog = $cat
  $col.Properties.Item("Jet OLEDB:Hyperlink").Value = $true
  $cat.Tables.Item($t).Columns.Append($col)
  $cat.ActiveConnection.Close(); $cat = $null; [GC]::Collect(); [GC]::WaitForPendingFinalizers()
  $cn.Open($cs)
  $rnd = New-Object System.Random 20261211
  function q($v) { if ($null -eq $v -or $v -eq '') { 'NULL' } else { "'" + ([string]$v).Replace("'", "''") + "'" } }
  $today = Get-Date '2026-12-11'
  for ($i = 1; $i -le 240; $i++) {
    $sur = $cognomi[$rnd.Next($cognomi.Count)]; if ($i % 23 -eq 0) { $sur = '*' + $sur.ToUpper() }
    $name = $nomi[$rnd.Next($nomi.Count)]
    $enr = $today.AddDays(-$rnd.Next(2, 600)); if ($i -gt 232) { $enr = $today.AddDays(-($i - 232)) }
    $sql = "INSERT INTO [$t] ([$($c[0])],[$($c[1])],[$($c[2])],[$($c[3])],[$($c[4])],[$($c[5])],[$($c[6])],[$($c[7])],[$($c[8])],[$($c[9])]) VALUES (" +
      (q $sedi[$rnd.Next($sedi.Count)]) + "," + (q $sur) + "," + (q $name) + "," + (q ([string](1950 + $rnd.Next(65)))) + "," +
      (q $corsi[$rnd.Next($corsi.Count)]) + "," + (q $livelli[$rnd.Next($livelli.Count)]) + ",#" + $enr.ToString('MM/dd/yyyy', [Globalization.CultureInfo]::InvariantCulture) + "#," +
      (q $scad[$rnd.Next($scad.Count)]) + "," + (q $notes[$rnd.Next($notes.Count)]) + "," + $(if ($i % 4 -eq 0) { q ([string]::Format($doc, $i)) } else { 'NULL' }) + ")"
    $cn.Execute($sql) | Out-Null
  }
  $cn.Close()
  "OK $path"
}
New-Sample (Join-Path $OutDir 'esempio_iscrizioni.mdb') 'it'
New-Sample (Join-Path $OutDir 'sample_members.mdb') 'en'
