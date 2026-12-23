import type { Page } from '@playwright/test'
import { AN, anfrageLoeschen } from './anfrage-ansichten'
import { demoWelle, expect, mitDatenbank, OHNE_DB, tcodeFeld, test, testnummer } from './fixtures'

// Anlegen-Transaktionen öffnen immer leer: aus einem geöffneten Satz, mit und ohne /n, mit „Zurück“ und noch einmal auf derselben Seite.
// Ungesicherte Eingaben gehen dabei nur nach der Rückfrage verloren.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const frage = (page: Page) => page.getByRole('alertdialog', { name: 'Ungesicherte Änderungen' })
async function transaktion(page: Page, code: string) {
  await tcodeFeld(page).fill(code)
  await tcodeFeld(page).press('Enter')
}
const nummerAus = async (page: Page) => Number(/1\d{6}/.exec(await page.getByRole('heading', { level: 1 }).innerText())?.[0])

test('KA21 nach dem Anlegen: leere Maske, die zweite Anfrage überschreibt die erste nicht', async ({ page, request }, info) => {
  const kennung = testnummer(info)
  const nummern: number[] = []
  try {
    await page.goto('/#/anfrage-anlegen')
    for (const [i, code] of ['ka21', '/nKA21', ''].entries()) {
      await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
      await page.locator('#an-kundenreferenz').fill(`${kennung}-${i}`)
      await page.keyboard.press('Control+s')
      await expect(page.getByText(/Anfrage 1\d{6} angelegt\./)).toBeVisible()
      nummern.push(await nummerAus(page))
      if (!code) break
      await transaktion(page, code)
      await expect(page.getByRole('heading', { level: 1, name: 'Anfrage anlegen' })).toBeVisible()
      await expect(page.locator('#an-kunde')).toHaveValue('')
      await expect(page.locator('#an-kundenreferenz')).toHaveValue('')
      await expect(page.getByText(/angelegt\./)).toHaveCount(0)
    }
    expect(new Set(nummern).size).toBe(3)
    for (const [i, n] of nummern.entries()) expect(((await (await request.get(`${AN}/${n}`)).json()) as { kundenreferenz: string }).kundenreferenz).toBe(`${kennung}-${i}`)

    // Zurück führt über die leere Maske zur vorigen Anfrage; deren Meldung und Inhalt sind die eigenen.
    await page.goBack()
    await expect(page.locator('#an-kunde')).toHaveValue('')
    await page.goBack()
    await expect(page.locator('#an-kundenreferenz, h1').first()).toBeVisible()
    await expect(page.getByRole('heading', { level: 1 })).toContainText(String(nummern[1]))
    await expect(page.getByText(/angelegt\./)).toHaveCount(0)
  } finally {
    for (const n of nummern) if (n) await anfrageLoeschen(request, n)
  }
})

/** Geöffneter Satz, Code zum Anlegen und ein Feld, das danach leer sein muss. */
const SEITEN: { code: string; satz: string; feld: string }[] = [
  { code: 'MW01', satz: '/#/werkstoffe/1.0503', feld: '#mw-kurzname' },
  { code: 'CF01', satz: '/#/betriebsmittel/BM-00001', feld: '#cf-bezeichnung' },
  { code: 'MSC1', satz: '/#/chargen/26-000013', feld: '#msc-herkunftsbeleg' },
  { code: 'BP01', satz: '/#/partner/100001', feld: '#bn-name' },
  { code: 'KA01', satz: '', feld: '#ka-bezeichnung' },
]
for (const s of SEITEN) {
  test(`${s.code}: aus einem geöffneten Satz leer; mit Eingaben fragt ein weiterer Aufruf`, async ({ page, request }) => {
    await page.goto(s.satz || `/#/kalkulationen/${await demoWelle(request)}`)
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await transaktion(page, s.code)
    const feld = page.locator(s.feld)
    await expect(feld).toHaveValue('')
    await feld.fill('77')
    await transaktion(page, `/n${s.code}`)
    await frage(page).getByRole('button', { name: 'Weiter bearbeiten' }).click()
    await expect(feld).toHaveValue('77')
    await transaktion(page, s.code)
    await frage(page).getByRole('button', { name: 'Verlassen ohne Sichern' }).click()
    await expect(feld).toHaveValue('')
  })
}

test('KA21: gleiche Kundenreferenz beim selben Kunden zeigt die vorhandene Anfrage, sperrt aber nicht', async ({ page, request }, info) => {
  const kennung = testnummer(info)
  const angelegt = await request.post(AN, { data: { kopf: { kunde: `Demokunde ${kennung}`, kundenreferenz: `REF ${kennung}-A`, preiseinheit: 1 }, zeilen: [] } })
  expect(angelegt.status()).toBe(201)
  const { anfrage } = (await angelegt.json()) as { anfrage: { nummer: number } }
  const nummern = [anfrage.nummer]
  try {
    await page.goto('/#/anfrage-anlegen')
    await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
    await page.locator('#an-kundenreferenz').fill(` ref${kennung.toLowerCase()} -a`)
    const link = page.getByRole('link', { name: `Anfrage ${anfrage.nummer}` })
    await expect(link).toHaveAttribute('href', new RegExp(`${anfrage.nummer}$`))
    await page.locator('#an-kundenreferenz').fill(`REF ${kennung}-B`)
    await expect(link).toHaveCount(0)
    await page.locator('#an-kundenreferenz').fill(`REF ${kennung}-A`)
    await expect(link).toBeVisible()
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/Anfrage 1\d{6} angelegt\./)).toBeVisible()
    nummern.push(await nummerAus(page))
  } finally {
    for (const n of nummern) if (n) await anfrageLoeschen(request, n)
  }
})
