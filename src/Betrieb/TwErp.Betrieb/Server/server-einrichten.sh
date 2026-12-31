#!/bin/bash
# TW-ERP auf einem frischen Debian 13 einrichten (virtuelle Maschine oder unprivilegierter Container). Anleitung: docs/BETRIEB.md
# Mehrfach ausführbar: Was schon da ist, bleibt. Die Version setzt release.yml beim Veröffentlichen ein.
set -euo pipefail

VERSION="@VERSION@"
QUELLE="https://github.com/TimoW1989/TW-ERP/releases/download"
WURZEL=/opt/twerp
# Gibt es das schon, ist die Maschine eingerichtet.
WERKZEUG="$WURZEL/betrieb/aktuell/twerp-betrieb"

hilfe() {
  cat <<'TEXT'
Aufruf (als root):

  bash server-einrichten.sh --umgebung prod --adresse erp.example [--partner erp-dev.example]

  --umgebung prod|dev   prod = Echtbetrieb, dev = Entwicklungsumgebung mit Demodaten
  --adresse <name>      Name, unter dem Browser TW-ERP aufrufen; er muss im Netz auf diese Maschine zeigen
  --partner <name>      Name der anderen Umgebung, wenn sie auf einer anderen Maschine läuft
  --zeitzone <zone>     Standard: die der Maschine, statt UTC Europe/Berlin
  --version <v>         diese veröffentlichte Version einrichten
  --paket <ordner>      Paket und SHA256SUMS aus diesem Ordner statt aus dem Internet
TEXT
}

melde() { printf '%s\n' "$*"; }
abbruch() { printf 'FEHLER: %s\n' "$*" >&2; exit 1; }

# Einzelner Wert; in einer eigenen Shell, weil die Datei auch VERSION setzt.
# shellcheck disable=SC1091
aus_os_release() { (. /etc/os-release && printf '%s' "${!1:-unbekannt}"); }

pruefe_maschine() {
  [ "$(id -u)" = 0 ] || abbruch "Bitte als root ausführen, vorher wechseln mit su - oder sudo -i."
  [ -r /etc/os-release ] || abbruch "Das ist kein Debian 13."
  case "$(aus_os_release ID):$(aus_os_release VERSION_ID)" in
    debian:13) ;;
    ubuntu:24.04) melde "Hinweis: Empfohlen ist Debian 13; Ubuntu 24.04 wird mitgeprüft." ;;
    *) abbruch "Gebraucht wird Debian 13, das hier ist $(aus_os_release PRETTY_NAME)." ;;
  esac
  [ "$(dpkg --print-architecture)" = amd64 ] || abbruch "TW-ERP gibt es für Server nur mit 64-Bit-Prozessor von Intel oder AMD (amd64)."
  [ -d /run/systemd/system ] || abbruch "Hier läuft kein systemd. Ein reiner Anwendungscontainer genügt nicht, nötig ist eine virtuelle Maschine oder ein Systemcontainer."
  local frei speicher
  frei=$(df --output=avail -BM /opt | tail -1 | tr -dc 0-9)
  # Ein weiterer Lauf braucht den Platz nicht noch einmal.
  [ -x "$WERKZEUG" ] || [ "$frei" -ge 3000 ] || abbruch "Unter /opt sind nur $frei MB frei, für die Einrichtung sind mindestens 3000 nötig (empfohlen: 30 GB Platte)."
  speicher=$(awk '/^MemTotal/ { print int($2 / 1024) }' /proc/meminfo)
  [ "$speicher" -ge 1800 ] || melde "WARNUNG: Nur $speicher MB Arbeitsspeicher. Empfohlen sind 2 GB je Umgebung, besser 3 GB."
}

setze_zeitzone() {
  local jetzt
  jetzt=$(readlink -f /etc/localtime 2>/dev/null || true)
  jetzt=${jetzt#/usr/share/zoneinfo/}
  if [ -z "$ZEITZONE" ]; then
    case "$jetzt" in ''|UTC|Etc/UTC|Etc/UCT|UCT|Zulu|Universal|Etc/Universal|Etc/Zulu) ZEITZONE=Europe/Berlin ;; *) return 0 ;; esac
  fi
  [ "$jetzt" != "$ZEITZONE" ] || return 0
  [ -f "/usr/share/zoneinfo/$ZEITZONE" ] || abbruch "Die Zeitzone $ZEITZONE gibt es nicht."
  ln -sfn "/usr/share/zoneinfo/$ZEITZONE" /etc/localtime
  printf '%s\n' "$ZEITZONE" > /etc/timezone
  melde "  Zeitzone: $ZEITZONE (ab dem nächsten Neustart überall)"
}

fehlt() { ! dpkg-query -W -f='${Status}' "$1" 2>/dev/null | grep -q '^install ok installed$'; }

