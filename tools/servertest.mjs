// Prüft den Serverbetrieb auf einer echten Maschine mit systemd (Workflow server.yml): einrichten, zweiter Lauf, Neustart, HTTPS, Anmeldung,
// Zeichnung auslesen, Sicherung, Umzug aus einer Windows-Installation, Update mit Rückfall, Update über die Oberfläche.
//   node tools/servertest.mjs quelle|einrichten|umzug|update|zwei
// Eingerichtet wird die Maschine „ziel“ (incus) auf einem Wegwerf-Läufer, nie der Läufer selbst: Auf ihm belegen eigene Programme mitunter Port 443.
import { execFileSync, spawnSync } from 'node:child_process'
import { createHash, randomBytes } from 'node:crypto'
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import http from 'node:http'
import https from 'node:https'
import path from 'node:path'
import assert from 'node:assert/strict'
import { setTimeout as warte } from 'node:timers/promises'
import { schriftfeld } from '../e2e/zeichnungsdateien.ts'

const [, , teil] = process.argv
const { PAKETE = 'pakete', UMZUG = 'umzug', V1 = '', V2 = '', KAPUTT = '', VEROEFFENTLICHT = '' } = process.env
const BLOCK = 128 * 1024
/** Gilt nur für die Wegwerf-Maschinen dieses Laufs. */
const CHEF = { anmeldename: 'chef', passwort: 'Wegwerf-Maschine-2026!' }

const sha = (b) => createHash('sha256').update(b).digest('hex')
const abschnitt = (t) => console.log(`\n=== ${t}`)
async function bis(was, versuch, sekunden = 120) {
  const ende = Date.now() + sekunden * 1000
  for (;;) {
    const ergebnis = await versuch().catch((e) => { if (Date.now() > ende) throw e; return null })
    if (ergebnis) return ergebnis
    assert.ok(Date.now() < ende, `Nicht rechtzeitig: ${was}`)
    await warte(1000)
  }
}

// ---------- Maschine ----------

/** Name der Maschine, für die alles Folgende gilt. */
let maschine = 'ziel'
/** Befehl als root auf der Maschine; Ausgabe mitgeschrieben. */
function auf(befehl, { darf = [0], still = false } = {}) {
  const r = spawnSync('sudo', ['incus', 'exec', maschine, '--', 'bash', '-c', befehl], { encoding: 'utf8', maxBuffer: 1 << 28 })
  const text = (r.stdout + r.stderr).trim()
  if (!still) console.log(`${maschine === 'ziel' ? '' : `${maschine} `}$ ${befehl}\n${text}`)
  assert.ok(darf.includes(r.status), `Endwert ${r.status} statt ${darf.join('/')}: ${befehl}\n${text}`)
  return { text, code: r.status }
}
const still = (befehl) => auf(befehl, { still: true }).text
function kopiere(datei, ziel) {
  execFileSync('sudo', ['incus', 'file', 'push', '-q', '-p', datei, `${maschine}${ziel}`])
}
const ip = () => execFileSync('sudo', ['incus', 'list', `^${maschine}$`, '-c', '4', '-f', 'csv'], { encoding: 'utf8' }).match(/\d+\.\d+\.\d+\.\d+/)?.[0]

function paketeAblegen(...versionen) {
  kopiere(path.join(PAKETE, 'server-einrichten.sh'), '/root/server-einrichten.sh')
  kopiere(path.join(PAKETE, 'SHA256SUMS'), '/root/pakete/SHA256SUMS')
  for (const v of versionen) kopiere(path.join(PAKETE, `TW-ERP-${v}-linux-x64.tar.gz`), `/root/pakete/TW-ERP-${v}-linux-x64.tar.gz`)
}
const einrichten = (umgebung, name, mehr = '', o = {}) => auf(`bash /root/server-einrichten.sh --umgebung ${umgebung} --adresse ${name} --paket /root/pakete ${mehr}`, o)

// ---------- Browser ----------

class Browser {
  constructor(basis, o = {}) { this.basis = new URL(basis); this.o = o; this.kekse = new Map() }

