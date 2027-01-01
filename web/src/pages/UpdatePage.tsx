import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Updateschritte } from '../components/Updateschritte'
import { ApiError, fehlertext } from '../lib/api'
import { hrefFor } from '../lib/router'
import {
  einstellungenSichern, ERGEBNIS, getUpdateseite, hinweisAktualisieren, restzeit, sicherungswarnung, updateAbbrechen, updateStarten, useJetzt, versionenPruefen, VORLAUF_MAX, zeit, zertifikatwarnung,
  type Updatelauf, type Updateseite, type Updateversion,
} from '../lib/update'

const NAME = { prod: 'Produktiv', dev: 'Entwicklung' } as const

interface Meldung { tone: Tone; title: string; text: string }

/** Nach „Jetzt prüfen“ so lange auf eine Antwort des Betriebsdienstes warten. */
const PRUEFZEIT_MS = 45_000

/** Was „Jetzt prüfen“ ergeben hat. */
function pruefergebnis(seite: Updateseite): Meldung {
  const neueste = seite.versionen[0]
  if (seite.prueffehler) return { tone: 'warning', title: 'Prüfung ohne Ergebnis.', text: 'Der Grund steht bei den Versionen.' }
  return neueste
    ? { tone: 'information', title: `Neue Version ${neueste.version} verfügbar.`, text: `Installiert ist ${seite.installiert}.` }
    : { tone: 'positive', title: 'Auf dem neuesten Stand.', text: `Version ${seite.installiert} ist die neueste.` }
}

/** Update (SPAM), nur für Systemverwalter: Versionen prüfen, Update mit Vorlauf starten, Fortschritt und Protokoll. */
export function UpdatePage() {
  const [seite, setSeite] = useState<Updateseite | null>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [starten, setStarten] = useState<Updateversion | null>(null)
  /** „Jetzt prüfen“ läuft: Versuch, der vorher galt, und Ende der Wartezeit. */
  const [pruefung, setPruefung] = useState<{ vorher: string | null; bis: number } | null>(null)
  /** Abweichung zur Serverzeit für den Countdown. */
  const [uhr, setUhr] = useState(0)

  const laden = useCallback((signal?: AbortSignal) => getUpdateseite(signal).then(
    (neu) => {
      setUhr(Date.parse(neu.jetzt) - Date.now())
      setSeite(neu)
    },
    (e: unknown) => {
      // Während des Neustarts antwortet niemand; das zeigt der Hinweis über der Seite (components/Updatehinweis).
      if (!signal?.aborted && !(e instanceof ApiError && (e.status === 0 || e.status >= 502))) setMeldung({ tone: 'negative', title: 'Seite nicht geladen.', text: fehlertext(e) })
    }), [])

  // Beantwortet ist die Prüfung, sobald der Betriebsdienst einen neueren Versuch meldet.
  const prueft = pruefung !== null && (seite?.pruefversuch ?? null) === pruefung.vorher
  if (pruefung && !prueft && seite) {
    setPruefung(null)
    setMeldung(pruefergebnis(seite))
  }
  const lebhaft = prueft || seite?.lauf != null
  useEffect(() => {
    const ctrl = new AbortController()
    void laden(ctrl.signal)
    const t = setInterval(() => void laden(ctrl.signal), lebhaft ? 2_000 : 30_000)
    return () => { ctrl.abort(); clearInterval(t) }
  }, [laden, lebhaft])

  useEffect(() => {
    if (!pruefung || !prueft) return
    const t = setTimeout(() => {
      setPruefung(null)
      setMeldung({ tone: 'warning', title: 'Keine Antwort.', text: 'Der Betriebsdienst hat die Prüfung noch nicht erledigt. Bitte in einer Minute noch einmal versuchen.' })
    }, Math.max(0, pruefung.bis - Date.now()))
    return () => clearTimeout(t)
  }, [pruefung, prueft])

  const versuche = async (titel: string, aktion: () => Promise<void>) => {
    setMeldung(null)
    try {
      await aktion()
    } catch (e) {
      setMeldung({ tone: 'negative', title: titel, text: fehlertext(e) })
    }
    await laden()
  }
  const pruefen = () => versuche('Prüfung nicht möglich.', async () => {
    await versionenPruefen()
    setPruefung({ vorher: seite?.pruefversuch ?? null, bis: Date.now() + PRUEFZEIT_MS })
  })
  const abbrechen = () => versuche('Abbrechen nicht möglich.', async () => {
    await updateAbbrechen()
    hinweisAktualisieren()
    setMeldung({ tone: 'positive', title: 'Update abgebrochen.', text: 'Es wurde nichts geändert; der Hinweis bei allen Benutzern verschwindet.' })
  })

  const letzter = seite?.protokoll[0]
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Update</h1>
          <p className="tw-objhead-sub"><span className="tw-mono">SPAM</span> · Neue Versionen prüfen und einspielen, nur für Systemverwalter · <a className="tw-link" href={hrefFor({ page: 'module' })}>Installierte Module</a></p>
        </div>
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          {seite === null ? (meldung ? null : <p className="tw-muted">Stand wird geladen …</p>) : (
            <>
              <Dienstzustand seite={seite} />
              <Sicherungswarnung seite={seite} />
              <Zertifikatwarnung seite={seite} />
              {seite.lauf ? <Laufkarte lauf={seite.lauf} uhr={uhr} onAbbrechen={() => void abbrechen()} /> : null}
              {!seite.lauf && letzter?.status === 'rueckfall' ? (
                <MessageStrip tone="negative" title={`Das Update auf ${letzter.auf} ist gescheitert.`}>
                  Die vorige Version {letzter.von} läuft wieder, die Datenbank ist auf dem Stand von vor dem Update. Grund: {letzter.grund ?? 'unbekannt'}
                </MessageStrip>
              ) : null}
              <Versionen seite={seite} prueft={prueft} onPruefen={() => void pruefen()} onStarten={setStarten} />
              <Protokoll eintraege={seite.protokoll} />
            </>
          )}
        </div>
        {seite ? (
          <div className="tw-col-side">
            <Umgebungen seite={seite} />
            <Nachtsicherung seite={seite} />
            <Zertifikatkarte seite={seite} />
            <Einstellungen key={`${seite.taeglichPruefen}-${seite.vorlaufMinuten}`} seite={seite} onMeldung={setMeldung} onGesichert={() => void laden()} />
          </div>
        ) : null}
      </div>
      {starten && seite ? (
        <Startdialog version={starten} seite={seite} onAbbruch={() => setStarten(null)}
          onGestartet={() => { setStarten(null); setMeldung(null); hinweisAktualisieren(); void laden() }} />
      ) : null}
    </div>
  )
}

