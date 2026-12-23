// Vor jeder Testdatei. Testing Library wartet ab Werk nur eine Sekunde auf ein Element; das erste Zeichnen einer Datei dauert auf einem beschäftigten
// Rechner länger. Die Frist sagt nur, wann ein fehlendes Element als fehlend gilt, und bleibt unter der Frist des ganzen Tests (5 s).
if (typeof document !== 'undefined') {
  const { configure } = await import('@testing-library/react')
  configure({ asyncUtilTimeout: 4000 })
}
