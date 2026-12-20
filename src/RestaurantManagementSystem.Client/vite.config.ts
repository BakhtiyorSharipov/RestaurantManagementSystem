import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

export default defineConfig({
  plugins: [
    react(),
    tailwindcss(),
  ],
  server: {
    proxy: {
      '/api': {
        target: 'http://localhost:5031',
        changeOrigin: true,
      },
      '/hubs': {
        target: 'http://localhost:5031',
        changeOrigin: true,
        ws: true,
      },
      '/uploads': {
        target: 'http://localhost:5031',
        changeOrigin: true,
      },
    },
  },
})
