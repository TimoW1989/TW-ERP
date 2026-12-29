import { Linter } from 'eslint'
import tseslint from 'typescript-eslint'
import { describe, expect, it } from 'vitest'
import { ereigniswert } from './eslint-ereignis.mjs'

const funde = (code) => new Linter().verify(code, [{
  files: ['**/*.tsx'], languageOptions: { parser: tseslint.parser, parserOptions: { ecmaFeatures: { jsx: true } } },
  plugins: { twerp: { rules: { ereigniswert } } }, rules: { 'twerp/ereigniswert': 'error' },
}], 'a.tsx').map((m) => m.ruleId ?? m.message)

describe('Lint-Regel ereigniswert', () => {
  it.each([
    'const f = (e) => setForm((x) => ({ ...x, name: e.target.value }))',
    'const f = (feld) => (e) => { setForm((x) => ({ ...x, [feld]: e.currentTarget.value })) }',
    'const f = (e) => setWahl((x) => (e.target.checked ? [...x, 1] : x))',
    'const f = (e) => setDateien((x) => [...x, ...(e.target.files ?? [])])',
    'const f = (e) => setForm(function (x) { return { ...x, art: (e.target as HTMLSelectElement).value } })',
    'const f = (e) => setForm((x) => ({ ...x, name: e!.target!["value"] }))',
    'const f = (e) => { const feld = e.target; setForm((x) => ({ ...x, name: feld.value })) }',
    'const f = ({ target }) => setForm((x) => ({ ...x, name: target.value }))',
    'const f = (e) => { const { target } = e; setForm((x) => ({ ...x, name: target.value })) }',
    'const f = (e) => setForm((x) => { const { value } = e.target; return { ...x, name: value } })',
    'const f = (e) => setForm((x) => { const { value: wert } = e.currentTarget as HTMLInputElement; return { ...x, name: wert } })',
    'const f = (e) => setForm((x) => { const { target: { checked } } = e; return { ...x, an: checked } })',
    'const f = ({ target: feld }) => setForm((x) => ({ ...x, name: feld.value }))',
    'const f = (e) => { const { target: feld } = e; setForm((x) => ({ ...x, name: feld.value })) }',
    'const a = <input onChange={(e) => aendere(1, (x) => ({ ...x, name: e.target.value }))} />',
  ])('meldet: %s', (code) => { expect(funde(code)).toEqual(['twerp/ereigniswert']) })
  it.each([
    'const f = (e) => { const wert = e.target.value; setForm((x) => ({ ...x, name: wert })) }',
    'const f = (e) => setName(e.target.value)',
    'const f = (e) => { const { value } = e.target; setForm((x) => ({ ...x, name: value })) }',
    'const f = ({ target: { value } }) => setForm((x) => ({ ...x, name: value }))',
    'const f = (e) => setForm((x) => { const { name } = e.target; return { ...x, name } })',
    'const f = (e) => setForm({ ...form, name: e.target.value })',
    'const f = (e) => { void lies(e.target.files).then(() => { e.target.value = "" }) }',
    'liste.map((zeile) => <input onChange={(e) => setName(e.target.value)} />)',
    'const f = (x) => liste.map((y) => x.target.name + y)',
    'const f = (stufe) => liste.map(() => stufe.value)',
  ])('lässt zu: %s', (code) => { expect(funde(code)).toEqual([]) })
})
