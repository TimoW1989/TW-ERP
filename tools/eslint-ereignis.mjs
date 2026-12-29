// Eigene ESLint-Regel: den Feldwert eines Ereignisses nicht erst in einer inneren Funktion lesen. React rechnet
// setX((alt) => …) oft erst später aus. Hat inzwischen etwas anderes neu gezeichnet, steht im Feld wieder der alte
// Wert, und die Eingabe geht verloren. Also vorher: const wert = e.target.value
const FELD = new Set(['target', 'currentTarget'])
const WERT = new Set(['value', 'valueAsNumber', 'valueAsDate', 'checked', 'files', 'selectedOptions', 'selectedIndex'])
const FUNKTION = new Set(['ArrowFunctionExpression', 'FunctionExpression', 'FunctionDeclaration'])

const name = (n) => (n.type !== 'MemberExpression' ? undefined : n.computed ? n.property.value : n.property.name)
/** Ohne Klammern, die nur TypeScript kennt: (e.target as HTMLInputElement), e.target! */
const kern = (n) => (n && ['TSAsExpression', 'TSNonNullExpression', 'TSTypeAssertion', 'TSSatisfiesExpression', 'ChainExpression'].includes(n.type) ? kern(n.expression) : n)
const istFeld = (n) => n?.type === 'MemberExpression' && FELD.has(name(n))
const funktion = (n) => { let k = n.parent; while (k && !FUNKTION.has(k.type)) k = k.parent; return k ?? null }

export const ereigniswert = {
  meta: {
    type: 'problem',
    schema: [],
    messages: { vorher: 'Feldwert vorher lesen: „const wert = e.target.value“, dann erst in der inneren Funktion verwenden. Sonst kann Getipptes verloren gehen.' },
  },
  create(context) {
    const variable = (id) => {
      for (let s = context.sourceCode.getScope(id); s; s = s.upper) if (s.set.has(id.name)) return s.set.get(id.name)
      return undefined
    }
    /** Gehört die Variable einer äußeren Funktion, wird sie hier also später gelesen? */
    const vonAussen = (id) => {
      const def = variable(id)?.defs[0]
      if (!def) return undefined
      const eigen = def.type === 'Parameter' ? def.node : funktion(def.node)
      return eigen && eigen !== funktion(id) ? def : undefined
    }
    /** Unter welchem Namen zerlegt ein Muster die Variable heraus? „target“ bei ({ target }) und ({ target: feld }). */
    const zerlegt = (def) => { const p = def.name.parent; return p?.type === 'Property' ? p.key.name : undefined }
    /** Ist das ein Feld (e.target) eines Ereignisses, das der äußeren Funktion gehört? */
    const spaet = (n) => {
      const feld = kern(n)
      if (istFeld(feld)) { const e = kern(feld.object); return e?.type === 'Identifier' && vonAussen(e) !== undefined }
      if (feld?.type !== 'Identifier') return false
      const def = variable(feld)?.defs[0]
      if (def?.type === 'Parameter') return (FELD.has(zerlegt(def)) || FELD.has(feld.name)) && vonAussen(feld) !== undefined
      if (def?.type !== 'Variable') return false
      // „const feld = e.target“ und „const { target } = e“, außen oder erst in der inneren Funktion
      const init = kern(def.node.init)
      if (!istFeld(init) && !(def.node.id.type === 'ObjectPattern' && FELD.has(zerlegt(def)))) return false
      return vonAussen(feld) !== undefined || (istFeld(init) ? spaet(init) : init?.type === 'Identifier' && vonAussen(init) !== undefined)
    }
    const melde = (node) => context.report({ node, messageId: 'vorher' })
    return {
      MemberExpression(node) {
        if (!WERT.has(name(node))) return
        // Zuweisung wie „e.target.value = ''“ schreibt nur.
        if (node.parent.type === 'AssignmentExpression' && node.parent.left === node && node.parent.operator === '=') return
        if (spaet(node.object)) melde(node)
      },
      // „const { value } = e.target“ und „const { target: { value } } = e“
      VariableDeclarator(node) {
        if (node.id.type !== 'ObjectPattern') return
        const init = kern(node.init)
        for (const p of node.id.properties) {
          if (p.type !== 'Property') continue
          if (WERT.has(p.key.name) && spaet(init)) melde(p)
          if (FELD.has(p.key.name) && p.value.type === 'ObjectPattern' && init?.type === 'Identifier' && vonAussen(init) && p.value.properties.some((q) => WERT.has(q.key?.name))) melde(p)
        }
      },
    }
  },
}