  anfrage(methode, pfad, daten, kopf = {}) {
    const koerper = daten === undefined ? null : Buffer.from(JSON.stringify(daten))
    const sicher = this.basis.protocol === 'https:'
    return new Promise((gut, schlecht) => {
      const r = (sicher ? https : http).request({
        method: methode, path: pfad, host: this.basis.hostname, port: this.basis.port || (sicher ? 443 : 80), ca: this.o.ca, servername: this.basis.hostname, timeout: 120_000,
        ...(this.o.ip ? { lookup: (_n, opt, fertig) => (opt.all ? fertig(null, [{ address: this.o.ip, family: 4 }]) : fertig(null, this.o.ip, 4)) } : {}),
        headers: { 'X-TW-Anfrage': '1', cookie: [...this.kekse].map(([k, v]) => `${k}=${v}`).join('; '), ...(koerper ? { 'content-type': 'application/json', 'content-length': koerper.length } : {}), ...kopf },
      }, (a) => {
        const teile = []
        a.on('data', (t) => teile.push(t))
        a.on('end', () => {
          for (const k of a.headers['set-cookie'] ?? []) { const [, name, wert] = /^([^=]+)=([^;]*)/.exec(k); this.kekse.set(name, wert) }
          const inhalt = Buffer.concat(teile)
          gut({ status: a.statusCode, kopf: a.headers, inhalt, json: () => JSON.parse(inhalt.toString('utf8')) })
        })
        a.on('error', schlecht)
      })
      r.on('timeout', () => r.destroy(new Error('Zeit abgelaufen')))
      r.on('error', schlecht)
      r.end(koerper)
    })
  }

  async gut(methode, pfad, daten) {
    const a = await this.anfrage(methode, pfad, daten)
    assert.ok(a.status >= 200 && a.status < 300, `${methode} ${pfad}: ${a.status} ${a.inhalt.toString('utf8').slice(0, 500)}`)
    return a
  }

  async gesund(version, umgebung) {
    const a = await this.anfrage('GET', '/health')
    const h = a.status === 200 && a.json()
    return h && h.version === version && h.umgebung === umgebung && h.datenbank === 'ok' && h.ausstehendeMigrationen === 0
  }

  async ersteinrichten(code, mandant = {}) {
    const a = await this.gut('POST', '/api/system/einrichtung', { code, name: 'Chefin', ...CHEF, ...mandant })
    return a
  }

  async anmelden() {
    this.kekse.clear()
    const a = await this.gut('POST', '/api/system/anmeldung', CHEF)
    assert.equal(a.json().benutzer.anmeldename, CHEF.anmeldename)
    return a
  }

  async ablegen(dateiname, inhalt) {
    // Wie die Oberfläche: Der Server liest höchstens so große Blöcke.
    const bloecke = Array.from({ length: Math.ceil(inhalt.length / BLOCK) }, (_, i) => inhalt.subarray(i * BLOCK, (i + 1) * BLOCK).toString('base64'))
    const a = await this.gut('POST', '/api/dms/dokumente', { modul: 'dms', objektart: 'Eingang', schluessel: crypto.randomUUID(), dateiname, bloecke })
    return { id: a.json().id, dateiname, sha: sha(inhalt) }
  }

  async pruefeDokument(d) {
    const a = await this.gut('GET', `/api/dms/dokumente/${d.id}/versionen/1/inhalt`)
    assert.equal(sha(a.inhalt), d.sha, `Inhalt von ${d.dateiname}`)
  }

  /** Die Zeichnung liest ein eigenes, eingesperrtes Programm; ohne wirksamen Schutz wäre der Stand NichtVerfuegbar. */
  async liest(d) {
    const l = (await this.gut('POST', `/api/dms/dokumente/${d.id}/versionen/1/auslesen`, {})).json()
    assert.equal(l.stand, 'Gelesen', JSON.stringify(l).slice(0, 500))
    assert.ok(JSON.stringify(l).includes('P-4711'), 'Zeichnungsnummer aus dem Schriftfeld')
  }
}

const zeichnung = () => schriftfeld({ Zeichnungsnummer: 'P-4711', Benennung: 'Halter' })
const einrichtungscode = (text) => { const c = /Einrichtungscode: (\S+)/.exec(text)?.[1]; assert.ok(c, 'Einrichtungscode'); return c }
const MANDANT = { mandantNummer: '100', mandantName: 'Beispiel GmbH' }

