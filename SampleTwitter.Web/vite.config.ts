import { defineConfig } from 'vite';
import vue from '@vitejs/plugin-vue';
import tailwindcss from '@tailwindcss/vite';
import path from 'path';

export default defineConfig({
  plugins: [vue(), tailwindcss()],
  resolve: {
    alias: {
      '@': path.resolve(import.meta.dirname, './src'),
    },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: 'http://localhost:5042',
        changeOrigin: true,
        secure: false,
      },
      '/uploads': {
        target: 'http://localhost:5042',
        changeOrigin: true,
        secure: false,
      },
      '/hubs': {
        target: 'http://localhost:5042',
        ws: true,
        changeOrigin: true,
        secure: false,
      },
    },
  },
});