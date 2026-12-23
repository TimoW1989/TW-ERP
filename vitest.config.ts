import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'

// Unit-Tests: web/src (jsdom) und tools (Node). Zeitzone fest auf Berlin, damit Datumsgrenzen überall gleich sind.
process.env.TZ = 'Europe/Berlin'

export default defineConfig({
  plugins: [react()],
  test: {
    include: ['web/src/**/*.test.{ts,tsx}', 'tools/**/*.test.mjs'],
    // Standard Node; Tests mit DOM setzen oben `// @vitest-environment jsdom`.
    environment: 'node',
    setupFiles: ['tools/vitest-einrichtung.mjs'],
    maxWorkers: '50%',
    coverage: {
      provider: 'v8',
      include: ['web/src/**/*.{ts,tsx}', 'tools/**/*.mjs'],
      exclude: ['**/*.test.*', 'web/src/main.tsx'],
      reporter: ['text-summary', 'html', 'json-summary'],
      reportsDirectory: 'coverage',
    },
  },
})