async function browser(name) {
  const adresse = ip()
  assert.ok(adresse, 'Die Maschine hat noch keine Adresse')
  const offen = new Browser(`http://${name}`, { ip: adresse })
  const stamm = await bis('Stammzertifikat', async () => { const a = await offen.anfrage('GET', '/stammzertifikat.crt'); return a.status === 200 && a })
  return new Browser(`https://${name}`, { ip: adresse, ca: stamm.inhalt })
}

// ---------- Teile ----------

/** Auf Windows: eine Installation mit der veröffentlichten Version, wie es sie heute gibt, und ihre Sicherungen. */
async function quelle() {
  const paket = path.resolve('alt')
  const betrieb = path.join(paket, 'twerp-betrieb.exe')
  const fuehre = (...a) => execFileSync(betrieb, a, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'inherit'] })
  mkdirSync(UMZUG, { recursive: true })
  const erwartet = {}
  for (const [umgebung, port] of [['prod', 5100], ['dev', 5200]]) {
    abschnitt(`Windows ${umgebung}`)
    console.log(fuehre('einrichten', '--umgebung', umgebung, '--pg-bin', process.env.PGBIN))
    const b = new Browser(`http://127.0.0.1:${port}`)
    await b.ersteinrichten(einrichtungscode(readFileSync(`C:\\TW-ERP\\${umgebung}\\daten\\einrichtung.txt`, 'utf8')), umgebung === 'prod' ? MANDANT : {})
    await b.anmelden()
    const dokumente = [await b.ablegen('zeichnung.pdf', zeichnung()), await b.ablegen('groß äöü.txt', Buffer.from(randomBytes(3 << 20).toString('base64')))]
    const text = fuehre('sichern', '--umgebung', umgebung, '--pg-bin', process.env.PGBIN)
    console.log(text)
    const datei = /geschrieben und gelesen: (.+\.dump)/.exec(text)[1].trim()
    const inhalt = readFileSync(datei)
    writeFileSync(path.join(UMZUG, `${umgebung}.dump`), inhalt)
    erwartet[umgebung] = { dokumente, sha: sha(inhalt) }
  }
  writeFileSync(path.join(UMZUG, 'erwartet.json'), JSON.stringify(erwartet))
}

/** Besitzer, Rechte, Größe und Änderungszeit von allem, was die Einrichtung anlegt; Datenbank, Protokolle und Lebenszeichen ändern sich im Betrieb, im Auftragsordner die Zeit (der Host fragt täglich nach Versionen). */
const abbild = () => still(`find /opt/twerp /etc/caddy /etc/systemd/system /etc/apt/sources.list.d /usr/local/sbin /etc/passwd \\( -path '*/pg' -o -path '*/logs' -o -path '*/zustand' -o -path '*/intern' -o -path '*/auftraege' \\) -prune -o -printf '%p %M %u:%g %s %T@\\n' | sort; find /opt/twerp/betrieb/auftraege -type d -printf '%p %M %u:%g\\n'`).split('\n')
const laufzeit = () => still('systemctl show -p Id -p MainPID TwErp-prod TwErp-prod-pg TwErp-Betrieb caddy')

