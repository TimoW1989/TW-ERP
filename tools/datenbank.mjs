// Zugang der Werkzeuge zur Entwicklungsdatenbank (TWERP_TEST_DB oder User Secret des Hosts; die Verbindung wird nie ausgegeben)
// und Aufräumen der Schemas einer Arbeitskopie (docs/ENTWICKLUNG.md „Mehrere Arbeitskopien“):
//   node tools/datenbank.mjs aufraeumen w2_
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const wurzel = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const win = process.platform === 'win32'

/** Präfix einer Arbeitskopie: Kleinbuchstaben und Ziffern mit „_“ am Ende. `t_` gehört den Datenbanktests. */
export function pruefePraefix(praefix) {
  if (!/^[a-z][a-z0-9]{1,18}_$/.test(praefix ?? '')) throw new Error('Schemapräfix: 2 bis 19 Kleinbuchstaben und Ziffern, vorn ein Buchstabe, am Ende „_“ (z. B. w2_).')
  return praefix
}

/**
 * Ein Git-Worktree (`.git` ist dort eine Datei) ohne eigenes Präfix würde die gemeinsamen Schemas der Hauptkopie benutzen und dort seine
 * noch nicht zusammengeführten Migrationen anwenden. In der CI gibt es nur eine Kopie.
 */
export function pruefeArbeitskopie(ordner = wurzel, env = process.env) {
  if (env.TW_E2E_SCHEMA || env.CI || !fs.statSync(path.join(ordner, '.git'), { throwIfNoEntry: false })?.isFile()) return
  throw new Error('Diese Arbeitskopie ist ein Git-Worktree und braucht eigene Schemas: TW_E2E_SCHEMA und TW_E2E_PORT setzen (z. B. w2_ und 5082, docs/ENTWICKLUNG.md „Mehrere Arbeitskopien“). Die Datenbank wurde nicht berührt.')
}

export function verbindung() {
  if (process.env.TWERP_TEST_DB) return process.env.TWERP_TEST_DB
  const id = /<UserSecretsId>(.+?)</.exec(fs.readFileSync(path.join(wurzel, 'src/Host/TwErp.Host/TwErp.Host.csproj'), 'utf8'))[1]
  const datei = win ? path.join(process.env.APPDATA, 'Microsoft/UserSecrets', id, 'secrets.json') : path.join(os.homedir(), '.microsoft/usersecrets', id, 'secrets.json')
  const s = JSON.parse(fs.readFileSync(datei, 'utf8').replace(/^\uFEFF/, ''))
  return s['ConnectionStrings:TwErp'] ?? s.ConnectionStrings.TwErp
}

/** Ordner der PostgreSQL-Programme; leer heißt: aus dem PATH. Homebrew legt eine bestimmte Hauptversion nicht in den PATH. */
export function pgOrdner(da = fs.existsSync) {
  if (win) return 'C:/Program Files/PostgreSQL/18/bin/'
  const brew = '/opt/homebrew/opt/postgresql@18/bin/'
  return process.platform === 'darwin' && da(brew) ? brew : ''
}

export function sql(text) {
  const kv = Object.fromEntries(verbindung().split(';').filter(Boolean).map((x) => { const i = x.indexOf('='); return [x.slice(0, i).trim().toLowerCase(), x.slice(i + 1)] }))
  const r = spawnSync(`${pgOrdner()}psql`, ['-X', '-q', '-v', 'ON_ERROR_STOP=1', '-P', 'pager=off', '-h', kv.host, '-p', kv.port ?? '5432', '-U', kv.username ?? kv['user id'], '-d', kv.database],
    { input: text, env: { ...process.env, PGPASSWORD: kv.password, PGCLIENTENCODING: 'UTF8' }, encoding: 'utf8', maxBuffer: 1e8 })
  if (r.status !== 0) throw new Error(r.stderr || String(r.error))
  return r.stdout
}

/** Löscht nur `<praefix><modul>`, also weder die Schemas ohne Präfix noch die einer Arbeitskopie mit längerem Präfix. */
export function aufraeumen(praefix) {
  return sql(`set client_min_messages = warning;
do $$ declare s text; begin for s in select nspname from pg_namespace where nspname ~ '^${pruefePraefix(praefix)}[a-z]+$' loop execute format('drop schema %I cascade', s); end loop; end $$;
select count(*) as uebrig from pg_namespace where nspname ~ '^${praefix}[a-z]+$';`)
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  if (process.argv[2] === 'aufraeumen') console.log(aufraeumen(process.argv[3]))
  else {
    console.log('node tools/datenbank.mjs aufraeumen <praefix>')
    process.exitCode = 1
  }
}
