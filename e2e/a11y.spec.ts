import AxeBuilder from '@axe-core/playwright'
import type { Page } from '@playwright/test'
import { demoKalkulation, demoWelle, expect, mitDatenbank, neuesFraesdetail, openAbweichung, OHNE_DB, openArbeitsplaetze, openArbeitsplatz, openKalkulation, openKalkulationBearbeiten, openKalkulationen, openDetail, openLaunchpad, openAnmeldung, ANONYM, DEV_MIT_PARTNER, test, waehle, waehleVorlage, bisAngaben, waehleWerkstoff, weiter, KA_ALTE_ZUERST, listenzeilen, vorartikelPerApi, waehleMenue, funktion } from './fixtures'
import { anfrageLoeschen, ANFRAGEANSICHTEN, bunteAnfrage, NACHKALKULATIONSANSICHTEN, nachkalkulationsanfrage, type Mappe } from './anfrage-ansichten'
import { ABSCHLUSSANSICHTEN } from './angebot-abschluss-ansichten'
import { ANGEBOTSANSICHTEN } from './angebot-ansichten'
import { AUFTRAGSANSICHTEN } from './auftrag-ansichten'
import { RAHMENAUFTRAGSANSICHTEN } from './rahmenauftrag-ansichten'
import { BELEGANGABENANSICHTEN } from './belegangaben-ansichten'
import { BELEGVORLAGENANSICHTEN } from './belegvorlagen-ansichten'
import { FERTIGUNGSANSICHTEN } from './fertigung-ansichten'
import { FIRMENDATENANSICHTEN } from './firmenangaben-ansichten'
import { BAUGRUPPENANSICHTEN } from './baugruppen-ansichten'
import { PRUEFMITTELANSICHTEN } from './pruefmittel-ansichten'
import { QUALITAETSANSICHTEN } from './qualitaet-ansichten'
import { RUECKFRAGENANSICHTEN } from './rueckfragen-ansichten'
import { RUESTANSICHTEN } from './ruesten-ansichten'
import { WERKZEUGANSICHTEN } from './werkzeuge-ansichten'
import { DOKUMENTANSICHTEN } from './dokumente-ansichten'
import { DUBLETTENANSICHTEN } from './dubletten-ansichten'
import { LEITUNGSANSICHTEN } from './leitung-ansichten'
import { PARTNERANSICHTEN } from './partner-ansichten'
import { PREISANSICHTEN } from './preise-ansichten'
import { UEBERFUEHRUNGSANSICHTEN } from './ueberfuehrung-ansichten'
import { SICHERUNGSANSICHT, UPDATEANSICHTEN } from './update-dienst'
import { PRESSENANSICHTEN } from './pressen-ansichten'
import { VERSCHNITTANSICHTEN } from './verschnitt-ansichten'

// Barrierefreiheit (axe-core) auf Launchpad, Kalkulation und den Seiten des Moduls Ressourcen, je Hell und Dunkel.
// Verstöße der Schwere critical/serious lassen den Test scheitern; moderate/minor stehen nur im Bericht.
// Ausnahmen nur mit Begründung eintragen.
const KNOWN_EXCEPTIONS: Record<string, string> = {}

/** Eine Mappe je Worker; Freigegebenes lässt sich nicht löschen, deshalb nicht je Ansicht eine. */
let mappe: Promise<Mappe> | undefined
const eineMappe = (p: Page) => (mappe ??= bunteAnfrage(p.request, `AX${Date.now().toString(36)}${process.pid}`))

let nachmappe: Promise<Mappe> | undefined
const eineNachmappe = (p: Page) => (nachmappe ??= nachkalkulationsanfrage(p.request, `AN${Date.now().toString(36)}${process.pid}`))

test.afterAll(async ({ request }) => { for (const m of [mappe, nachmappe]) if (m) await anfrageLoeschen(request, (await m).nummer) })

