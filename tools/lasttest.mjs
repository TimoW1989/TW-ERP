// Lasttest von Hand (nicht Teil von test:all): großer Bestand in einem eigenen Schemapräfix der Entwicklungsdatenbank, dann
// Antwortzeiten je Endpunkt und ein Büro-Mix mit virtuellen Benutzern. Beschreibung: docs/TESTSTRATEGIE.md „Lasttest“.
//   node tools/lasttest.mjs anlegen                       50.000 Artikel, 50.000 Chargen, 20.000 Kalkulationen à 5 Arbeitsgängen
//   node tools/lasttest.mjs messen [--vu 100,400] [--dauer 60]
//   node tools/lasttest.mjs sql <datei.sql>               z. B. EXPLAIN ANALYZE; {p} wird durch das Präfix ersetzt
//   node tools/lasttest.mjs aufraeumen                    löscht nur die Schemas mit diesem Präfix
// Weitere Schalter: --exe <TwErp.Host.exe> (anderer Stand, z. B. zum Vergleich), --anzahl 50000 (kleinerer Bestand).
// Vorher `dotnet build TwErp.slnx -c Release`. Die Verbindung kommt aus TWERP_TEST_DB oder den User Secrets und wird nie ausgegeben.
import { spawn } from 'node:child_process'
import fs from 'node:fs'
import http from 'node:http'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { aufraeumen, sql as fuehreAus, verbindung } from './datenbank.mjs'

const PRAEFIX = 'lasttest_'
const PORT = 5091
const wurzel = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const win = process.platform === 'win32'
const K = '/api/kalkulation'
const M = '/api/material'
/** Demobenutzer des Mandanten 900 (LIESMICH der Testversion). */
const BENUTZER = [['demo.admin', 'Demo-Admin-900!'], ['demo.kalkulator', 'Demo-Kalkulator-900!'], ['demo.av', 'Demo-AV-900-Plan!']]

const schalter = (name, vorgabe) => { const i = process.argv.indexOf(`--${name}`); return i > 0 ? process.argv[i + 1] : vorgabe }
const ANZAHL = Number(schalter('anzahl', '50000'))
const KALKULATIONEN = Math.round(ANZAHL * 0.4)
const rnd = (n) => Math.floor(Math.random() * n)
const schlaf = (ms) => new Promise((r) => setTimeout(r, ms))
const lt = (n) => `LT${String(n).padStart(7, '0')}`

const sql = (text) => fuehreAus(text.replaceAll('{p}', PRAEFIX))

async function mitHost(arbeit) {
  const exe = path.resolve(schalter('exe', path.join(wurzel, `src/Host/TwErp.Host/bin/Release/net10.0/TwErp.Host${win ? '.exe' : ''}`)))
  const t = Date.now()
  // Production wie im Betrieb (Protokoll, Komprimierung), aber mit Demodaten als Vorlage für den Bestand.
  const host = spawn(exe, ['--urls', `http://localhost:${PORT}`], {
    cwd: path.dirname(exe), stdio: ['ignore', 'pipe', 'pipe'],
    env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Production', ConnectionStrings__TwErp: verbindung(), Datenbank__SchemaPraefix: PRAEFIX, Datenbank__MigrationBeimStart: 'true',
      Datenbank__DemoBeimStart: 'true', Anmeldung__AnmeldungenJeMinute: '0', Umgebung__Kennung: '' },
  })
  let protokoll = 0
  let ende = ''
  const merken = (d) => { protokoll += d.length; ende = (ende + d).slice(-2000) }
  host.stdout.on('data', merken)
  host.stderr.on('data', merken)
  try {
    for (let i = 0; ; i++) {
      if (host.exitCode !== null || i > 600) throw new Error(`Host startet nicht:\n${ende}`)
      if ((await anfrage(null, 'GET', '/health')).status === 200) break
      await schlaf(500)
    }
    console.log(`Host bereit nach ${((Date.now() - t) / 1000).toFixed(1)} s (mit Migration)`)
    const ergebnis = await arbeit(host.pid)
    console.log(`Protokoll des Hosts: ${(protokoll / 1024).toFixed(0)} KB`)
    return ergebnis
  } finally {
    host.kill()
  }
}