/** Was fehlt, bis Updates hier gehen; ohne Beanstandung nichts. */
function Dienstzustand({ seite }: { seite: Updateseite }) {
  const [kopiert, setKopiert] = useState(false)
  // Der Befehl verrät das System des Servers; der Browser kann auf einem ganz anderen laufen.
  const server = seite.einrichtungsbefehl !== null && !seite.einrichtungsbefehl.startsWith('&')
  switch (seite.dienst) {
    case 'bereit': return seite.stoerung
      ? <MessageStrip tone="negative" title="Updates sind gerade nicht möglich.">{seite.stoerung}</MessageStrip>
      : seite.startsperre ? <MessageStrip tone="warning" title="Nur ansehen.">{seite.startsperre}</MessageStrip> : null
    case 'antwortetNicht': return (
      <MessageStrip tone="negative" title="Der Betriebsdienst antwortet nicht.">
        {seite.einrichtungsbefehl
          ? <>Auf dem Server als root (<code>su -</code> oder <code>sudo -i</code>) neu starten: <code>{seite.einrichtungsbefehl}</code></>
          : 'Auf dem Rechner mit TW-ERP in der Windows-Diensteverwaltung den Dienst „TW-ERP Betriebsdienst (Updates)“ (TwErp-Betrieb) starten.'}
      </MessageStrip>
    )
    case 'nichtUnterstuetzt': return (
      <MessageStrip tone="information" title="Auf dieser Plattform noch nicht verfügbar.">Updates laufen hier weiter über das Betriebswerkzeug twerp-betrieb auf dem Server.</MessageStrip>
    )
    case 'keineInstallation': return (
      <MessageStrip tone="information" title="Keine eingerichtete Installation.">Diese Instanz läuft als Entwicklung oder Testversion. Updates über die Oberfläche gibt es nur für Umgebungen, die mit twerp-betrieb eingerichtet sind.</MessageStrip>
    )
    case 'fehlt': return (
      <Card title="Einmalige Einrichtung" id="card-einrichtung">
        <p>TW-ERP selbst darf keine Programme austauschen. Das übernimmt ein eigener kleiner {server ? 'Dienst' : 'Windows-Dienst'}, der Betriebsdienst. Er wird einmal eingerichtet und gilt dann für beide Umgebungen:</p>
        <ol className="tw-punkte">
          <li>{server ? 'Am Server anmelden, zum Beispiel mit ssh, und zu root wechseln (su - oder sudo -i).' : 'Auf dem Rechner mit TW-ERP im Startmenü „PowerShell“ suchen, mit der rechten Maustaste „Als Administrator ausführen“.'}</li>
          <li>Diesen Befehl einfügen und mit Enter starten:</li>
        </ol>
        <pre className="tw-befehl" tabIndex={0} aria-label="Einrichtungsbefehl">{seite.einrichtungsbefehl}</pre>
        <div className="tw-form-row">
          <button type="button" className="tw-btn" onClick={() => { void navigator.clipboard.writeText(seite.einrichtungsbefehl ?? '').then(() => setKopiert(true), () => setKopiert(false)) }}>Befehl kopieren</button>
          <span role="status" className="tw-caption">{kopiert ? 'Kopiert.' : ''}</span>
        </div>
        <p className="tw-caption tw-card-note">Danach erscheint hier nach wenigen Sekunden die Versionsliste; TW-ERP muss dafür nicht neu starten.</p>
      </Card>
    )
  }
}