installiere() {
  local paket fehlend=()
  for paket in "$@"; do
    if fehlt "$paket"; then fehlend+=("$paket"); fi
  done
  [ ${#fehlend[@]} -gt 0 ] || return 0
  melde "  installiere: ${fehlend[*]}"
  DEBIAN_FRONTEND=noninteractive NEEDRESTART_SUSPEND=1 apt-get install -y -qq --no-install-recommends "${fehlend[@]}" >/dev/null \
    || abbruch "Pakete ließen sich nicht installieren: ${fehlend[*]}"
}

richte_pakete_ein() {
  melde "Systempakete"
  if fehlt postgresql-18 || fehlt caddy || fehlt curl; then
    apt-get update -qq || abbruch "Die Paketlisten ließen sich nicht laden. Hat die Maschine Internet?"
  fi
  installiere ca-certificates curl tzdata postgresql-common
  if ! grep -rqs 'apt\.postgresql\.org' /etc/apt/sources.list /etc/apt/sources.list.d; then
    cat > /etc/apt/sources.list.d/pgdg.sources <<TEXT
Types: deb
URIs: https://apt.postgresql.org/pub/repos/apt
Suites: $(aus_os_release VERSION_CODENAME)-pgdg
Components: main
Signed-By: /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc
TEXT
    apt-get update -qq || abbruch "Die Paketquelle von PostgreSQL antwortet nicht."
    melde "  Paketquelle: apt.postgresql.org"
  fi
  # TW-ERP legt je Umgebung seinen eigenen Cluster an; der übliche auf Port 5432 bliebe leer und unbeachtet.
  if fehlt postgresql-18; then
    mkdir -p /etc/postgresql-common/createcluster.d
    printf 'create_main_cluster = false\n' > /etc/postgresql-common/createcluster.d/twerp.conf
  fi
  installiere postgresql-18 caddy "$(apt-cache search --names-only '^libicu[0-9]+$' | awk '{ print $1 }' | sort -V | tail -1)"
}

hole_paket() {
  local name="TW-ERP-$VERSION-linux-x64.tar.gz"
  if [ -n "$PAKET" ]; then
    cp "$PAKET/$name" "$PAKET/SHA256SUMS" "$ARBEIT/" || abbruch "$name oder SHA256SUMS fehlt in $PAKET."
  else
    melde "Lade TW-ERP $VERSION"
    curl -fsSL --proto '=https' --retry 3 -o "$ARBEIT/SHA256SUMS" "$QUELLE/v$VERSION/SHA256SUMS" || abbruch "Version $VERSION ist nicht veröffentlicht oder GitHub nicht erreichbar."
    curl -fsSL --proto '=https' --retry 3 -o "$ARBEIT/$name" "$QUELLE/v$VERSION/$name" || abbruch "Das Paket $name ließ sich nicht laden."
  fi
  grep -E "^[0-9a-f]{64}  $name\$" "$ARBEIT/SHA256SUMS" > "$ARBEIT/summe" || abbruch "$name steht nicht in SHA256SUMS."
  (cd "$ARBEIT" && sha256sum --check --quiet summe) || abbruch "Die Prüfsumme von $name stimmt nicht. Nichts eingerichtet."
  melde "  Prüfsumme ok: $name"
  mkdir "$ARBEIT/release"
  tar -C "$ARBEIT/release" --no-same-owner -xzf "$ARBEIT/$name"
}

main() {
  local weiter=() umgebung=""
  ZEITZONE="" PAKET="" ARBEIT=""
  while [ $# -gt 0 ]; do
    case "$1" in
      -h|--hilfe|--help) hilfe; exit 0 ;;
    esac
    [ $# -ge 2 ] || { hilfe >&2; exit 2; }
    case "$1" in
      --umgebung) umgebung=$2; weiter+=("$1" "$2") ;;
      --adresse|--partner|--version) weiter+=("$1" "$2") ;;
      --zeitzone) ZEITZONE=$2 ;;
      --paket) PAKET=$2 ;;
      *) melde "Unbekannte Angabe: $1" >&2; hilfe >&2; exit 2 ;;
    esac
    shift 2
  done
  case "$umgebung" in prod|dev) ;; *) hilfe >&2; exit 2 ;; esac

  pruefe_maschine
  umask 022
  richte_pakete_ein
  setze_zeitzone

  # Auf einer eingerichteten Maschine gilt das Werkzeug, das dort schon läuft; neue Versionen kommen nur über „aktualisieren“.
  local werkzeug="$WERKZEUG"
  if [ ! -x "$werkzeug" ]; then
    ARBEIT=$(mktemp -d /var/tmp/twerp.XXXXXX)
    trap 'rm -rf "$ARBEIT"' EXIT
    hole_paket
    werkzeug="$ARBEIT/release/twerp-betrieb"
  fi
  mkdir -p "$WURZEL"
  "$werkzeug" einrichten "${weiter[@]}"
}

main "$@"