const agent = new http.Agent({ keepAlive: true, maxSockets: 1000 })
/** Eine Anfrage; gezählt werden die übertragenen Bytes (komprimiert, wenn der Server es anbietet). */
function anfrage(sitzung, method, pfad, body, lesen = false) {
  return new Promise((fertig) => {
    const t = performance.now()
    const daten = body ? JSON.stringify(body) : null
    const kopf = { cookie: sitzung?.cookie ?? '', 'X-TW-Anfrage': '1', ...(lesen ? {} : { 'accept-encoding': 'gzip, br' }), ...(daten ? { 'content-type': 'application/json', 'content-length': Buffer.byteLength(daten) } : {}) }
    const r = http.request({ host: '127.0.0.1', port: PORT, agent, method, path: pfad, headers: kopf, timeout: 60000 }, (a) => {
      const cookies = a.headers['set-cookie']
      if (cookies && sitzung) sitzung.cookie = cookies.map((x) => x.split(';')[0]).join('; ')
      let bytes = 0
      const teile = []
      a.on('data', (d) => { bytes += d.length; if (lesen) teile.push(d) })
      a.on('end', () => {
        const ms = performance.now() - t
        let json = null
        if (lesen && a.statusCode < 300) try { json = JSON.parse(Buffer.concat(teile).toString()) } catch { /* leere Antwort */ }
        fertig({ status: a.statusCode, ms, bytes, json })
      })
    })
    r.on('timeout', () => r.destroy(new Error('Zeit')))
    r.on('error', () => fertig({ status: -1, ms: performance.now() - t, bytes: 0, json: null }))
    if (daten) r.write(daten)
    r.end()
  })
}

const quantil = (sortiert, p) => (sortiert.length ? sortiert[Math.min(sortiert.length - 1, Math.floor(sortiert.length * p))] : 0)
function zeile(name, messungen) {
  const ms = messungen.map((m) => m.ms).sort((a, b) => a - b)
  const fehler = messungen.filter((m) => m.status < 200 || m.status >= 400).length
  const kb = messungen.reduce((s, m) => s + m.bytes, 0) / messungen.length / 1024
  console.log(`  ${name.padEnd(38)} n=${String(messungen.length).padStart(6)}  Median ${quantil(ms, 0.5).toFixed(0).padStart(5)} ms  95 % ${quantil(ms, 0.95).toFixed(0).padStart(5)} ms  max ${(ms.at(-1) ?? 0).toFixed(0).padStart(5)} ms  ${kb.toFixed(1).padStart(8)} KB${fehler ? `  FEHLER ${fehler}` : ''}`)
}

async function anmelden() {
  const sitzungen = []
  for (const [anmeldename, passwort] of BENUTZER) {
    const s = { cookie: '' }
    const r = await anfrage(s, 'POST', '/api/system/anmeldung', { anmeldename, passwort, mandant: '900' })
    if (r.status >= 300) throw new Error(`Anmeldung ${anmeldename}: ${r.status}`)
    sitzungen.push(s)
  }
  return sitzungen
}

/** Erste Zeile einer Liste; ältere Stände liefern ein Array statt einer Seite. */
const erste = (json) => (Array.isArray(json) ? json : json?.zeilen)?.[0]

