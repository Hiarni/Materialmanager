import { svelte } from '@sveltejs/vite-plugin-svelte'
import { defineConfig } from 'vite'

// Ausgabe direkt in die eingebetteten Ressourcen der Windows-App
export default defineConfig({
  plugins: [svelte()],
  base: './',
  build: {
    outDir: '../src/Materialmanager/wwwroot',
    emptyOutDir: true,
    chunkSizeWarningLimit: 1500,
    target: 'es2022',
  },
})
