# Welle 9: Pressplatte, Spanner, Lagerplatten (Notiz)

Stand 24.12.2026. Fachlich maßgeblich: [Verschnittplan](konzepte/verschnittplan.md) Abschnitte 2.1, 2.3, 2.7, 3 und 8, [Pressen](konzepte/pressen.md) Abschnitt 7.

**Gebaut:** Besäumrand an der Pressform und in OMB2; Klemmrand an der Säge und in OMB2; KA31 füllt Pressplatten mit Lagerplatten auf; Zeichnung, Schnittfolge und Druck mit
Spanner, Lagerplatten und Flächentabelle; geteilter Abfall bei der Übernahme. Dazu vier Funde aus der AV: eine Nummerierung mit lückenlosem „Von“ und „Ergibt“, eigenes Reststück
zuerst, keine falsche Meldung bei sehr kleinen Teilen, Säge auf dem Druck.

**Annahmen zum Bestätigen**

- Besäumrand 15 mm je Seite; Klemmrand ohne Säge 150 mm.
- Aufgefüllt wird nur mit Lagerplatten in fertiger Dicke: gehobelt nach dem Hobeln, sonst pressblank.
- Lagerplatten zählen bei der Empfehlung zwischen den Formaten nicht mit.
- Haben mehrere Artikel dasselbe Format, wird die kleinste Artikelnummer genommen.

**Bestehende Installationen**

- Testdatenpakete ergänzen nur. Schon angelegte Beispielformen (6100 und 4100 × 2080) und die Säge 6101 bleiben, wie sie sind: Die Maße in CF02 auf 6140 bzw. 4140 und den
  Klemmrand in CR02 auf 120 mm bei Bedarf von Hand setzen. Bis dahin gilt für 6101 die Vorgabe von 150 mm.
- Verschnittpläne werden nicht gespeichert; in Kalkulationen übernommene Werte bleiben unverändert.
- Migrationen: `Pressplan` (`ressourcen`) und `Pressvorgaben` (`material`), nur neue Spalten.

**Offen**

- Mit und ohne Spanner nennt KA31 die Stückzahl nur, wenn der Plan ein einziges Maß hat; bei mehreren steht nur der Hinweis.
- Einlagerungsaufträge und erwarteter Zugang sind Konzept (Verschnittplan Abschnitt 8) und brauchen `lager` und `fertigung`.