const EINZELN = [
  ['Artikelliste, erste Seite', () => `${M}/artikel?auswahl=Freigegeben&groesse=100`],
  ['Artikelliste, letzte Seite', () => `${M}/artikel?auswahl=Freigegeben&groesse=100&seite=${Math.floor(ANZAHL * 0.96 / 100)}`],
  ['Artikelliste nach Bezeichnung', () => `${M}/artikel?auswahl=Freigegeben&groesse=100&sortierung=bezeichnung`],
  ['Artikel suchen: ein Treffer', () => `${M}/artikel?auswahl=Freigegeben&groesse=100&suche=${lt(1 + rnd(ANZAHL))}`],
  ['Artikel suchen: „rund c45“', () => `${M}/artikel?auswahl=Freigegeben&groesse=100&suche=rund%20c45`],
  ['Artikel suchen: „4“ (kein Trigramm)', () => `${M}/artikel?auswahl=Freigegeben&groesse=100&suche=4`],
  ['Artikel nach Nummer', () => `${M}/artikel?nummer=${lt(1 + rnd(ANZAHL))}`],
  ['Vorartikel offen (MM05)', () => `${M}/vorartikel?ansicht=Offen&groesse=100`],
  ['Chargenliste, erste Seite', () => `${M}/chargen?groesse=100`],
  ['Chargen suchen: ein Treffer', () => `${M}/chargen?groesse=100&suche=LC-${1 + rnd(ANZAHL)}`],
  ['Chargen suchen: „c45“ (Werkstoff)', () => `${M}/chargen?groesse=100&suche=c45`],
  ['Chargen suchen: „platte 26-1“', () => `${M}/chargen?groesse=100&suche=platte%2026-1`],
  ['Kalkulationsliste, erste Seite', () => `${K}?groesse=100`],
  ['Kalkulationsliste nach Preis', () => `${K}?groesse=100&sortierung=-preisJePreiseinheit`],
  ['Kalkulationen suchen', () => `${K}?groesse=100&suche=${1000 + rnd(KALKULATIONEN)}`],
  ['Kalkulationsliste, letzte Seite', () => `${K}?groesse=100&seite=${Math.floor(KALKULATIONEN / 100)}`],
  ['Chargenliste, letzte Seite', () => `${M}/chargen?groesse=100&seite=${Math.floor(ANZAHL / 100)}`],
  ['Auswahl Artikel: „platte“', () => `${M}/artikel?chargenpflichtig=true&gesperrt=false&groesse=20&suche=platte`],
  ['Werkstoffe (kleiner Stamm)', () => `${M}/werkstoffe`],
  ['Zuletzt bearbeitet: Artikel', () => `${M}/artikel?auswahl=Alle&${[1, 2, 3, 4].map(() => `nummern=${lt(1 + rnd(ANZAHL))}`).join('&')}`],
  ['Zuletzt bearbeitet: Chargen', () => `${M}/chargen?${[1, 2, 3, 4].map(() => `nummern=26-${100001 + rnd(ANZAHL)}`).join('&')}`],
  ['Zuletzt bearbeitet: Kalkulationen', () => `${K}?${[1, 2, 3, 4].map(() => `nummern=${1001 + rnd(KALKULATIONEN)}`).join('&')}`],
]

/** Tätigkeiten im Büro mit ihrem Anteil in Prozent; nach jeder drei bis acht Sekunden Pause. */
function taetigkeiten(req, seitenweise) {
  const suchen = async (v, name, pfad) => { if (seitenweise) { await schlaf(1000 + rnd(1500)); await req(v, name, 'GET', pfad) } }
  const oeffnen = async (v) => {
    const [a] = await Promise.all([req(v, 'Kalkulation nach Nummer', 'GET', `${K}?nummer=${1001 + rnd(KALKULATIONEN)}`, null, true), req(v, 'Arbeitsplatzauswahl', 'GET', `${K}/arbeitsplaetze`), req(v, 'Kalkulationsvorgaben', 'GET', `${K}/vorgaben`)])
    const id = erste(a.json)?.id
    return id ? (await req(v, 'Kalkulation lesen', 'GET', `${K}/${id}`, null, true)).json : null
  }
  return [
    [20, async (v) => {
      await req(v, 'Artikelliste', 'GET', `${M}/artikel?auswahl=Freigegeben&groesse=100`)
      await suchen(v, 'Artikel suchen', `${M}/artikel?auswahl=Freigegeben&groesse=100&suche=${rnd(2) ? lt(1 + rnd(ANZAHL)) : `kunde%201${String(rnd(800)).padStart(4, '0')}%20rund`}`)
    }],
    [20, async (v) => {
      const a = await req(v, 'Artikel nach Nummer', 'GET', `${M}/artikel?nummer=${lt(1 + rnd(ANZAHL))}`, null, true)
      if (erste(a.json)) await req(v, 'Artikel lesen', 'GET', `${M}/artikel/${erste(a.json).id}`)
    }],
    [8, async (v) => {
      await req(v, 'Kalkulationsliste', 'GET', `${K}?groesse=100`)
      await suchen(v, 'Kalkulationen suchen', `${K}?groesse=100&suche=${1000 + rnd(KALKULATIONEN)}`)
    }],
    [12, async (v) => { await oeffnen(v) }],
    [15, async (v) => {
      const k = await oeffnen(v)
      for (let i = 0; k && i < 3; i++) { await req(v, 'Live-Rechnung', 'POST', `${K}/berechnen`, { ...k.auftrag, losgroesse: 1 + rnd(500) }); await schlaf(400) }
    }],
    [8, async (v) => {
      const k = await oeffnen(v)
      if (k) await req(v, 'Kalkulation sichern', 'PUT', `${K}/${k.id}`, { version: k.version, auftrag: { ...k.auftrag, losgroesse: 1 + rnd(500) } })
    }],
    [10, async (v) => {
      await req(v, 'Chargenliste', 'GET', `${M}/chargen?groesse=100`)
      await suchen(v, 'Chargen suchen', `${M}/chargen?groesse=100&suche=${rnd(2) ? `LC-${1 + rnd(ANZAHL)}` : 'c45'}`)
    }],
    [7, async (v) => { await req(v, 'Kapazität', 'GET', '/api/ressourcen/kapazitaet/uebersicht') }],
  ]
}

