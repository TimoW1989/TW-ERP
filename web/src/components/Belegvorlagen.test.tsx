// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { BelegvorlagenPage } from '../pages/BelegvorlagenPage'
import { mitRechten } from '../testdaten/ich'
import { Dokumentekarte } from './dokumente/Dokumentekarte'

const antwort = (daten: unknown, status = 200) => new Response(status === 204 ? null : JSON.stringify(daten), { status, headers: { 'Content-Type': 'application/json' } })
const gesendet: { methode: string; pfad: string; koerper: unknown }[] = []
const kopf = { absenderzeile: 'Prüfwerk', kopfzeilen: null, zusatz: 'Früherer Fuß', zusatzEn: null, zusatzPruefen: true, logo: null, version: 3 }
const text = { id: 't1', kennung: 'ANG-KOPF', belegart: 'Angebot', platz: 'Kopf', sprache: 'De', bezeichnung: 'Einleitung', text: 'Hallo', partner: null, partnername: null, vorgabe: true, version: 2 }
const dokument = (art: string, id: string) => ({ id, art, dateiname: `${id}.pdf`, stand: 1, versionen: [{ nummer: 1, dateiname: `${id}.pdf`, groesse: 10, ansicht: true, abgelegtAm: '2026-12-23T08:00:00Z', abgelegtVon: 'x', grund: null }], entfernt: null })