async function teilEinrichten() {
  const name = 'erp.example'
  paketeAblegen(V1)
  abschnitt('Falsche Prüfsumme: Das Skript richtet nichts ein')
  auf("mkdir -p /root/falsch && cp /root/pakete/TW-ERP-* /root/falsch/ && sed 's/^[0-9a-f]\\{8\\}/00000000/' /root/pakete/SHA256SUMS > /root/falsch/SHA256SUMS")
  assert.match(auf(`bash /root/server-einrichten.sh --umgebung prod --adresse ${name} --paket /root/falsch`, { darf: [1] }).text, /Prüfsumme von .* stimmt nicht/)
  auf('test ! -e /opt/twerp && ! ls /var/tmp/twerp.* 2>/dev/null && rm -r /root/falsch')

  if (process.env.ART === 'behaelter') {
    abschnitt('Container ohne Verschachtelung: verständliche Meldung statt halber Sachen')
    const ohne = einrichten('prod', name, '', { darf: [0, 1] })
    if (ohne.code !== 0) assert.match(ohne.text, /Verschachtelung \(nesting\) einschalten/)
    execFileSync('sudo', ['incus', 'config', 'set', 'ziel', 'security.nesting=true'])
    execFileSync('sudo', ['incus', 'restart', 'ziel'])
    await bis('Neustart', async () => auf('systemctl is-system-running --wait', { darf: [0, 1], still: true }))
  }
  abschnitt('Einrichten')
  const erster = einrichten('prod', name).text
  assert.match(erster, /Leseschutz für Zeichnungen und E-Mails: wirksam/)

  abschnitt('Zweiter Lauf ändert nichts')
  const [vorher, pids] = [abbild(), laufzeit()]
  assert.match(einrichten('prod', name).text, /Nichts zu tun/)
  const nachher = abbild()
  assert.deepEqual({ neu: nachher.filter((z) => !vorher.includes(z)), weg: vorher.filter((z) => !nachher.includes(z)) }, { neu: [], weg: [] })
  assert.equal(laufzeit(), pids)

  abschnitt('Benutzer, Ports, Härtung')
  assert.equal(still("ps -o user:32= -p $(systemctl show -p MainPID --value TwErp-prod)"), 'twerp-prod')
  assert.equal(still("ps -o user:32= -p $(systemctl show -p MainPID --value TwErp-prod-pg)"), 'twerp-prod-pg')
  const offen = still("ss -Hltn | awk '{ print $4 }'").split('\n')
  for (const p of [5100, 5433]) assert.deepEqual(offen.filter((o) => o.endsWith(`:${p}`)).filter((o) => !/^(127\.0\.0\.1|\[::1\]):/.test(o)), [], `Port ${p} nur lokal`)
  assert.equal(still("pg_lsclusters -h 2>/dev/null | grep -c '^18 ' || true"), '0')
  auf('systemd-analyze security --no-pager TwErp-prod | tail -1')
  const darf = (wer, was, pfad) => auf(`setpriv --reuid=${wer} --regid=$(id -g ${wer}) --clear-groups test -${was} ${pfad}`, { darf: [0, 1] }).code === 0
  for (const pfad of ['/opt/twerp/prod/admin', '/opt/twerp/prod/sicherungen', '/opt/twerp/betrieb/auftraege/prod', '/opt/twerp/betrieb/intern']) assert.equal(darf('twerp-prod', 'r', pfad), false, `Der Host liest ${pfad}`)
  for (const pfad of ['/opt/twerp/prod/konfig/twerp.json', '/opt/twerp/prod/aktuell/TwErp.Host', '/opt/twerp/betrieb/aktuell/twerp-betrieb', '/opt/twerp/betrieb/zustand/prod/zustand.json', '/opt/twerp', '/opt/twerp/releases']) assert.equal(darf('twerp-prod', 'w', pfad), false, `Der Host ändert ${pfad}`)
  assert.equal(darf('twerp-prod', 'r', '/opt/twerp/prod/konfig/twerp.json'), true)
  for (const pfad of ['/opt/twerp/prod/konfig/twerp.json', '/opt/twerp/prod/daten', '/opt/twerp/prod/pg']) assert.equal(darf('nobody', 'r', pfad), false, `Jeder liest ${pfad}`)

  abschnitt('HTTPS')
  const b = await browser(name)
  await bis('Health über HTTPS', () => b.gesund(V1, 'prod'))
  const um = await new Browser(`http://${name}`, { ip: ip() }).anfrage('GET', '/api/system')
  assert.equal(um.status, 301)
  assert.equal(um.kopf.location, `https://${name}/api/system`)

  abschnitt('Ersteinrichtung, Anmeldung, Auslesen')
  await b.ersteinrichten(einrichtungscode(still('cat /opt/twerp/prod/daten/einrichtung.txt')), MANDANT)
  assert.match((await b.anmelden()).kopf['set-cookie'].join(), /secure/i, 'Cookie nur über HTTPS: Der Host kennt das Schema vom Proxy')
  const erstes = await b.ablegen('zeichnung.pdf', zeichnung())
  await b.liest(erstes)
  // Gefälschte Angabe des Aufrufers: Es zählt, was der Proxy sieht.
  await b.anfrage('POST', '/api/system/anmeldung', { anmeldename: 'niemand', passwort: 'x' }, { 'x-forwarded-for': '198.51.100.7' })
  const gesehen = still(`set -a; PGPASSWORD=$(cat /opt/twerp/prod/admin/pg-superuser.txt) /usr/lib/postgresql/18/bin/psql -h 127.0.0.1 -p 5433 -U postgres -d twerp_prod -tAc "select ip from benutzer.anmeldeereignis where anmeldename = 'niemand'"`)
  assert.ok(gesehen && gesehen !== '198.51.100.7', `Absender im Protokoll: ${gesehen}`)

  abschnitt('Vor der ersten Nacht: keine Warnung')
  assert.deepEqual(await bis('Stand der Sicherung', async () => (await b.gut('GET', '/api/system/update')).json().sicherung, 60), { zuletzt: null, warnung: null })

  abschnitt('Sichern und zurückspielen')
  const sicherung = /gelesen: (\S+\.dump)/.exec(auf('twerp-betrieb sichern --umgebung prod').text)[1]
  const zweites = await b.ablegen('danach.pdf', schriftfeld({ Zeichnungsnummer: 'P-2' }))
  assert.match(auf(`twerp-betrieb ruecksichern --umgebung prod --datei ${sicherung}`, { darf: [7] }).text, /--bestaetigt/)
  assert.match(auf(`twerp-betrieb ruecksichern --umgebung prod --datei ${sicherung} --bestaetigt`).text, /alles angekommen/)
  // Dieselbe Sitzung gilt weiter: Die Anmeldeschlüssel liegen in der Datenbank.
  await b.pruefeDokument(erstes)
  assert.equal((await b.anfrage('GET', `/api/dms/dokumente/${zweites.id}/versionen/1/inhalt`)).status, 404)
  auf('systemctl start TwErp-prod-sicherung && ls -l /opt/twerp/prod/sicherungen | grep taeglich-')
  auf('systemctl list-timers --no-pager TwErp-prod-sicherung.timer | grep TwErp-prod-sicherung')
  assert.match(auf('twerp-betrieb status --umgebung prod').text, /Letzte Sicherung: taeglich-/)

  abschnitt('Nächtliche Sicherung: Stand und Warnung in der Oberfläche')
  // Der Betriebsdienst schreibt seinen Stand alle zehn Sekunden.
  const stand = (was, passt) => bis(was, async () => { const s = (await b.gut('GET', '/api/system/update')).json().sicherung; return s && passt(s) && s }, 60)
  const hinweis = async () => (await b.gut('GET', '/api/system/update/hinweis')).json().sicherung
  const gut = await stand('gute nächtliche Sicherung', (s) => s.zuletzt)
  assert.equal(gut.warnung, null)
  assert.ok(Math.abs(Date.now() - Date.parse(gut.zuletzt)) < 30 * 60_000, `Zeitpunkt in Ortszeit gelesen: ${gut.zuletzt}`)
  assert.equal(await hinweis(), null)
  auf("mkdir -p /root/kaputt && printf '#!/bin/sh\nexit 1\n' > /root/kaputt/pg_dump && chmod +x /root/kaputt/pg_dump")
  auf('twerp-betrieb sichern --umgebung prod --naechtlich --pg-bin /root/kaputt', { darf: [1] })
  assert.deepEqual(await stand('gescheiterte Sicherung', (s) => s.warnung), { zuletzt: gut.zuletzt, warnung: 'gescheitert' })
  assert.equal((await hinweis()).warnung, 'gescheitert')
  // Der Befehl, den die Oberfläche nennt.
  auf('twerp-betrieb sichern --umgebung prod --naechtlich')
  assert.notEqual((await stand('nachgeholte Sicherung', (s) => !s.warnung)).zuletzt, gut.zuletzt)
  assert.equal(await hinweis(), null)

  abschnitt('Strom weg mitten im Einspielen')
  const drittes = await b.ablegen('drittes.pdf', schriftfeld({ Zeichnungsnummer: 'P-3' }))
  const protokoll = '/opt/twerp/prod/logs/betrieb.log'
  auf(`: > ${protokoll}; setsid nohup twerp-betrieb ruecksichern --umgebung prod --datei ${sicherung} --bestaetigt > /dev/null 2>&1 & for _ in $(seq 6000); do grep -q 'Sicherung des bisherigen Stands' ${protokoll} && exit 0; sleep 0.02; done; exit 1`)
  execFileSync('sudo', ['incus', 'restart', '--force', 'ziel'])
  const wieder = await bis('Maschine nach dem Stromausfall', () => browser(name))
  await bis('Startwächter fertig', async () => auf('test ! -e /opt/twerp/prod/update-laeuft.json', { still: true }) && wieder.gesund(V1, 'prod'), 240)
  assert.match(still(`cat ${protokoll}`), /Unterbrochenes Update/)
  await wieder.anmelden()
  await wieder.pruefeDokument(erstes)
  await wieder.pruefeDokument(drittes)

  abschnitt('Absturz und Neustart')
  auf('systemctl kill -s KILL TwErp-prod')
  await bis('Host nach dem Absturz', async () => Number(still('systemctl show -p NRestarts --value TwErp-prod')) > 0 && (await wieder.gesund(V1, 'prod')))
  execFileSync('sudo', ['incus', 'restart', 'ziel'])
  const danach = await bis('Maschine nach dem Neustart', () => browser(name))
  await bis('Health nach dem Neustart', () => danach.gesund(V1, 'prod'))
  await danach.anmelden()
  await danach.pruefeDokument(erstes)
  await danach.liest(erstes)

  abschnitt('Anderer Name')
  einrichten('prod', 'neu.example')
  const neu = await browser('neu.example')
  assert.ok(await neu.gesund(V1, 'prod'))
  await neu.anmelden()
  await assert.rejects(danach.anfrage('GET', '/health'), 'Der alte Name gilt nicht mehr')
}

