# AccessPDF Extractor - compilazione completa su Windows / full build on Windows
#   ./build.ps1               test, eseguibili Windows e Linux, installer MSI, pacchetto Linux
#   ./build.ps1 -SkipTests
# Risultati in dist/:  AccessPDF-Extractor-win-x64.exe, AccessPDF-Extractor-Setup.msi, AccessPDF-Extractor-linux-x64.tar.gz
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version | Select-Object -First 1
Write-Host "AccessPDF Extractor $version"

if (-not $SkipTests) {
  Write-Host '[1/4] Test'
  dotnet run --project tests/AccessPdfExtractor.Tests -c Release
  if ($LASTEXITCODE -ne 0) { throw 'test non superati / tests failed' }
}
Remove-Item dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory dist | Out-Null

Write-Host '[2/4] Windows x64'
dotnet publish src/AccessPdfExtractor -c Release -r win-x64 -o dist/win-x64
if ($LASTEXITCODE -ne 0) { throw 'publish win-x64' }
Copy-Item dist/win-x64/AccessPdfExtractor.exe dist/AccessPDF-Extractor-win-x64.exe

Write-Host '[3/4] Linux x64'
dotnet publish src/AccessPdfExtractor -c Release -r linux-x64 -o dist/linux-x64
if ($LASTEXITCODE -ne 0) { throw 'publish linux-x64' }
$pkg = 'dist/AccessPDF-Extractor-linux-x64'
New-Item -ItemType Directory $pkg | Out-Null
Copy-Item dist/linux-x64/AccessPdfExtractor, packaging/linux/*, LICENSE, docs/AccessPDF-Extractor-Manual.pdf, docs/AccessPDF-Extractor-Manuale.pdf $pkg
# su Windows i permessi di esecuzione non si conservano: install.sh li imposta (sh install.sh)
tar -czf dist/AccessPDF-Extractor-linux-x64.tar.gz -C dist AccessPDF-Extractor-linux-x64
if ($LASTEXITCODE -ne 0) { throw 'tar' }

Write-Host '[4/4] Installer MSI'
dotnet tool restore
dotnet wix build installer/windows/AccessPdfExtractor.wxs -arch x64 -d "Version=$version" -d PublishDir=dist/win-x64 -o dist/AccessPDF-Extractor-Setup.msi
if ($LASTEXITCODE -ne 0) { throw 'wix build' }
# ICE57 è un falso allarme per i pacchetti installabili sia per utente sia per computer
dotnet wix msi validate -sice ICE57 dist/AccessPDF-Extractor-Setup.msi
if ($LASTEXITCODE -ne 0) { throw 'wix validate' }
Remove-Item dist/*.wixpdb -ErrorAction SilentlyContinue
Get-ChildItem dist -File | Format-Table Name, Length