/** Teil mit freigegebener Version 1 und Version 2 in Arbeit. */
async function freigegebeneKalkulation(p: Page, t: 'light' | 'dark'): Promise<{ nummer: string; kalkulation: number }> {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  const nummer = await vorartikelPerApi(p.request, `AX${Date.now().toString(36)}${t}`)
  const kopf = { 'X-TW-Anfrage': '1' }
  const auftrag = { bezeichnung: 'E2E Barrierefreiheit', losgroesse: 50, materialeinzelkostenJeStueck: 0, arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Sägen', ruestzeitMin: 10, stueckzeitMin: 2, maschinensatzEuro: 60, zeitbezug: 'JeZuschnitt' }], einmalkosten: [], saetze: [], staffelmengen: [10, 200],
    materialpositionen: [{ artikel: '30000001', bezeichnung: '', laenge: 520, breite: 180, teileJeZuschnitt: 4, preisEuro: 5 }], teil: { artikel: nummer, index: 'A' } }
  const k = (await (await p.request.post('/api/kalkulation', { data: auftrag, headers: kopf })).json()) as { id: string; nummer: number }
  expect((await p.request.post(`/api/kalkulation/${k.id}/freigeben`, { data: { version: 1 }, headers: kopf })).status()).toBe(200)
  expect((await p.request.post(`/api/kalkulation/${k.id}/neue-version`, { data: { version: 2, grund: 'Preisstand' }, headers: kopf })).status()).toBe(201)
  return { nummer, kalkulation: k.nummer }
}

