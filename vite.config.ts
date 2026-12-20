import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { fileURLToPath } from 'node:url'

const r = (p: string) => fileURLToPath(new URL(p, import.meta.url))
const backend = 'http://localhost:5080'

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
    port: 5173,
    strictPort: true,
    proxy: { '/api': backend, '/health': backend },
  },
})