async function mix(sitzungen, vu, dauer, seitenweise) {
  let messungen = []
  let ende = false
  const req = async (v, name, ...rest) => { const r = await anfrage(v, ...rest); if (!ende) messungen.push({ ...r, name }); return r }
  const liste = taetigkeiten(req, seitenweise)
  const waehle = () => { let x = rnd(100); return liste.find(([anteil]) => (x -= anteil) < 0)[1] }
  const cpu = () => os.cpus().reduce(([g, i], c) => [g + Object.values(c.times).reduce((a, b) => a + b, 0), i + c.times.idle], [0, 0])
  const benutzer = Array.from({ length: vu }, async (_, i) => {
    await schlaf(rnd(5000))
    while (!ende) { await waehle()(sitzungen[i % sitzungen.length]); if (!ende) await schlaf(3000 + rnd(5000)) }
  })
  await schlaf(6000) // Anlauf nicht mitzählen
  messungen = []
  const c0 = cpu()
  await schlaf(dauer * 1000)
  ende = true
  const c1 = cpu()
  console.log(`\nBüro-Mix ${vu} virtuelle Benutzer, ${dauer} s: ${(messungen.length / dauer).toFixed(1)} Anfragen/s, ${(messungen.reduce((s, m) => s + m.bytes, 0) / dauer / 1e6).toFixed(1)} MB/s, Rechner ${(100 * (1 - (c1[1] - c0[1]) / (c1[0] - c0[0]))).toFixed(0)} % ausgelastet`)
  zeile('gesamt', messungen)
  for (const [name, m] of Object.entries(Object.groupBy(messungen, (x) => x.name)).sort((a, b) => b[1].length - a[1].length)) zeile(name, m)
  await Promise.all(benutzer)
}

async function messen() {
  const vus = schalter('vu', '100,400').split(',').map(Number).filter(Boolean)
  const dauer = Number(schalter('dauer', '60'))
  await mitHost(async () => {
    const sitzungen = await anmelden()
    const seitenweise = !Array.isArray((await anfrage(sitzungen[0], 'GET', `${M}/artikel?nummer=x`, null, true)).json)
    console.log('\nJe Endpunkt, ein Benutzer')
    for (const [name, pfad] of EINZELN) {
      const m = []
      for (let i = 0; i < 33; i++) m.push(await anfrage(sitzungen[0], 'GET', pfad()))
      zeile(name, m.slice(3))
    }
    for (const vu of vus) await mix(sitzungen, vu, dauer, seitenweise)
  })
}

