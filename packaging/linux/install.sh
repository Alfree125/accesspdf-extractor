#!/bin/sh
# AccessPDF Extractor - installazione per l'utente corrente (nessun permesso di root).
# Installs for the current user (no root needed).   ./install.sh            ./install.sh --uninstall
set -e
here=$(cd "$(dirname "$0")" && pwd)
bin="$HOME/.local/bin"
apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
icons="${XDG_DATA_HOME:-$HOME/.local/share}/icons/hicolor/256x256/apps"
if [ "$1" = "--uninstall" ]; then
  rm -f "$bin/AccessPdfExtractor" "$apps/accesspdf-extractor.desktop" "$icons/accesspdf-extractor.png" \
        "$HOME/.config/autostart/accesspdf-extractor-service.desktop"
  echo "AccessPDF Extractor removed / rimosso."
  exit 0
fi
mkdir -p "$bin" "$apps" "$icons"
install -m 755 "$here/AccessPdfExtractor" "$bin/AccessPdfExtractor"
install -m 644 "$here/accesspdf-extractor.png" "$icons/accesspdf-extractor.png"
sed "s|^Exec=.*|Exec=$bin/AccessPdfExtractor|" "$here/accesspdf-extractor.desktop" > "$apps/accesspdf-extractor.desktop"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$apps" || true
echo "AccessPDF Extractor installed in $bin (menu: Office)."
echo "Installato in $bin (menu: Ufficio)."
case ":$PATH:" in *":$bin:"*) ;; *) echo "Note: add $bin to PATH to run it from a terminal." ;; esac