beforeEach(() => {
  gesendet.length = 0
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
  HTMLElement.prototype.scrollIntoView = () => undefined
  vi.stubGlobal('fetch', vi.fn((ziel: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    const pfad = ziel.split('?')[0] ?? ''
    if (methode !== 'GET') {
      const koerper: unknown = typeof init?.body === 'string' ? JSON.parse(init.body) : null
      gesendet.push({ methode, pfad: ziel, koerper })
      if (pfad.endsWith('/textbausteine')) return Promise.resolve(antwort({ title: 'Textbaustein ungültig', detail: 'Falsch.', errors: { text: ['Unbekannter Platzhalter {Preis}.'] } }, 400))
      return Promise.resolve(antwort({ ...kopf, version: 4 }))
    }
    if (pfad.endsWith('/druck/stamm')) return Promise.resolve(antwort({ belegarten: [{ wert: 'Angebot', text: 'Angebot' }], platzhalter: ['GueltigBis'], saetze: [{ platz: 'Zahlungsfrist', de: 'Zahlungsfristen zählen ab Rechnungsdatum.', en: 'x' }, { platz: 'Verpackung', de: null, en: null }], logo: { maxBytes: 1048576, maxKante: 2000 } }))
    if (pfad.endsWith('/briefkopf')) return Promise.resolve(antwort(kopf))
    if (pfad.endsWith('/textbausteine')) return Promise.resolve(antwort([text]))
    if (pfad.endsWith('/dms/stamm')) return Promise.resolve(antwort({ maxMegabyte: 50, endungen: ['.pdf'] }))
    if (pfad.endsWith('/dokumente')) return Promise.resolve(antwort({ objekt: { bezeichnung: 'A', darfAblegen: true, darfEntfernen: true, festgeschrieben: null, darfFestesAendern: true }, dokumente: [dokument('Angebot', 'beleg'), dokument('Sonstiges', 'notiz')] }))
    return Promise.resolve(antwort([]))
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('sichert den Briefkopf mit der gelesenen Version und weist auf die fachkundige Prüfung hin', async () => {
  render(mitRechten(['druck.vorlage.aendern', 'partner.stamm.sehen'], <BelegvorlagenPage />))
  const zeile = await screen.findByLabelText(/^Absenderzeile/)
  await waitFor(() => expect((zeile as HTMLInputElement).value).toBe('Prüfwerk'))
  expect(screen.getByText('Fachkundig prüfen.')).toBeTruthy()
  fireEvent.change(zeile, { target: { value: 'Prüfwerk GmbH' } })
  expect(screen.getByText('Zeigt den gesicherten Stand, nicht die Eingaben links.')).toBeTruthy()
  fireEvent.keyDown(window, { key: 's', ctrlKey: true })
  await screen.findByText('Briefkopf gesichert.')
  expect(gesendet).toEqual([{ methode: 'PUT', pfad: '/api/druck/briefkopf', koerper: { absenderzeile: 'Prüfwerk GmbH', kopfzeilen: '', zusatz: 'Früherer Fuß', zusatzEn: '', zusatzPruefen: true, version: 3 } }])
})

it('meldet den übernommenen Seitenfuß, bis ihn jemand geprüft oder geändert hat', async () => {
  render(mitRechten(['druck.vorlage.aendern', 'partner.stamm.sehen'], <BelegvorlagenPage />))
  expect(await screen.findByText('Früheren Seitenfuß prüfen.')).toBeTruthy()
  fireEvent.click(screen.getByRole('button', { name: 'Geprüft' }))
  await waitFor(() => expect(gesendet[0]?.koerper).toMatchObject({ zusatz: 'Früherer Fuß', zusatzPruefen: false }))
  await waitFor(() => expect(screen.getByRole<HTMLButtonElement>('button', { name: /^Briefkopf sichern/ }).disabled).toBe(false))
  fireEvent.change(screen.getByLabelText(/^Zusatz im Seitenfuß/), { target: { value: 'Kurz' } })
  fireEvent.click(screen.getByRole('button', { name: /^Briefkopf sichern/ }))
  await waitFor(() => expect(gesendet[1]?.koerper).toMatchObject({ zusatz: 'Kurz', zusatzPruefen: false }))
})

it('überträgt kein unpassendes Logo', async () => {
  render(mitRechten(['druck.vorlage.aendern', 'partner.stamm.sehen'], <BelegvorlagenPage />))
  await waitFor(() => expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Logo wählen' }).disabled).toBe(false))
  fireEvent.change(screen.getByTestId('bv-logo'), { target: { files: [new File(['<svg/>'], 'logo.svg')] } })
  expect((await screen.findByRole('alert')).textContent).toBe('Das Logo muss eine PNG- oder JPEG-Datei sein.')
  expect(gesendet).toEqual([])
})

it('zeigt Feldfehler des Servers am Text; ein Positionstext hat keine Vorgabe', async () => {
  render(mitRechten(['druck.vorlage.aendern', 'partner.stamm.sehen'], <BelegvorlagenPage />))
  fireEvent.click(await screen.findByRole('button', { name: 'Textbaustein hinzufügen' }))
  const dialog = within(document.querySelector('dialog') as HTMLElement)
  fireEvent.change(dialog.getByLabelText(/^Text/), { target: { value: 'Preis {Preis}' } })
  fireEvent.submit(document.querySelector('dialog form') as HTMLElement)
  expect(await dialog.findByText('Unbekannter Platzhalter {Preis}.')).toBeTruthy()
  expect(gesendet[0]?.koerper).toMatchObject({ platz: 'Kopf', sprache: 'De', text: 'Preis {Preis}', partner: null, version: 0 })
})

it('ein ausgegebener Beleg hat in der Dokumentliste keine Knöpfe zum Ändern', async () => {
  render(mitRechten(['dms.dokument.sehen', 'dms.dokument.ablegen'], <Dokumentekarte objekt={{ modul: 'm', objektart: 'o', schluessel: '1' }} />))
  expect(await screen.findByText('Ausgegebener Beleg, unveränderlich')).toBeTruthy()
  expect(screen.getByRole('button', { name: 'Neue Version von notiz.pdf' })).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Neue Version von beleg.pdf' })).toBeNull()
  expect(screen.queryByRole('button', { name: 'beleg.pdf entfernen' })).toBeNull()
  expect(screen.getByRole('link', { name: 'beleg.pdf herunterladen' })).toBeTruthy()
})