/** Nächtliche Sicherung gescheitert, ausgefallen oder nie gelaufen: Der Befehl holt sie nach und nennt, wenn es nicht geht, den Grund. */
function Sicherungswarnung({ seite }: { seite: Updateseite }) {
  const warnung = sicherungswarnung(seite.sicherung)
  if (!warnung) return null
  return (
    <MessageStrip tone="warning" title={warnung.titel}>
      {warnung.text} Jetzt nachholen, auf dem Server als root (<code>su -</code> oder <code>sudo -i</code>): <code>twerp-betrieb sichern --umgebung {seite.umgebung} --naechtlich</code>. Gelingt es nicht, nennt der Befehl den Grund.
    </MessageStrip>
  )
}

/** Der Befehl verlängert sofort oder nennt den Grund, warum es nicht geht. */
function Zertifikatwarnung({ seite }: { seite: Updateseite }) {
  const warnung = zertifikatwarnung(seite.zertifikat)
  if (!warnung) return null
  return (
    <MessageStrip tone="warning" title={warnung.titel}>
      {warnung.text} Jetzt verlängern, auf dem Server als root (<code>su -</code> oder <code>sudo -i</code>): <code>twerp-betrieb zertifikat --umgebung {seite.umgebung}</code>. Gelingt es nicht, nennt der Befehl den Grund.
    </MessageStrip>
  )
}

/** Nur mit öffentlichem Zertifikat; die eigene Zertifizierungsstelle erneuert sich ohne Zutun. */
function Zertifikatkarte({ seite }: { seite: Updateseite }) {
  if (!seite.zertifikat) return null
  return (
    <Card title="Zertifikat" id="card-zertifikat">
      <dl className="tw-werte">
        <div><dt>Gültig bis</dt><dd>{zeit(seite.zertifikat.gueltigBis)}</dd></div>
      </dl>
      {seite.zertifikat.warnung ? null : <p className="tw-caption">Es wird rechtzeitig von selbst verlängert.</p>}
    </Card>
  )
}

/** Ohne Auskunft des Betriebsdienstes fehlt die Karte, statt etwas zu behaupten. */
function Nachtsicherung({ seite }: { seite: Updateseite }) {
  if (!seite.sicherung) return null
  const { zuletzt, warnung } = seite.sicherung
  return (
    <Card title="Nächtliche Sicherung" id="card-sicherung">
      <dl className="tw-werte">
        <div><dt>Letzte gute</dt><dd>{zuletzt ? zeit(zuletzt) : 'noch keine'}</dd></div>
      </dl>
      {!zuletzt && !warnung ? <p className="tw-caption">Die erste läuft in der kommenden Nacht.</p> : null}
    </Card>
  )
}