const VIEWS: { name: string; db?: boolean; open: (p: Page, t: 'light' | 'dark') => Promise<void> }[] = [
  { name: 'Launchpad', open: openLaunchpad },
  { name: 'Kalkulation', open: openKalkulation },
  { name: 'Kalkulation anlegen (leer)', open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/kalkulation'); await expect(p.getByRole('heading', { level: 1, name: 'Kalkulation anlegen' })).toBeVisible() } },
  { name: 'Mandanten mit Testdaten (SCC4)', db: true, open: async (p, t) => {
    // Systemverwalter nur für die Anzeige; Mandantenliste und Ergebnis kommen aus dem Test, das Paket mit seinem langen Text vom Host.
    await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
    await p.route('**/api/system/ich', async (r) => {
      const ich = (await (await r.fetch()).json()) as { benutzer: object; berechtigungen: string[] }
      await r.fulfill({ json: { ...ich, benutzer: { ...ich.benutzer, systemverwalter: true }, berechtigungen: [...new Set([...ich.berechtigungen, 'system.demo.zuruecksetzen'])] } })
    })
    await p.route('**/api/system/mandantenverwaltung', (r) => r.fulfill({ json: [{ nummer: '900', name: 'Demo', istDemo: true, gesperrt: false }] }))
    await p.route('**/api/system/demo/zusatz/lagerplatten', (r) => r.fulfill({ json: { angelegt: 375, vorhanden: 2, hinweise: [] } }))
    await p.goto('/#/mandanten')
    await p.getByRole('button', { name: 'Lagerplatten anlegen' }).click()
    await expect(p.getByText('Lagerplatten: 375 angelegt, 2 schon vorhanden.')).toBeVisible()
  } },
  { name: 'Kalkulationen', db: true, open: openKalkulationen },
  { name: 'Kalkulation bearbeiten', db: true, open: async (p, t) => openKalkulationBearbeiten(p, await demoKalkulation(p.request), t) },
  { name: 'Kalkulation Distanzbuchse (Fremdarbeitsgang, Einmalkosten, PE 100)', db: true, open: async (p, t) => { const l = await listenzeilen<{ nummer: number; bezeichnung: string }>(p.request, KA_ALTE_ZUERST); await openKalkulationBearbeiten(p, l.find((k) => k.bezeichnung.startsWith('Distanzbuchse'))?.nummer ?? 0, t); await p.getByRole('checkbox', { name: 'genau (ungerundet)' }).check() } },
  { name: 'Kalkulation aufgeklappt (Weitere Angaben, Nebenwerte, Rechenweg, Fehler)', db: true, open: async (p, t) => {
    await openKalkulationBearbeiten(p, await demoKalkulation(p.request), t)
    await p.getByText('Weitere Angaben').click()
    await p.getByRole('textbox', { name: 'Ausschuss' }).fill('viel')
    await p.getByRole('button', { name: 'Nebenwerte 0010' }).click()
    await p.getByRole('textbox', { name: 'Bedienanteil 0010' }).fill('0,5')
    await p.getByRole('button', { name: 'Nebenwerte 0010' }).click()
    await expect(p.getByText('Bedienanteil 0,5')).toBeVisible()
    await expect(p.getByText('Ausschuss: keine Zahl.').first()).toBeVisible()
  } },
  { name: 'Kalkulation mit offenem Rechenweg', db: true, open: async (p, t) => { await openKalkulationBearbeiten(p, await demoKalkulation(p.request), t); await p.getByRole('row', { name: /^40 Rüstkosten/ }).getByText('Rechenweg').click(); await expect(p.getByText(/^0010: 15 min/)).toBeVisible() } },
  { name: 'Kalkulation mit Material, Oberflächenhilfe und Wiederholteil', db: true, open: async (p, t) => {
    const artikel = await freigegebeneKalkulation(p, t)
    await p.goto(`/#/kalkulation/artikel/${artikel.nummer}`)
    await expect(p.getByRole('region', { name: 'Dieses Teil ist schon kalkuliert' })).toBeVisible()
    await p.getByText('Weitere Angaben').first().click()
    await p.getByRole('button', { name: 'Material hinzufügen' }).click()
    await p.getByRole('combobox', { name: 'Artikel oder Werkstoff, Material 1' }).fill('PE1000')
    await p.keyboard.press('Escape')
    await p.getByRole('button', { name: 'mehr Angaben zu Material 1' }).click()
    await expect(p.getByRole('textbox', { name: 'Endstärke nach dem Hobeln, Material 1' })).toBeVisible()
  } },
  { name: 'Kalkulation freigegeben mit Versionen', db: true, open: async (p, t) => {
    const { kalkulation } = await freigegebeneKalkulation(p, t)
    await p.goto(`/#/kalkulationen/${kalkulation}/1`)
    await expect(p.getByRole('table', { name: 'Versionen' }).locator('tbody tr')).toHaveCount(2)
    await expect(p.getByRole('region', { name: 'Zeichnung Index A' })).toBeVisible()
  } },
  { name: 'Richtpreise (KA13)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/richtpreise'); await expect(p.getByRole('link', { name: 'Materialpreise öffnen' })).toBeVisible() } },
  { name: 'Schema anlegen, Zeile aufgeklappt, Rüsten/Laufen geteilt (KS01)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/schema-anlegen'); await expect(p.getByText('Schema ist gültig.')).toBeVisible(); await p.getByRole('button', { name: 'Einzelheiten Zeile 40' }).click(); await p.getByRole('checkbox', { name: 'Rüsten/Laufen teilen' }).check(); await expect(p.getByRole('group', { name: 'Kostenarten Zeile 40' })).toBeVisible() } },
  { name: 'Detailkalkulation Welle', db: true, open: async (p, t) => { await openKalkulationBearbeiten(p, await demoWelle(p.request), t); const d = await openDetail(p, '0010'); await expect(d.getByRole('group', { name: 'te je Stück' })).not.toContainText('–') } },
  { name: 'Schnittwerte', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/schnittwerte'); await expect(p.getByRole('row', { name: /Schruppen/ }).first()).toBeVisible() } },
  { name: 'Kalkulationsschemata (KS02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/schemata'); await expect(p.getByRole('link', { name: 'FGK-PROVISION', exact: true })).toBeVisible() } },
  { name: 'Schema FGK-PROVISION (KS03)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/schemata-anzeigen'); await p.getByRole('link', { name: 'FGK-PROVISION', exact: true }).click(); await expect(p.getByText('Schema ist gültig.')).toBeVisible() } },
  { name: 'Schema anlegen (KS01)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/schema-anlegen'); await expect(p.getByRole('textbox', { name: 'Bezeichnung Zeile 150' })).toBeVisible() } },
  { name: 'Arbeitsplätze', db: true, open: openArbeitsplaetze },
  { name: 'Arbeitsplatz 3101', db: true, open: (p, t) => openArbeitsplatz(p, '3101', t) },
  { name: 'Arbeitsplatz anlegen', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/arbeitsplatz-anlegen'); await expect(p.getByLabel('Schichtmodell')).not.toHaveText('Schichtmodell wählen …') } },
  { name: 'Betriebskalender', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/betriebskalender'); await expect(p.getByRole('table', { name: /Tage ohne Kapazität/ }).locator('tbody tr').first()).toBeVisible() } },
  { name: 'Kapazitätsübersicht', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/kapazitaet'); await p.getByRole('button', { name: 'Alle aufklappen' }).click(); await expect(p.getByRole('link', { name: '3101' })).toBeVisible() } },
  { name: 'Schichtmodell ändern', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/schichtmodelle'); await p.getByRole('button', { name: 'Schichtmodell 1-Schicht bearbeiten' }).click(); await expect(p.getByLabel('Zeile 1 Tag')).toBeVisible() } },
  { name: 'Benutzer (SU01)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/benutzer'); await expect(p.getByRole('link', { name: 'demo.werker' })).toBeVisible() } },
  { name: 'Benutzer anlegen (SU01)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/benutzer/neu'); await expect(p.getByRole('checkbox', { name: /Mandant 900/ })).toBeVisible() } },
  { name: 'Rolle Kalkulator (PFCG)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/rollen'); await p.getByRole('link', { name: 'Kalkulator', exact: true }).click(); await expect(p.getByRole('checkbox', { name: 'Arbeitsplätze ändern' })).toBeVisible() } },
  { name: 'Eigenes Profil (SU3)', open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/passwort'); await expect(p.getByRole('heading', { name: 'Passwort ändern' })).toBeVisible() } },
  { name: 'Mengeneinheiten (CUNI)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/einheiten'); await expect(p.getByRole('cell', { name: 'SACK', exact: true })).toBeVisible() } },
  { name: 'Werkstoffe (MW02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/werkstoffe'); await expect(p.getByRole('link', { name: '1.0503', exact: true })).toBeVisible() } },
  { name: 'Werkstoff C45 (MW02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/werkstoffe/1.0503'); await expect(p.getByRole('heading', { level: 1, name: '1.0503 C45' })).toBeVisible() } },
  { name: 'Artikel (MM03)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel'); await expect(p.getByRole('link', { name: '30000001', exact: true })).toBeVisible() } },
  { name: 'Artikel Platte (MM02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel/30000001'); await expect(p.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^Stk · Lager/ })).toBeVisible() } },
  { name: 'Zeichnungsteil (MM02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel/50000001'); await expect(p.getByRole('table', { name: 'Zeichnungsindizes' }).getByRole('row', { name: /^B aktuell/ })).toBeVisible() } },
  { name: 'Artikel anlegen: Artikelart', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel-anlegen'); await waehleVorlage(p, 'Eigenhalbzeug', 'pressplatte') } },
  { name: 'Artikel anlegen: Werkstoffliste mit Fehler', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel-anlegen/pressplatte'); await expect(p.locator('#aa-werkstoffsuche')).toBeVisible(); await p.keyboard.press('Control+Enter'); await expect(p.locator('#aa-werkstoff-fehler')).toBeVisible() } },
  { name: 'Artikel anlegen: Werkstoff mit Sorte', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel-anlegen/pressplatte'); await waehleWerkstoff(p, 'PE 1000'); await waehle(p.locator('#mm-sorte'), 'Schwarz'); await expect(p.locator('#aa-rezyklat')).toHaveValue('Regenerat') } },
  { name: 'Artikel anlegen: Zusammenfassung', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel-anlegen/20000001'); await expect(p.locator('#mm-mass1')).toHaveValue('40'); await p.locator('#mm-mass1').fill('40,5'); await weiter(p, 'Zusammenfassung') } },
  { name: 'Vorartikel geführt freigeben (MM05)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/vorartikel/50000004'); await expect(p.locator('#aa-werkstoffsuche')).toBeVisible() } },
  { name: 'Werkstoff mit Sorten (MW02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/werkstoffe/PE1000'); await expect(p.getByRole('table', { name: 'Sorten' }).getByRole('textbox').first()).toHaveValue('REIN') } },
  { name: 'Standardzuschnitt mit Endstärke (MM02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel/40000002'); await expect(p.locator('#mm-endstaerke')).toHaveValue('18') } },
  { name: 'Vorartikel mit offener Freigabe (MM02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel/50000004'); await expect(p.getByRole('list', { name: 'Zur Freigabe fehlt' })).toBeVisible() } },
  { name: 'Vorartikel erfassen (MM05)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/vorartikel'); await expect(p.getByRole('link', { name: '50000004', exact: true })).toBeVisible(); await p.getByRole('button', { name: /^Vorartikel erfassen/ }).click(); await expect(p.locator('#ve-kunde')).toBeFocused() } },
  { name: 'Abweichungen einer bekannten Zeichnung (MM05)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await openAbweichung(p) } },
  { name: 'Index offen (MM05)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/vorartikel'); await waehle(p.locator('#va-ansicht'), 'IndexOffen'); await expect(p.getByRole('button', { name: 'Index C freigeben, Artikel 50000001' })).toBeVisible() } },
  { name: 'Archivvorschläge (MM05)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/vorartikel'); await waehle(p.locator('#va-ansicht'), 'Archivvorschlag'); await expect(p.locator('#va-frist')).toHaveValue('24') } },
  { name: 'Nummernkreise (SNRO)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/nummernkreise'); await p.getByRole('button', { name: 'Artikel Rohstoff ändern' }).click(); await expect(p.locator('#nr-bis')).toHaveValue('19999999') } },
  { name: 'Artikel mit Seiten und Sortierung (MM03)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.route(/\/api\/material\/artikel\?(?!nummer)/, (r) => r.continue({ url: `${r.request().url()}&groesse=5` })); await p.goto('/#/artikel?sortierung=-bezeichnung&seite=2'); await expect(p.getByRole('navigation', { name: 'Seiten' })).toBeVisible() } },
  { name: 'Charge anlegen mit offener Artikelsuche (MSC1)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/charge-anlegen'); await p.locator('#msc-artikel').pressSequentially('pe 1000'); await expect(p.locator('.tw-klappe [role="option"]').first()).toBeVisible() } },
  { name: 'Chargen (MSC3)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/charge-anzeigen'); await expect(p.getByRole('link', { name: '26-000006', exact: true })).toBeVisible() } },
  { name: 'Charge Zuschnitt (MSC2)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/chargen/26-000006'); await expect(p.getByLabel('Rechenweg Regeneratanteil')).toContainText('= 20 %') } },
  { name: 'Charge anlegen (MSC1)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/charge-anlegen/26-000004'); await expect(p.getByLabel('Eltern-Charge 1', { exact: true })).toHaveValue('26-000004') } },
  { name: 'Folgecharge mit Überverbrauch (MSC1)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/charge-anlegen/26-000013'); await expect(p.getByText('Aus Charge 26-000013.')).toBeVisible(); await p.getByLabel('Menge 1', { exact: true }).fill('40'); await expect(p.getByLabel('Grund für den Überverbrauch 1')).toBeVisible() } },
  { name: 'Startseite mit „Zuletzt bearbeitet“', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel/50000001'); await expect(p.locator('#mm-bezeichnung')).toHaveValue(/Lagerbuchse/); await p.goto('/#/'); await expect(p.getByRole('navigation', { name: 'Zuletzt bearbeitet' }).getByRole('link')).toHaveCount(1) } },
  { name: 'Module (SM01)', open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/module'); await expect(p.getByRole('table', { name: 'Installierte Module' })).toBeVisible() } },
  { name: 'Auswahlliste offen (Arbeitsplatz im Arbeitsgang)', db: true, open: async (p, t) => { await openKalkulationBearbeiten(p, await demoKalkulation(p.request), t); await p.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).click(); await expect(p.getByRole('option', { name: /^2101/ })).toBeVisible() } },
  { name: 'Auswahlliste ohne Treffer', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel'); await p.getByRole('combobox', { name: 'Werkstoff' }).fill('xyz'); await expect(p.getByText('Kein Werkstoff gefunden.')).toBeVisible() } },
  { name: 'Detailkalkulation: Technologie wählen', open: async (p, t) => { await openKalkulation(p, t); await p.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill(''); const d = await openDetail(p, '0010'); await expect(d.getByRole('heading', { name: 'Technologie wählen' })).toBeVisible() } },
  { name: 'Detailkalkulation: Technologie ohne Baustein und leerer Drehkopf', open: async (p, t) => { await openKalkulation(p, t); await p.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill(''); const d = await openDetail(p, '0010'); await d.getByRole('button', { name: 'Sägen' }).click(); await expect(d.getByRole('button', { name: 'Zeiten von Hand eintragen' })).toBeVisible(); await d.getByRole('button', { name: 'Drehen' }).click(); await expect(d.getByText(/Werkstoffgruppe fehlt/)).toBeVisible() } },
  { name: 'Detailkalkulation Fräsen', open: async (p, t) => { await openKalkulation(p, t); const d = await neuesFraesdetail(p, '0010'); await waehleMenue(d, 'Element hinzufügen', 'planfraesen'); await expect(d.getByRole('group', { name: 'te je Stück' })).not.toContainText('–') } },
  { name: 'Arbeitsplatz 2201 mit Arbeitsraum', db: true, open: async (p, t) => { await openArbeitsplatz(p, '2201', t); await expect(p.getByRole('region', { name: 'Arbeitsraum' })).toBeVisible() } },
  { name: 'Menü „Element hinzufügen“ im Detaildialog', db: true, open: async (p, t) => { await openKalkulationBearbeiten(p, await demoWelle(p.request), t); await openDetail(p, '0010'); await p.keyboard.press('Insert'); await expect(p.getByRole('menuitem').first()).toBeFocused() } },
  { name: 'Rückfrage mit Pflichttext (Index sperren)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel/50000001'); await p.getByRole('button', { name: 'Index A sperren' }).click(); await p.getByRole('alertdialog').getByRole('button', { name: 'Sperren' }).click(); await expect(p.getByText('Sperrgrund fehlt.')).toBeVisible() } },
  { name: 'Rückfrage bei ungesicherten Änderungen', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel-anlegen'); await bisAngaben(p, 'Handelsware', 'handelsware', ''); await p.locator('#mm-bezeichnung').fill('1'); await p.keyboard.press('F3'); await expect(p.getByRole('alertdialog', { name: 'Ungesicherte Änderungen' })).toBeVisible() } },
  { name: 'Verwendungsnachweis (MB56)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/verwendung/26-000003'); await expect(p.getByRole('table', { name: 'Vorwärts: wohin?' }).getByRole('link', { name: '26-000006' })).toBeVisible() } },
  { name: 'Betriebsmittel (CF03)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/betriebsmittel-anzeigen'); await expect(p.getByRole('link', { name: 'BM-00006', exact: true })).toBeVisible() } },
  { name: 'Kundenform (CF02)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/betriebsmittel/BM-00006'); await expect(p.locator('#cf-kunde')).toHaveValue('Demokunde 10001') } },
  { name: 'Betriebsmittel anlegen (CF01)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/betriebsmittel-anlegen'); await expect(p.getByLabel('Nummer')).toHaveAttribute('placeholder', /^BM-/) } },
  { name: 'Energiepreise (OP4E)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/energiepreise'); await expect(p.getByText('Gilt heute').first()).toBeVisible() } },
  { name: 'Arbeitsplatz 3101 Energie', db: true, open: async (p, t) => { await openArbeitsplatz(p, '3101', t); await expect(p.getByLabel('Rechenweg Energiekosten')).toContainText('Strom') } },
  { name: 'Gruppen und Schichtmodelle', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/schichtmodelle'); await expect(p.getByRole('cell', { name: '2-Schicht Mo–Fr', exact: true })).toBeVisible() } },
  { name: 'Automatiken und Vorgaben für Aufgaben (SM36)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/automatiken'); await expect(p.getByRole('textbox', { name: 'Frist Artikel freigeben' })).toHaveValue('16') } },
  ...BAUGRUPPENANSICHTEN.map((a) => ({ name: `Baugruppen: ${a.name}`, db: true, open: a.open })),
  ...ANFRAGEANSICHTEN.map((a) => ({ name: `Anfragen: ${a.name}`, db: true, open: (p: Page, t: 'light' | 'dark') => a.open(p, t, () => eineMappe(p)) })),
  ...NACHKALKULATIONSANSICHTEN.map((a) => ({ name: `Nachkalkulation: ${a.name}`, db: true, open: (p: Page, t: 'light' | 'dark') => a.open(p, t, () => eineNachmappe(p)) })),
  ...PARTNERANSICHTEN.map((a) => ({ name: `Partner: ${a.titel}`, db: true, open: a.open })),
  ...LEITUNGSANSICHTEN.map((a) => ({ name: `Leitung: ${a.name}`, db: true, open: a.open })),
  ...PREISANSICHTEN.map((a) => ({ name: `Preise: ${a.titel}`, db: true, open: a.open })),
  ...ANGEBOTSANSICHTEN.map((a) => ({ name: `Angebote: ${a.titel}`, db: true, open: a.open })),
  ...ABSCHLUSSANSICHTEN.map((a) => ({ name: `Angebote: ${a.titel}`, db: true, open: a.open })),
  { name: 'Aufträge: mehrere Termine je Position (VA05)', db: true, open: async (p, t) => {
    await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
    await p.route((u) => u.pathname === '/api/auftrag/auftraege', async (r) => {
      const antwort = await r.fetch()
      const l = (await antwort.json()) as { zeilen: Record<string, unknown>[] }
      const termine = { art: 'Auftrag', rahmenstatus: null, termin: '2027-02-01', terminBis: '2027-02-15', termine: 2, offen: 1, einzeltermine: [
        { position: 10, bezeichnung: 'Distanzbuchse', termin: '2027-02-01', wunschtermin: null }, { position: 20, bezeichnung: 'Gleitleiste mit langer Bezeichnung für die Zuführung links', termin: '2027-02-15', wunschtermin: null },
        { position: 30, bezeichnung: 'Ring', termin: null, wunschtermin: '2027-02-20' }] }
      await r.fulfill({ response: antwort, json: { ...l, zeilen: l.zeilen.map((z, i) => (i === 0 ? { ...z, ...termine } : z)) } })
    })
    await p.goto('/#/auftraege')
    await p.getByRole('button', { name: /^Termine je Position/ }).click()
    await expect(p.getByText('30 Ring: noch kein Termin, Wunsch 20.02.2027')).toBeVisible()
  } },
  ...AUFTRAGSANSICHTEN.map((a) => ({ name: `Aufträge: ${a.titel}`, db: true, open: a.open })),
  ...RAHMENAUFTRAGSANSICHTEN.map((a) => ({ name: `Rahmen: ${a.titel}`, db: true, open: a.open })),
  ...FERTIGUNGSANSICHTEN.map((a) => ({ name: `Fertigung: ${a.titel}`, db: true, open: a.open })),
  ...UEBERFUEHRUNGSANSICHTEN.map((a) => ({ name: `Überführung: ${a.titel}`, db: true, open: a.open })),
  ...FIRMENDATENANSICHTEN.map((a) => ({ name: `Firmendaten: ${a.titel}`, db: true, open: a.open })),
  ...BELEGVORLAGENANSICHTEN.map((a) => ({ name: `Belegvorlagen: ${a.titel}`, db: true, open: a.open })),
  ...BELEGANGABENANSICHTEN.map((a) => ({ name: a.titel, db: true, open: a.open })),
  ...VERSCHNITTANSICHTEN.map((a) => ({ name: a.titel, db: true, open: a.open })),
  ...PRESSENANSICHTEN.map((a) => ({ name: a.titel, db: true, open: a.open })),
  ...DUBLETTENANSICHTEN.map((a) => ({ name: `Dubletten: ${a.titel}`, db: true, open: a.open })),
  ...DOKUMENTANSICHTEN.map((a) => ({ name: `Dokumente: ${a.titel}`, db: true, open: a.open })),
  ...UPDATEANSICHTEN.map((a) => ({ name: `Update (SPAM): ${a.titel}`, db: true, open: a.open })),
  { name: SICHERUNGSANSICHT.titel, db: true, open: SICHERUNGSANSICHT.open },
]