async function teilUmzug() {
  const erwartet = JSON.parse(readFileSync(path.join(UMZUG, 'erwartet.json'), 'utf8'))
  paketeAblegen(V1)
  for (const [umgebung, name, andere] of [['prod', 'erp.example', 'dev'], ['dev', 'erp-dev.example', 'prod']]) {
    abschnitt(`Umzug ${umgebung}`)
    einrichten(umgebung, name)
    kopiere(path.join(UMZUG, `${umgebung}.dump`), `/root/${umgebung}.dump`)
    kopiere(path.join(UMZUG, `${andere}.dump`), `/root/falsch.dump`)
    assert.match(auf(`twerp-betrieb ruecksichern --umgebung ${umgebung} --datei /root/falsch.dump --bestaetigt`, { darf: [5] }).text, /bleiben getrennt/)
    const text = auf(`twerp-betrieb ruecksichern --umgebung ${umgebung} --datei /root/${umgebung}.dump --bestaetigt`).text
    assert.match(text, /alles angekommen/)
    assert.match(text, /Darin: .*, 2 abgelegte Dateien, [1-9]\d* Datenbankschritte/)
    assert.match(text, /Migrationen angewendet: [1-9]/, 'Die alte Version bringt Schritte nicht mit')
    auf(`cat /opt/twerp/${umgebung}/logs/abgleich-*.txt | awk -F'; ' '$2 > 0'`)
    assert.equal(still(`sha256sum /root/${umgebung}.dump`).split(' ')[0], erwartet[umgebung].sha, 'Vorlage unverändert')
    const b = await browser(name)
    await b.anmelden()
    for (const d of erwartet[umgebung].dokumente) await b.pruefeDokument(d)
    await b.liest(erwartet[umgebung].dokumente[0])
    auf(`test ! -e /opt/twerp/${umgebung}/daten/einrichtung.txt`)
  }
  abschnitt('Beide Umgebungen kennen einander')
  // Prod startet nie aus einem Dev-Ablauf neu; die Umgebungswahl kommt mit dem nächsten Start.
  auf('systemctl restart TwErp-prod')
  const b = await browser('erp.example')
  await bis('Prod nach dem Neustart', () => b.gesund(V1, 'prod'))
  assert.equal((await b.gut('GET', '/api/system')).json().partner.adresse, 'https://erp-dev.example/')
}

