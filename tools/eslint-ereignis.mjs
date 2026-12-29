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
    return {
      MemberExpression(node) {
        if (!WERT.has(name(node))) return
        // Zuweisung wie „e.target.value = ''“ schreibt nur.
        if (node.parent.type === 'AssignmentExpression' && node.parent.left === node && node.parent.operator === '=') return
        const feld = kern(node.object)
        if (istFeld(feld)) {
          const e = kern(feld.object)
          if (e?.type === 'Identifier' && vonAussen(e)) context.report({ node, messageId: 'vorher' })
        } else if (feld?.type === 'Identifier') {
          // „const feld = e.target“ und „({ target }) =>“
          const def = vonAussen(feld)
          const ziel = def?.type === 'Variable' && (istFeld(kern(def.node.init)) || (def.node.id.type === 'ObjectPattern' && FELD.has(feld.name)))
          if (ziel || (def?.type === 'Parameter' && FELD.has(feld.name))) context.report({ node, messageId: 'vorher' })
        }
      },
    }
  },
}