/** Als Arbeitsvorbereitung: Demoaufgaben legt der Wächter Sekunden nach dem Start bzw. Zurücksetzen an. */
const AUFGABEN: typeof VIEWS = [
  { name: 'Startseite mit Aufgaben', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/'); await expect(p.getByRole('navigation', { name: 'Meine Aufgaben' }).getByRole('link').first()).toBeVisible() } },
  { name: 'Vorschläge im Befehlsfeld', open: async (p, t) => { await openLaunchpad(p, t); await p.getByRole('combobox', { name: 'Transaktionscode' }).fill('schn'); await p.keyboard.press('ArrowDown'); await expect(p.getByRole('option', { selected: true })).toBeVisible() } },
  { name: 'Startseite mit aufgeklapptem „Einrichten“', open: async (p, t) => { await openLaunchpad(p, t); for (const s of await p.locator('.tw-verz summary').all()) await s.click(); await expect(funktion(p, 'KA11')).toBeVisible() } },
  { name: 'Meine Aufgaben mit Zurückstellen und Fehler (SBWP)', db: true, open: async (p, t) => {
    await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
    await p.goto('/#/aufgaben')
    await p.getByRole('button', { name: 'Mehr zu Aufgabe PM-00001' }).click()
    await p.getByRole('button', { name: 'Zurückstellen' }).click()
    const form = p.getByRole('form', { name: 'Zurückstellen' })
    await form.getByRole('button', { name: 'Zurückstellen' }).click()
    await expect(form.getByRole('alert')).toHaveText('Die Begründung fehlt.')
  } },
]

const NUR_LESEN: typeof VIEWS = [
  { name: 'Artikel nur lesen (MM03)', db: true, open: async (p, t) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto('/#/artikel/30000001'); await expect(p.getByText('Nur Anzeige.')).toBeVisible(); await expect(p.locator('#mm-bezeichnung')).toHaveValue(/Platte/) } },
  { name: 'Kalkulation und Detail nur lesen', db: true, open: async (p, t) => { await openKalkulationBearbeiten(p, await demoWelle(p.request), t); const d = await openDetail(p, '0010'); await expect(d.getByRole('group', { name: 'te je Stück' })).toContainText('2,53') } },
]