/** Die Maschine sieht statt GitHub sich selbst: Die Adressen der Bezugsquelle stehen fest im Programm. */
function bezugsquelleNachstellen(version) {
  const ordner = `/srv/bezug/TimoW1989/TW-ERP/releases/download/v${version}`
  const liste = JSON.stringify([{ draft: false, prerelease: true, tag_name: `v${version}`, published_at: '2027-12-01T08:00:00Z', body: '## Änderungen\n\n- Probe' }])
  auf(`mkdir -p ${ordner} /srv/api/repos/TimoW1989/TW-ERP && cp /root/pakete/TW-ERP-${version}-linux-x64.tar.gz /root/pakete/SHA256SUMS ${ordner}/ && printf '%s' '${liste}' > /srv/api/repos/TimoW1989/TW-ERP/releases
printf 'https://github.com {\\n\\ttls internal\\n\\troot * /srv/bezug\\n\\tfile_server\\n}\\nhttps://api.github.com {\\n\\ttls internal\\n\\troot * /srv/api\\n\\tfile_server\\n}\\n' > /etc/caddy/twerp/bezug.caddy
cp /opt/twerp/oeffentlich/stammzertifikat.crt /usr/local/share/ca-certificates/probe.crt && update-ca-certificates >/dev/null
echo '127.0.0.1 github.com api.github.com' >> /etc/hosts
systemctl restart caddy TwErp-Betrieb`)
}

