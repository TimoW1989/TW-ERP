# ShellBar

Die Kopfleiste über jeder Büro-Anwendung: Produktname, Mandant, Transaktionscode, Suche und Benutzer.

- **Immer da**, immer gleich hoch (`--shell-height`), immer in `--shell`. Keine Anwendung färbt sie um.
- **Transaktionscode-Feld** in Monoschrift: `/nKA01` öffnet die Anwendung im selben Fenster, `/oKA01` in einem neuen. Enter führt aus. Die Anwendung übergibt `onTcode` und entscheidet, was der Code öffnet.
- **Demomandant:** `demo` setzt das Kennzeichen DEMO in `--warning`. Im Demomandanten ist es Pflicht, damit niemand Beispieldaten für echte hält.
- Der Verbraucher liefert Mandant, Benutzerkürzel und die Navigation hinter `onTcode`.