pruefe(VIEWS)
test.describe('Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })
  pruefe(AUFGABEN)
})
for (const rolle of ['vertrieb', 'av', 'werker'] as const) {
  test.describe(`Rückfragen als ${rolle}`, () => {
    test.use({ rolle })
    pruefe(RUECKFRAGENANSICHTEN.filter((a) => a.rolle === rolle).map((a) => ({ name: `Rückfragen: ${a.titel}`, db: true, open: a.open })))
  })
}
test.describe('nur lesen', () => {
  test.use({ rolle: 'lesen' })
  pruefe(NUR_LESEN)
})

/** Schaltet um wie der Knopf in der Kopfleiste. Der Klick endet an der Anwendung: Offene Listen und Menüs, die auf Klicks daneben hören, bleiben offen. */
async function schalteDunkel(page: Page) {
  await page.evaluate(() => {
    const knopf = document.querySelector<HTMLElement>('button[aria-label="Dunkle Darstellung"][aria-pressed="false"]')
    if (!knopf) throw new Error('Der Knopf für die dunkle Darstellung fehlt.')
    document.body.addEventListener('click', (e) => e.stopPropagation(), { once: true })
    knopf.click()
  })
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark')
  // Farben laufen über; mitten darin gemessene Kontraste gibt es in keinem der beiden Schemata.
  await page.evaluate(() => Promise.all(document.getAnimations().filter((x) => x.effect?.getComputedTiming().endTime !== Infinity).map((x) => x.finished.catch(() => undefined))))
}