async function teilUpdate() {
  const name = 'erp-dev.example'
  paketeAblegen(V1, V2, KAPUTT)
  abschnitt(`Einrichten mit der veröffentlichten ${VEROEFFENTLICHT}`)
  einrichten('dev', name, `--version ${VEROEFFENTLICHT}`)
  const b = await browser(name)
  await b.ersteinrichten(einrichtungscode(still('cat /opt/twerp/dev/daten/einrichtung.txt')))
  await b.anmelden()
  const erstes = await b.ablegen('zeichnung.pdf', zeichnung())
  assert.ok(await b.gesund(VEROEFFENTLICHT, 'dev'))
  // Eingerichtet hat das neue Werkzeug: Das veröffentlichte Programm liest den Zustand des neueren Betriebsdienstes.
  const alt = await bis('Betriebsdienst bereit', async () => { const s = (await b.gut('GET', '/api/system/update')).json(); return s.dienst === 'bereit' && s })
  assert.equal(alt.dienstversion, V1)

  abschnitt('Update, zurück und wieder vor')
  auf(`twerp-betrieb aktualisieren --umgebung dev --version ${V1} --quelle /root/pakete`)
  assert.ok(await b.gesund(V1, 'dev'))
  await b.pruefeDokument(erstes)
  await b.liest(erstes)
  const neuer = /gelesen: (\S+\.dump)/.exec(auf('twerp-betrieb sichern --umgebung dev').text)[1]
  auf('twerp-betrieb zurueck --umgebung dev', { darf: [7] })
  auf('twerp-betrieb zurueck --umgebung dev --bestaetigt')
  assert.ok(await b.gesund(VEROEFFENTLICHT, 'dev'))
  assert.match(auf(`twerp-betrieb ruecksichern --umgebung dev --datei ${neuer} --bestaetigt`, { darf: [5] }).text, /neueren Version/)
  auf(`twerp-betrieb aktualisieren --umgebung dev --version ${V1} --quelle /root/pakete`, { darf: [5] })
  auf(`twerp-betrieb aktualisieren --umgebung dev --version ${V1} --quelle /root/pakete --erneut`)
  await b.pruefeDokument(erstes)

  abschnitt('Update mit Fehler: automatischer Rückfall')
  assert.match(auf(`twerp-betrieb aktualisieren --umgebung dev --version ${KAPUTT} --quelle /root/pakete`, { darf: [6] }).text, new RegExp(`Zurück auf ${V1.replaceAll('.', '\\.')}, Dienst läuft`))
  assert.ok(await b.gesund(V1, 'dev'))
  await b.pruefeDokument(erstes)

  abschnitt('Falsche Prüfsumme: nichts geändert')
  auf(`mkdir -p /root/falsch && cp /root/pakete/TW-ERP-${V2}-linux-x64.tar.gz /root/falsch/ && sed 's/^[0-9a-f]\\{8\\}/00000000/' /root/pakete/SHA256SUMS > /root/falsch/SHA256SUMS`)
  auf(`twerp-betrieb aktualisieren --umgebung dev --version ${V2} --quelle /root/falsch`, { darf: [4] })
  assert.ok(await b.gesund(V1, 'dev'))

  abschnitt('Update über die Oberfläche')
  bezugsquelleNachstellen(V2)
  await bis('Betriebsdienst bereit', async () => (await b.gut('GET', '/api/system/update')).json().dienst === 'bereit')
  await b.gut('POST', '/api/system/update/pruefen')
  const seite = await bis('neue Version in der Liste', async () => { const s = (await b.gut('GET', '/api/system/update')).json(); return s.versionen.some((v) => v.version === V2) && s })
  assert.equal(seite.versionen[0].sperrgrund ?? null, null)
  assert.equal((await b.anfrage('POST', '/api/system/update', { version: V2, vorlaufMinuten: 0, passwort: 'falsch' })).status, 400)
  await b.gut('POST', '/api/system/update', { version: V2, vorlaufMinuten: 0, passwort: CHEF.passwort })
  await bis(`${V2} aktiv`, () => b.gesund(V2, 'dev'), 240)
  const fertig = await bis('Lauf abgeschlossen', async () => { const s = (await b.gut('GET', '/api/system/update')).json(); return !s.lauf && s }, 120)
  assert.equal(fertig.protokoll[0].status, 'erfolgreich')
  await b.pruefeDokument(erstes)
  await b.liest(erstes)
  await bis('Betriebsdienst mit neuer Programmkopie', async () => still('twerp-betrieb version') === V2 && (await b.gut('GET', '/api/system/update')).json().dienst === 'bereit')
}

