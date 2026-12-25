/// <reference types="vitest/config" />
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

export default defineConfig(() => {
  // The browser authenticates with the API's session cookie (first-run setup,
  // then login), so the dev proxy forwards requests unchanged, like nginx in Docker.
  return {
    plugins: [react()],
    server: {
      proxy: {
        "/api": { target: "http://localhost:8080", changeOrigin: true },
        "/v1": { target: "http://localhost:8080", changeOrigin: true },
      },
    },
    test: {
      environment: "jsdom",
      setupFiles: "./vitest.setup.ts",
      css: true,
      // Form tests type through many re-renders; 5 s is too tight on a busy machine.
      testTimeout: 15_000,
    },
  };
});