function Laufkarte({ lauf, uhr, onAbbrechen }: { lauf: Updatelauf; uhr: number; onAbbrechen: () => void }) {
  const jetzt = useJetzt(lauf.status === 'geplant')
  return (
    <Card title={`Update auf ${lauf.auf}`} id="card-lauf"
      actions={lauf.status === 'geplant' ? <button type="button" className="tw-btn tw-btn-negative" onClick={onAbbrechen}>Update abbrechen</button> : undefined}>
      <p>
        {lauf.status === 'geplant' ? <>Startet <strong>{restzeit(lauf.faelligAm, jetzt + uhr)}</strong> ({zeit(lauf.faelligAm)}). Alle angemeldeten Benutzer sehen den Hinweis; bis zum Start lässt es sich abbrechen.</>
          : lauf.schritt === null ? 'Übergeben an den Betriebsdienst …' : 'Läuft; Abbrechen ist nicht mehr möglich.'}
      </p>
      <Updateschritte schritt={lauf.schritt} />
      <p className="tw-caption tw-card-note">Von {lauf.von}, beauftragt von {lauf.benutzer} am {zeit(lauf.angelegtAm)}.</p>
    </Card>
  )
}

function Versionen({ seite, prueft, onPruefen, onStarten }: { seite: Updateseite; prueft: boolean; onPruefen: () => void; onStarten: (v: Updateversion) => void }) {
  const bereit = seite.dienst === 'bereit'
  const neueste = seite.versionen[0]
  return (
    <Card title="Versionen" id="card-versionen"
      actions={<button type="button" className="tw-btn" disabled={!bereit || prueft} onClick={onPruefen}>{prueft ? 'Wird geprüft …' : 'Jetzt prüfen'}</button>}>
      <dl className="tw-werte">
        <div><dt>Installiert</dt><dd className="tw-mono">{seite.installiert}</dd></div>
        <div><dt>Neueste veröffentlichte</dt><dd className="tw-mono">{neueste?.version ?? (seite.geprueft ? seite.installiert : '–')}</dd></div>
        <div><dt>Zuletzt geprüft</dt><dd>{seite.geprueft ? zeit(seite.geprueft) : 'noch nie'}</dd></div>
      </dl>
      {prueft ? <p role="status">Es wird geprüft, ob es neue Versionen gibt …</p> : null}
      {seite.prueffehler ? (
        <MessageStrip tone="warning" title="Neue Versionen ließen sich nicht abfragen.">
          {seite.prueffehler} {seite.geprueft ? `Angezeigt wird der Stand vom ${zeit(seite.geprueft)}.` : ''}
        </MessageStrip>
      ) : null}
      {seite.geprueft && !neueste && !prueft ? <p role="status">Diese Umgebung ist auf dem neuesten Stand.</p> : null}
      <ul className="tw-list-plain" aria-label="Neuere Versionen">
        {seite.versionen.map((v) => <Version key={v.version} v={v} gesperrt={!bereit || seite.startsperre !== null || seite.lauf !== null} onStarten={onStarten} />)}
      </ul>
    </Card>
  )
}

function Version({ v, gesperrt, onStarten }: { v: Updateversion; gesperrt: boolean; onStarten: (v: Updateversion) => void }) {
  const id = `version-${v.version}`
  return (
    <li className="tw-updateversion">
      <div className="tw-updateversion-kopf">
        <h3 id={id} className="tw-updateversion-titel">Version {v.version}</h3>
        <StatusBadge tone={v.kandidat ? 'information' : 'positive'}>{v.kandidat ? 'Vorabversion' : 'Freigegeben'}</StatusBadge>
        <span className="tw-caption">{v.datum ? `veröffentlicht am ${zeit(v.datum)}` : ''}</span>
        <button type="button" className="tw-btn tw-btn-emphasized" disabled={gesperrt || v.sperrgrund !== null} aria-describedby={v.sperrgrund ? `${id}-grund` : undefined}
          onClick={() => onStarten(v)}>{v.version} einspielen …</button>
      </div>
      {v.sperrgrund ? <p id={`${id}-grund`} className="tw-updateversion-grund">Gesperrt: {v.sperrgrund}</p> : null}
      {v.aenderungen.length > 0 ? (
        <details>
          <summary>{v.aenderungen.length === 1 ? '1 Änderung' : `${v.aenderungen.length} Änderungen`}</summary>
          <ul className="tw-punkte">{v.aenderungen.map((a, i) => <li key={i}>{a}</li>)}</ul>
        </details>
      ) : <p className="tw-caption">Ohne Angaben zu Änderungen.</p>}
    </li>
  )
}