/** Der empfohlene Aufbau: Prod und Dev auf eigenen Maschinen. Prod nimmt nur, was drüben gesund läuft, und fragt das über HTTPS. */
async function teilZwei() {
  const [prod, dev] = ['ziel.incus', 'entwicklung.incus']
  const auf2 = async (name, tun) => { maschine = name; try { return await tun() } finally { maschine = 'ziel' } }
  abschnitt('Zweite Maschine')
  execFileSync('sudo', ['incus', 'launch', 'images:debian/13', 'entwicklung', '-c', 'security.nesting=true'], { stdio: 'inherit' })
  await auf2('entwicklung', async () => {
    await bis('Netz der zweiten Maschine', async () => auf('systemctl is-system-running --wait; getent hosts deb.debian.org', { still: true }))
    paketeAblegen(V1, V2)
    einrichten('dev', dev, `--partner ${prod}`)
  })
  paketeAblegen(V1, V2)
  assert.match(einrichten('prod', prod, `--partner ${dev}`).text, new RegExp(`DEV auf ${dev} läuft mit ${V1}`))
  const b = await browser(prod)
  assert.equal((await b.gut('GET', '/api/system')).json().partner.adresse, `https://${dev}/`)
  assert.equal((await auf2('entwicklung', () => browser(dev)).then((d) => d.gut('GET', '/api/system'))).json().partner.adresse, `https://${prod}/`)

  abschnitt('Erst Dev, dann Prod, über zwei Maschinen')
  const prodUpdate = (darf) => auf(`twerp-betrieb aktualisieren --umgebung prod --version ${V2} --quelle /root/pakete`, { darf })
  prodUpdate([5])
  await auf2('entwicklung', async () => auf(`twerp-betrieb aktualisieren --umgebung dev --version ${V2} --quelle /root/pakete`))
  // Eine fremde Zertifizierungsstelle zählt nicht, auch wenn die Antwort stimmt.
  auf('cd /opt/twerp/betrieb/konfig && mv dev-stammzertifikat.crt /root/echt.crt && cp /opt/twerp/oeffentlich/stammzertifikat.crt dev-stammzertifikat.crt')
  prodUpdate([5])
  auf('mv /root/echt.crt /opt/twerp/betrieb/konfig/dev-stammzertifikat.crt')
  prodUpdate([0])
  assert.ok(await b.gesund(V2, 'prod'))
}

const teile = { quelle, einrichten: teilEinrichten, umzug: teilUmzug, update: teilUpdate, zwei: teilZwei }
assert.ok(teile[teil], `Teil fehlt: ${Object.keys(teile).join('|')}`)
assert.ok(process.env.GITHUB_ACTIONS && (teil === 'quelle' || existsSync(PAKETE)), 'Nur auf Wegwerf-Läufern: Dieser Test richtet Dienste ein.')
await teile[teil]()
console.log('\nAlles gut.')