/** Bestand aus den Demodaten vervielfältigen; berechnete Spalten füllt die Datenbank selbst. Ersatz "" = Spalte weglassen. */
const BESTAND = `
set synchronous_commit = off;
create function pg_temp.spalten(schema text, tabelle text, ersatz jsonb) returns text language sql as $$
  select string_agg(coalesce(ersatz ->> column_name, 'q.' || quote_ident(column_name)), ',' order by ordinal_position)
  from information_schema.columns where table_schema = schema and table_name = tabelle and is_generated = 'NEVER' and (ersatz ->> column_name) is distinct from '' $$;
create function pg_temp.namen(schema text, tabelle text) returns text language sql as $$
  select string_agg(quote_ident(column_name), ',' order by ordinal_position)
  from information_schema.columns where table_schema = schema and table_name = tabelle and is_generated = 'NEVER' $$;
create temp table vorlage as select id, row_number() over (order by nummer) - 1 rn from {p}material.artikel where status = 'Freigegeben' and nummer not like 'LT%';
create temp table neu as select gen_random_uuid() nid, g, v.id qid from generate_series(1, ${ANZAHL}) g join vorlage v on v.rn = g % (select count(*) from vorlage);
do $$ begin execute 'insert into {p}material.artikel(' || pg_temp.namen('{p}material', 'artikel') || ') select ' || pg_temp.spalten('{p}material', 'artikel', '{
  "id": "n.nid", "nummer": "''LT'' || lpad(n.g::text, 7, ''0'')", "bezeichnung": "left(q.bezeichnung, 90) || '' Var '' || n.g",
  "kunde_schluessel": "null", "zeichnung_schluessel": "null", "altnummer": "null", "ausgangsartikel": "null", "ausgangsartikel_id": "null",
  "status": "case when n.g % 25 = 0 then ''Vorartikel'' else q.status end", "gesperrt": "n.g % 50 = 1",
  "zeichnungsnummer": "case when n.g % 3 = 0 then ''Z-'' || (100000 + n.g) end", "kunde": "case when n.g % 2 = 0 then ''Kunde '' || (10000 + n.g % 800) end"}')
  || ' from neu n join {p}material.artikel q on q.id = n.qid'; end $$;
insert into {p}material.artikel_einheit(id, artikel_id, einheit, zaehler, nenner, herkunft)
  select gen_random_uuid(), n.nid, e.einheit, e.zaehler, e.nenner, e.herkunft from neu n join {p}material.artikel_einheit e on e.artikel_id = n.qid;
create temp table cv as select id, row_number() over (order by nummer) - 1 rn from {p}material.charge where nummer < '26-1';
do $$ begin execute 'insert into {p}material.charge(' || pg_temp.namen('{p}material', 'charge') || ') select ' || pg_temp.spalten('{p}material', 'charge', '{
  "id": "gen_random_uuid()", "nummer": "''26-'' || (100000 + n.g)", "artikel_id": "n.nid", "artikel_nummer": "''LT'' || lpad(n.g::text, 7, ''0'')",
  "lieferanten_charge": "''LC-'' || n.g"}')
  || ' from neu n join cv on cv.rn = n.g % (select count(*) from cv) join {p}material.charge q on q.id = cv.id'; end $$;
create temp table kn as select gen_random_uuid() nid, g, k.id qid from generate_series(1, ${KALKULATIONEN}) g
  join (select id, nummer - 1 rn from {p}kalkulation.kalkulation where nummer <= 3) k on k.rn = g % 3;
do $$ begin execute 'insert into {p}kalkulation.kalkulation(' || pg_temp.namen('{p}kalkulation', 'kalkulation') || ') select ' || pg_temp.spalten('{p}kalkulation', 'kalkulation', '{
  "id": "n.nid", "nummer": "1000 + n.g", "bezeichnung": "q.bezeichnung || '' '' || n.g"}') || ' from kn n join {p}kalkulation.kalkulation q on q.id = n.qid'; end $$;
create temp table av as select a.*, row_number() over (order by a.kalkulation_id, a.position) platz from {p}kalkulation.arbeitsgang a join {p}kalkulation.kalkulation k on k.id = a.kalkulation_id where k.nummer <= 3;
do $$ begin execute 'insert into {p}kalkulation.arbeitsgang(' || replace(pg_temp.namen('{p}kalkulation', 'arbeitsgang'), 'id,kalkulation_id', 'kalkulation_id') || ') select '
  || pg_temp.spalten('{p}kalkulation', 'arbeitsgang', '{"id": "", "kalkulation_id": "n.nid", "position": "q.platz"}') || ' from kn n cross join av q where q.platz <= 5'; end $$;
analyze {p}material.artikel; analyze {p}material.artikel_einheit; analyze {p}material.charge; analyze {p}kalkulation.kalkulation; analyze {p}kalkulation.arbeitsgang;
select (select count(*) from {p}material.artikel) artikel, (select count(*) from {p}material.charge) chargen, (select count(*) from {p}kalkulation.kalkulation) kalkulationen, (select count(*) from {p}kalkulation.arbeitsgang) arbeitsgaenge;
`

const befehl = process.argv[2]
if (befehl === 'anlegen') {
  await mitHost(async () => { console.log(sql(BESTAND)) })
} else if (befehl === 'messen') await messen()
else if (befehl === 'sql') console.log(sql(fs.readFileSync(process.argv[3], 'utf8')))
else if (befehl === 'aufraeumen') console.log(aufraeumen(PRAEFIX))
else {
  console.log('node tools/lasttest.mjs anlegen | messen | sql <datei> | aufraeumen')
  process.exitCode = 1
}
agent.destroy()