function Umgebungen({ seite }: { seite: Updateseite }) {
  const andere = seite.umgebungen.find((u) => u.kennung !== seite.umgebung)
  return (
    <Card title="Umgebungen" id="card-umgebungen">
      {seite.umgebungen.length === 0 ? <p className="tw-muted">Stand unbekannt, solange der Betriebsdienst nicht antwortet.</p> : (
        <table className="tw-table" aria-labelledby="card-umgebungen">
          <thead><tr><th scope="col">Umgebung</th><th scope="col">Aktiv</th><th scope="col">Vorher</th></tr></thead>
          <tbody>
            {seite.umgebungen.map((u) => (
              <tr key={u.kennung} aria-current={u.kennung === seite.umgebung ? 'true' : undefined}>
                <td>{NAME[u.kennung]}{u.kennung === seite.umgebung ? <span className="tw-caption"> diese hier</span> : null}</td>
                <td className="tw-mono">{u.aktiv ?? '–'}</td>
                <td className="tw-mono">{u.vorher ?? '–'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <p className="tw-caption tw-card-note">
        {seite.umgebung === 'prod'
          ? 'Neue Versionen laufen immer zuerst in der Entwicklungsumgebung. Erst danach lassen sie sich hier einspielen.'
          : andere ? 'Was hier erfolgreich läuft, lässt sich danach in der Produktivumgebung einspielen. Dafür dort anmelden.' : 'Jede Umgebung wird in ihrer eigenen Oberfläche aktualisiert.'}
        {seite.dienstversion ? ` Betriebsdienst: ${seite.dienstversion}.` : ''}
      </p>
    </Card>
  )
}

function Einstellungen({ seite, onMeldung, onGesichert }: { seite: Updateseite; onMeldung: (m: Meldung) => void; onGesichert: () => void }) {
  const [taeglich, setTaeglich] = useState(seite.taeglichPruefen)
  const [vorlauf, setVorlauf] = useState(String(seite.vorlaufMinuten))
  const [fehler, setFehler] = useState<string | null>(null)
  const sichern = async (e: FormEvent) => {
    e.preventDefault()
    const minuten = minutenAus(vorlauf)
    if (minuten === null) { setFehler(VORLAUFREGEL); return }
    try {
      await einstellungenSichern({ taeglichPruefen: taeglich, vorlaufMinuten: minuten })
      setFehler(null)
      onMeldung({ tone: 'positive', title: 'Einstellungen gesichert.', text: '' })
      onGesichert()
    } catch (err) {
      onMeldung({ tone: 'negative', title: 'Einstellungen nicht gesichert.', text: fehlertext(err) })
    }
  }
  return (
    <Card title="Einstellungen" id="card-einstellungen">
      <form className="tw-form" noValidate onSubmit={(e) => void sichern(e)}>
        <label className="tw-check">
          <input type="checkbox" checked={taeglich} onChange={(e) => setTaeglich(e.target.checked)} />
          Einmal täglich nach neuen Versionen sehen
        </label>
        <p className="tw-caption">Abgefragt wird nur die Liste der veröffentlichten Versionen; über Betrieb und Benutzer wird nichts gesendet. Eingespielt wird nie von selbst.</p>
        <Field id="up-vorlauf" label="Vorlauf für Benutzer" unit="min" number error={fehler}>
          <input id="up-vorlauf" className="tw-input" inputMode="numeric" autoComplete="off" value={vorlauf} onChange={(e) => setVorlauf(e.target.value)} {...fieldAria('up-vorlauf', fehler)} />
        </Field>
        <div><button type="submit" className="tw-btn">Einstellungen sichern</button></div>
      </form>
    </Card>
  )
}

const VORLAUFREGEL = `Ganze Minuten zwischen 0 und ${VORLAUF_MAX} angeben.`
const minutenAus = (eingabe: string): number | null => {
  const n = /^\d{1,3}$/.test(eingabe.trim()) ? Number(eingabe) : NaN
  return n <= VORLAUF_MAX ? n : null
}

function Startdialog({ version, seite, onAbbruch, onGestartet }: { version: Updateversion; seite: Updateseite; onAbbruch: () => void; onGestartet: () => void }) {
  const [vorlauf, setVorlauf] = useState(String(seite.vorlaufMinuten))
  const [passwort, setPasswort] = useState('')
  const [felder, setFelder] = useState<Record<string, string>>({})
  const [fehler, setFehler] = useState<string | null>(null)
  const [arbeitet, setArbeitet] = useState(false)
  const starten = async (e: FormEvent) => {
    e.preventDefault()
    const minuten = minutenAus(vorlauf)
    const neu: Record<string, string> = {}
    if (minuten === null) neu.vorlaufMinuten = VORLAUFREGEL
    if (!passwort) neu.passwort = 'Passwort angeben.'
    setFelder(neu)
    setFehler(null)
    if (minuten === null || !passwort) { document.getElementById(minuten === null ? 'us-vorlauf' : 'us-passwort')?.focus(); return }
    setArbeitet(true)
    try {
      await updateStarten({ version: version.version, vorlaufMinuten: minuten, passwort })
      onGestartet()
    } catch (err) {
      const f = err instanceof ApiError ? err.fields : {}
      setPasswort('')
      setFelder(f)
      if (Object.keys(f).length === 0) setFehler(fehlertext(err))
      setArbeitet(false)
      document.getElementById('us-passwort')?.focus()
    }
  }
  const wo = seite.umgebung ? NAME[seite.umgebung] : ''
  return (
    <Dialog id="updatestart" titel={`${version.version} in ${wo} einspielen?`}
      text={`${seite.installiert} → ${version.version}. Vorher sichert TW-ERP die Datenbank; klappt etwas nicht, läuft die vorige Version weiter. Während des Updates kann niemand arbeiten.`}
      onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => void starten(e)}>
        {fehler ? <MessageStrip tone="negative" title="Nicht gestartet.">{fehler}</MessageStrip> : null}
        <Field id="us-vorlauf" label="Vorlauf für angemeldete Benutzer" unit="min" number required error={felder.vorlaufMinuten} hint="Alle sehen gleich den Hinweis zu sichern. 0 = Start in einer halben Minute.">
          <input id="us-vorlauf" className="tw-input" inputMode="numeric" autoComplete="off" data-startfokus value={vorlauf} onChange={(e) => setVorlauf(e.target.value)}
            {...fieldAria('us-vorlauf', felder.vorlaufMinuten, 'hint')} />
        </Field>
        <Field id="us-passwort" label="Ihr Passwort zur Bestätigung" required error={felder.passwort}>
          <input id="us-passwort" type="password" className="tw-input" autoComplete="current-password" aria-required="true" value={passwort} onChange={(e) => setPasswort(e.target.value)}
            {...fieldAria('us-passwort', felder.passwort)} />
        </Field>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>Update starten</button>
        </div>
      </form>
    </Dialog>
  )
}

function Protokoll({ eintraege }: { eintraege: Updatelauf[] }) {
  return (
    <Card title="Protokoll" id="card-protokoll">
      {eintraege.length === 0 ? <p className="tw-muted">Noch kein Update über die Oberfläche.</p> : (
        <table className="tw-table" aria-labelledby="card-protokoll">
          <thead><tr><th scope="col">Zeit</th><th scope="col">Von</th><th scope="col">Auf</th><th scope="col">Benutzer</th><th scope="col">Ergebnis</th></tr></thead>
          <tbody>
            {eintraege.map((l) => (
              <tr key={l.id}>
                <td>{zeit(l.beendetAm ?? l.angelegtAm)}</td>
                <td className="tw-mono">{l.von}</td>
                <td className="tw-mono">{l.auf}</td>
                <td>{l.benutzer}</td>
                <td className="tw-cell-wrap"><StatusBadge tone={ERGEBNIS[l.status].ton}>{ERGEBNIS[l.status].text}</StatusBadge>{l.grund ? <span className="tw-caption"> {l.grund}</span> : null}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Card>
  )
}
