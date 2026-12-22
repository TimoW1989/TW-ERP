import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { fileURLToPath } from 'node:url'

const r = (p: string) => fileURLToPath(new URL(p, import.meta.url))
// Je Arbeitskopie eigener Port (TW_E2E_PORT); der Entwicklungsserver rückt um denselben Abstand weiter (5080 → 5173, 5082 → 5175).
const port = Number(process.env.TW_E2E_PORT) || 5080
const backend = `http://localhost:${port}`

// Vite-Root ist web/, die gebaute Oberfläche liefert der .NET-Host aus seinem wwwroot aus.
export default defineConfig({
  root: r('./web'),
  plugins: [react()],
  build: {
    outDir: r('./src/Host/TwErp.Host/wwwroot'),
    emptyOutDir: true,
    chunkSizeWarningLimit: 4000,
  },
  server: {
    port: 5173 + port - 5080,
    strictPort: true,
    proxy: { '/api': backend, '/health': backend },
  },
})
