import { useState } from 'react'
import { fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { formatDate } from '../../lib/datum'
import { neuerSchluessel } from '../../lib/fertigung'
import { useListe, type Listenseite } from '../../lib/listen'
import { zeitpunkt } from '../../lib/protokoll'
import { bestaetige } from '../../lib/rueckfrage'
import { ZUSTAND, ZUSTANDSTON, buchungenUrl, nimmZurueck, stueck, wegtext, type Buchungsart, type Buchungszeile, type Komponente } from '../../lib/werkzeuge'
import { Card } from '../Card'
import { Seitenwahl } from '../Liste'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'
import { Buchungsdialog } from './Buchungsdialog'

const HAUPT: readonly { art: Buchungsart; text: string }[] = [{ art: 'Entnahme', text: 'Entnehmen' }, { art: 'Rueckgabe', text: 'Zurückgeben' }, { art: 'Zugang', text: 'Einlagern' }]
const WEITERE: readonly { art: Buchungsart; text: string }[] = [{ art: 'Umlagerung', text: 'Umlagern' }, { art: 'Bruch', text: 'Gebrochen' }, { art: 'Verschleiss', text: 'Verschlissen' }, { art: 'Schliff', text: 'Schleifen' }, { art: 'Korrektur', text: 'Zählen' }]
const FERTIG: Readonly<Record<Buchungsart, string>> = { Entnahme: 'entnommen', Rueckgabe: 'zurückgegeben', Zugang: 'eingelagert', Umlagerung: 'umgelagert', Bruch: 'als gebrochen gemeldet', Verschleiss: 'als verschlissen gemeldet', Schliff: 'gebucht', Korrektur: 'gezählt' }

/** Wo die Komponente liegt, was sich buchen lässt und was gebucht worden ist. Die Knöpfe sind für die Werkstatt groß. */
export function Bestandskarten({ k, dialog, setDialog, onStand, onNeuLaden, onMeldung }: {
  k: Komponente
  dialog: Buchungsart | null
  setDialog: (art: Buchungsart | null) => void
  onStand: (k: Komponente) => void
  onNeuLaden: () => void
  onMeldung: (m: { tone: 'positive' | 'negative'; title: string; text?: string } | null) => void
}) {
  const darf = useDarf()
  const buchen = darf('werkzeuge.bestand.buchen')
  const zaehlen = darf('werkzeuge.bestand.korrigieren')
  const [seite, setSeite] = useState(1)
  const [stand, setStand] = useState(0)
  const { liste, fehler } = useListe<Listenseite<Buchungszeile>>(buchungenUrl(k.nummer, seite), setSeite, { stand })
  const letzterPlatz = liste?.zeilen.map((b) => (b.nachZustand === 'BeimSchleifer' ? null : b.nach ?? b.von)).find((x) => x) ?? null
  const gebucht = (x: Komponente) => { onStand(x); setSeite(1); setStand((n) => n + 1) }
  const zurueck = async (b: Buchungszeile) => {
    if (!(await bestaetige({ titel: `${b.artText} über ${stueck(b.menge)} zurücknehmen?`, text: `${wegtext(b)}. Der Bestand steht danach wie vorher, beide Zeilen bleiben sichtbar.`, aktion: 'Zurücknehmen', ton: 'normal' }))) return
    try { gebucht(await nimmZurueck(k.nummer, b.id, neuerSchluessel())); onMeldung({ tone: 'positive', title: 'Zurückgenommen.' }) } catch (e) { onMeldung({ tone: 'negative', title: 'Nicht zurückgenommen.', text: fehlertext(e) }); setStand((n) => n + 1) }
  }
  const moeglich = (art: Buchungsart) => (art === 'Korrektur' ? zaehlen : buchen) && !(art === 'Zugang' && k.gesperrt)
  const leer = (art: Buchungsart) => (art === 'Entnahme' || art === 'Umlagerung' || art === 'Schliff') && !k.bestand.some((b) => (art === 'Schliff' ? b.zustand !== 'Neu' && b.zustand !== 'Schrott' : b.zustand !== 'BeimSchleifer'))
  return (
    <>
      <Card title="Bestand" id="card-wz-bestand">
        {k.bestand.length === 0 ? <p className="tw-muted">Es liegt nichts im Lager.</p> : (
          <ul className="tw-list-plain tw-wz-bestand">
            {k.bestand.map((b) => <li key={`${b.lagerortId}${b.zustand}`}><span className="tw-wz-ort">{b.lagerort}</span><StatusBadge tone={ZUSTANDSTON[b.zustand]}>{ZUSTAND[b.zustand]}</StatusBadge><strong className="tw-wz-menge">{stueck(b.menge)}</strong></li>)}
          </ul>
        )}
        {k.bestellt > 0 ? <p className="tw-caption">{`${stueck(k.bestellt)} bestellt${k.bestelltAm ? ` am ${formatDate(k.bestelltAm)}` : ''}`}</p> : null}
        {buchen || zaehlen ? (
          <div className="tw-wz-aktionen">
            {buchen ? <div className="tw-rm-knoepfe" role="group" aria-label="Buchen">{HAUPT.filter((x) => moeglich(x.art)).map(({ art, text }) => <button key={art} type="button" className="tw-btn tw-rm-knopf" disabled={leer(art)} onClick={() => { onMeldung(null); setDialog(art) }}>{text}</button>)}</div> : null}
            <div className="tw-fa-schalter" role="group" aria-label="Weitere Buchungen">{WEITERE.filter((x) => moeglich(x.art)).map(({ art, text }) => <button key={art} type="button" className="tw-btn" disabled={leer(art)} onClick={() => { onMeldung(null); setDialog(art) }}>{text}</button>)}</div>
          </div>
        ) : null}
      </Card>
      <Card title="Buchungen" id="card-wz-buchungen">
        {fehler ? <MessageStrip tone="negative" title="Buchungen nicht geladen.">{fehler}</MessageStrip> : null}
        {liste?.zeilen.length === 0 ? <p className="tw-muted">Noch nichts gebucht.</p> : (
          <ul className="tw-list-plain tw-wz-verlauf">
            {liste?.zeilen.map((b) => (
              <li key={b.id} data-storniert={b.zurueckgenommen || b.istRuecknahme || undefined}>
                <span><strong>{`${b.istRuecknahme ? 'Zurückgenommen: ' : ''}${b.artText}, ${stueck(b.menge)}`}</strong>{b.zurueckgenommen ? <> <StatusBadge tone="neutral">zurückgenommen</StatusBadge></> : null}
                  <span className="tw-caption tw-vo-unten">{[wegtext(b), b.bezug ? `für ${b.bezug.text}` : null, b.bemerkung].filter(Boolean).join(' · ')}</span><span className="tw-caption tw-vo-unten">{[zeitpunkt(b.zeit), b.person].filter(Boolean).join(' ')}</span></span>
                {b.zuruecknehmbar ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${b.artText} vom ${zeitpunkt(b.zeit)} zurücknehmen`} onClick={() => void zurueck(b)}>Zurücknehmen</button> : null}
              </li>
            ))}
          </ul>
        )}
        <Seitenwahl liste={liste} onSeite={setSeite} />
      </Card>
      {dialog ? (
        <Buchungsdialog key={dialog} k={k} art={dialog} letzterPlatz={letzterPlatz} onAbbruch={() => setDialog(null)} onStand={onNeuLaden}
          onGebucht={(x, menge) => { gebucht(x); setDialog(null); onMeldung({ tone: 'positive', title: `${stueck(menge)} ${FERTIG[dialog]}.`, text: x.bestellvorschlag > 0 ? 'Der Meldebestand ist erreicht, das Werkzeug steht jetzt zum Nachbestellen an.' : undefined }) }} />
      ) : null}
    </>
  )
}
