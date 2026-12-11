#!/bin/sh
# AccessPDF Extractor - compilazione su Linux / build on Linux
#   ./build.sh                test + pacchetto Linux (dist/AccessPDF-Extractor-linux-x64.tar.gz)
#   ./build.sh --skip-tests
# L'installer MSI per Windows si crea con build.ps1 su Windows (serve WiX).
set -e
cd "$(dirname "$0")"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -n1)
echo "AccessPDF Extractor $version"
if [ "$1" != "--skip-tests" ]; then
  echo "[1/2] Test"
  dotnet run --project tests/AccessPdfExtractor.Tests -c Release
fi
rm -rf dist && mkdir -p dist
echo "[2/2] Linux x64"
dotnet publish src/AccessPdfExtractor -c Release -r linux-x64 -o dist/linux-x64
pkg=dist/AccessPDF-Extractor-linux-x64
mkdir -p "$pkg"
cp dist/linux-x64/AccessPdfExtractor packaging/linux/* LICENSE docs/AccessPDF-Extractor-Manual.pdf docs/AccessPDF-Extractor-Manuale.pdf "$pkg/"
chmod 755 "$pkg/AccessPdfExtractor" "$pkg/install.sh"
tar -czf dist/AccessPDF-Extractor-linux-x64.tar.gz -C dist AccessPDF-Extractor-linux-x64
ls -l dist
