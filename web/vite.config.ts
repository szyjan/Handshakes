import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

export default defineConfig({
  plugins: [react()],
  build: {
    // The backend serves the finished page from here.
    outDir: "../src/Handshakes.Api/wwwroot",
    emptyOutDir: true,
  },
  server: {
    proxy: { "/api": "http://localhost:5080" },
  },
  test: {
    environment: "jsdom",
  },
});
