/// <reference types="vitest/config" />
import react from "@vitejs/plugin-react";
import { defineConfig, loadEnv } from "vite";

export default defineConfig(({ mode }) => {
  // Empty prefix loads every variable (process env and .env files) into this
  // Node-side config only. GATEWAY_API_KEY has no VITE_ prefix, so it is never
  // exposed to client code; the dev proxy injects it like nginx does in Docker.
  const env = loadEnv(mode, ".", "");
  const apiKey = env.GATEWAY_API_KEY;

  return {
    plugins: [react()],
    server: {
      proxy: {
        "/api": {
          target: "http://localhost:8080",
          changeOrigin: true,
          ...(apiKey ? { headers: { "X-Api-Key": apiKey } } : {}),
        },
      },
    },
    test: {
      environment: "jsdom",
      setupFiles: "./vitest.setup.ts",
      css: true,
    },
  };
});
