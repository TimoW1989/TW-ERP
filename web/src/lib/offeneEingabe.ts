import { createContext, useEffect, useEffectEvent, type RefObject } from 'react'

/** Meldung, die ein Steuerelement selbst an sein Field gibt (nicht zugeordneter Text). */
export const Feldmeldung = createContext<((text: string | null) => void) | null>(null)

const dialogUm = (n: EventTarget | null) => (n instanceof Element ? n.closest('[role="dialog"], dialog') : null)

/** „Sichern und Vorschau“, „Gleich anlegen Strg+Enter“; nicht „Verlassen ohne Sichern“. */
const SICHERT = /Strg\+(S|Enter)|(?<!ohne )\bsichern\b/i

/** Sichern oder eine andere Hauptaktion: Strg+S, Strg+Enter, Absenden, hervorgehobener Knopf, einer, der im Text das Sichern nennt, oder einer mit
 *  `data-hauptaktion`, der die Eingaben weitergibt. */
function istHauptaktion(e: Event): boolean {
  if (e instanceof KeyboardEvent) return (e.ctrlKey || e.metaKey) && !e.altKey && !e.repeat && (e.key.toLowerCase() === 's' || e.key === 'Enter')
  if (e.type === 'submit') return true
  const knopf = e.target instanceof Element ? e.target.closest<HTMLButtonElement>('button.tw-btn') : null
  return knopf !== null && !knopf.disabled && (knopf.matches('.tw-btn-emphasized, [data-hauptaktion]') || SICHERT.test(knopf.textContent))
}

/** Dieselbe Hauptaktion noch einmal auslösen, nachdem sie angehalten war. */
export function wiederholer(e: Event): () => void {
  const ziel = e.target instanceof Element ? e.target : document.body
  if (e instanceof KeyboardEvent) {
    const { key, code, ctrlKey, metaKey, shiftKey } = e
    return () => { (ziel.isConnected ? ziel : document.body).dispatchEvent(new KeyboardEvent('keydown', { key, code, ctrlKey, metaKey, shiftKey, bubbles: true, cancelable: true })) }
  }
  if (e.type === 'submit') {
    const ausloeser = e instanceof SubmitEvent ? e.submitter : null
    return () => {
      if (!(ziel instanceof HTMLFormElement) || !ziel.isConnected) return
      if (ausloeser?.isConnected) ziel.requestSubmit(ausloeser)
      else ziel.requestSubmit()
    }
  }
  const knopf = ziel.closest('button')
  return () => { if (knopf?.isConnected) knopf.click() }
}

/**
 * Text, der noch keinem Eintrag zugeordnet ist, darf beim Sichern nicht still verschwinden: Solange `offen`, hält die Hauptaktion derselben Seite oder
 * desselben Dialogs an, wenn `haelt` das bestätigt (es darf den Text auch noch zuordnen), und der Fokus geht in das Feld.
 * `wartet`: Die Zuordnung läuft noch; das Feld holt die Aktion selbst nach (`wiederholer`), der Fokus bleibt.
 */
export function useOffeneEingabe(rahmen: RefObject<HTMLElement | null>, offen: boolean, haelt: (e: Event) => boolean | 'wartet') {
  const pruefe = useEffectEvent((e: Event) => {
    if (!istHauptaktion(e) || !rahmen.current || dialogUm(e.target) !== dialogUm(rahmen.current)) return
    const halt = haelt(e)
    if (!halt) return
    e.preventDefault()
    e.stopImmediatePropagation()
    if (halt !== 'wartet') rahmen.current.querySelector<HTMLElement>('input, button')?.focus()
  })
  useEffect(() => {
    if (!offen) return
    const an = (e: Event) => pruefe(e)
    const arten = ['keydown', 'click', 'submit'] as const
    for (const art of arten) window.addEventListener(art, an, true)
    return () => { for (const art of arten) window.removeEventListener(art, an, true) }
  }, [offen])
}
