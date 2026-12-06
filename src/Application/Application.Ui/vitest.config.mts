import vue from "@vitejs/plugin-vue";
import vuetify, { transformAssetUrls } from "vite-plugin-vuetify";
import Icons from "unplugin-icons/vite";
import DefineOptions from "unplugin-vue-define-options/vite";
import { defineConfig } from "vitest/config";
import { appAliases, appExtensions, autoImportPlugin, componentsPlugin } from "./vite.config";

/**
 * Specs resolve `.vue` files, Vuetify components, components of src/components and auto-imports the way the site does (vite.config.ts),
 * without writing the .d.ts files and without Vuetify's styles (no CSS is applied in specs). It is an .mts file so it loads as ES module,
 * which vite.config.ts needs (it reads `import.meta`).
 *
 * Specs under src/components and src/views run in jsdom, so they can mount components (src/test/mountAdmin.ts); every other spec runs in
 * node. A spec elsewhere that needs a DOM says so on its first line: `// @vitest-environment jsdom`.
 */
export default defineConfig({
  plugins: [
    Icons({ compiler: "vue3" }),
    vue({ template: { transformAssetUrls } }),
    vuetify({ autoImport: true, styles: "none" }),
    componentsPlugin(false),
    autoImportPlugin(false),
    DefineOptions(),
  ],
  resolve: {
    alias: appAliases,
    extensions: appExtensions,
  },
  test: {
    environment: "node",
    environmentMatchGlobs: [
      ["src/components/**/*.spec.ts", "jsdom"],
      ["src/views/**/*.spec.ts", "jsdom"],
    ],
    include: ["src/**/*.spec.ts"],
    // Node 26+ ships globalThis.localStorage/sessionStorage as undefined own properties that shadow jsdom's copies.
    setupFiles: ["src/test/setupNode26Compat.ts"],
    // Vuetify's components import their CSS, which node cannot load: run them through vite, which drops it (`styles: "none"`).
    server: { deps: { inline: ["vuetify", "axios"] } },
  },
});
