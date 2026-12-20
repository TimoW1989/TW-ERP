import AxeBuilder from '@axe-core/playwright'
import type { Page } from '@playwright/test'
import { expect, openKalkulation, openLaunchpad, test } from './fixtures'

// Barrierefreiheit (axe-core) auf Launchpad und Kalkulation, je Hell und Dunkel.
// Verstöße der Schwere critical/serious lassen den Test scheitern; moderate/minor stehen nur im Bericht.
// Ausnahmen nur mit Begründung eintragen.
const KNOWN_EXCEPTIONS: Record<string, string> = {}

const VIEWS: { name: string; open: (p: Page, t: 'light' | 'dark') => Promise<void> }[] = [
  { name: 'Launchpad', open: openLaunchpad },
  { name: 'Kalkulation', open: openKalkulation },
]

for (const theme of ['light', 'dark'] as const) {
  for (const view of VIEWS) {
    test(`axe · ${view.name} · ${theme === 'light' ? 'Hell' : 'Dunkel'}`, async ({ page }, info) => {
      await view.open(page, theme)
      await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
      const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
      const relevant = result.violations.filter((v) => !(v.id in KNOWN_EXCEPTIONS))
      const blocking = relevant.filter((v) => v.impact === 'critical' || v.impact === 'serious')
      const summary = relevant.map((v) => `${v.impact} ${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(' ')).slice(0, 3).join(' | ')})`)
      if (summary.length) await info.attach('axe', { body: summary.join('\n'), contentType: 'text/plain' })
      expect(blocking.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(' | ')}`)).toEqual([])
    })
  }
}
