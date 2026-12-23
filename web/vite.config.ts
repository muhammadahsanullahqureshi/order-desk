import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],
  server: { proxy: { '/api': 'http://localhost:5253' } },
  // The API serves the built site, so one deployment covers both.
  build: { outDir: '../api/wwwroot', emptyOutDir: true },
})
