#!/usr/bin/env bash
# Befehl, der aus dem Netz lädt, mit knapper Frist und einem Neuversuch: Auf den Läufern von GitHub bleibt so etwas selten einfach stehen.
#   bash tools/netz.sh <Sekunden für den ersten Versuch> <befehl …>     der zweite darf dreimal so lange dauern
frist=$1
shift
timeout --kill-after=10 "$frist" "$@" && exit 0
echo "::warning title=Neuversuch::$* ist gescheitert oder brauchte länger als $frist s."
exec timeout --kill-after=10 "$((frist * 3))" "$@"