/** Eine Ansicht, einmal geöffnet und in beiden Farbschemata geprüft. Der Vermerk je Schema geht in die Zählung der Prüfung auf GitHub (tools/pruefung.mjs). */
function pruefe(views: typeof VIEWS) {
  for (const view of views) {
    test(`axe · ${view.name} · Hell und Dunkel`, async ({ page, request }, info) => {
      if (view.db) test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await view.open(page, 'light')
      for (const theme of ['light', 'dark'] as const) {
        if (theme === 'dark') await schalteDunkel(page)
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
        const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
        const relevant = result.violations.filter((v) => !(v.id in KNOWN_EXCEPTIONS))
        const blocking = relevant.filter((v) => v.impact === 'critical' || v.impact === 'serious')
        const summary = relevant.map((v) => `${v.impact} ${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(' ')).slice(0, 3).join(' | ')})`)
        if (summary.length) await info.attach(`axe ${theme}`, { body: summary.join('\n'), contentType: 'text/plain' })
        info.annotations.push({ type: 'axe', description: theme })
        // soft: Ein Verstoß im hellen Schema verdeckt keinen im dunklen.
        expect.soft(blocking.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(' | ')}`), theme).toEqual([])
      }
    })
  }
}

test.describe('Prüfmittel', () => {
  // Drei Ansichten zeigen Abgelehntes.
  test.use({ expectedConsoleErrors: [/status of 40[09] .*\/api\/pruefmittel\//] })
  pruefe(PRUEFMITTELANSICHTEN.map((a) => ({ name: `Prüfmittel: ${a.titel}`, db: true, open: a.open })))
})

test.describe('Qualität', () => {
  pruefe(QUALITAETSANSICHTEN.map((a) => ({ name: `Qualität: ${a.titel}`, db: true, open: a.open })))
})

test.describe('Werkzeuge', () => {
  test.use({ expectedConsoleErrors: [/status of 400 .*\/api\/werkzeuge\//] })
  pruefe([...WERKZEUGANSICHTEN, ...RUESTANSICHTEN].map((a) => ({ name: `Werkzeuge: ${a.titel}`, db: true, open: a.open })))
})

test.describe('ohne Anmeldung', () => {
  test.use({ storageState: ANONYM, expectedConsoleErrors: [/status of 401/] })
  for (const [theme, dev] of [['light', false], ['dark', false], ['light', true], ['dark', true]] as const) {
    // Dev mit Partnerumgebung: Umgebungswahl, Badge, Kante und Linie, Entwicklungshinweis in der Kopfleiste; dazu eine
    // falsche Anmeldung (Fehlermeldung mit Umgebung) und das angezeigte Passwort.
    test(`axe · Anmeldung${dev ? ' Dev mit Umgebungswahl und Fehler' : ''} · ${theme === 'light' ? 'Hell' : 'Dunkel'}`, async ({ page }, info) => {
      if (dev) await page.route('**/api/system/anmeldung', (r) => r.fulfill({ status: 401, contentType: 'application/problem+json', body: JSON.stringify({ title: 'Anmeldung nicht möglich', status: 401, detail: 'Anmeldename oder Passwort falsch.' }) }))
      await openAnmeldung(page, theme, dev ? DEV_MIT_PARTNER : {})
      if (dev) {
        await expect(page.getByRole('navigation', { name: 'Umgebung' })).toBeVisible()
        await page.getByLabel('Anmeldename').fill('demo.kalkulator')
        await page.getByRole('textbox', { name: 'Passwort', exact: true }).fill('falsch')
        await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
        await expect(page.locator('#login-fehler')).toContainText('Umgebung Entwicklung')
        await page.getByRole('button', { name: 'Anzeigen' }).click()
      }
      await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
      const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
      const blocking = result.violations.filter((v) => v.impact === 'critical' || v.impact === 'serious')
      if (result.violations.length) await info.attach('axe', { body: result.violations.map((v) => `${v.impact} ${v.id}: ${v.help}`).join('\n'), contentType: 'text/plain' })
      expect(blocking.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(' | ')}`)).toEqual([])
    })
  }
})
