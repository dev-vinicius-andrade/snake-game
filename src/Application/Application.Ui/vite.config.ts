// Plugins
import vue from "@vitejs/plugin-vue";
import vuetify, { transformAssetUrls } from "vite-plugin-vuetify";
import VueI18nPlugin from "@intlify/unplugin-vue-i18n/vite";
import Icons from "unplugin-icons/vite";
import vueJsx from "@vitejs/plugin-vue-jsx";
import AutoImport from "unplugin-auto-import/vite";
import Components from "unplugin-vue-components/vite";
import DefineOptions from "unplugin-vue-define-options/vite";
import { defineConfig } from "vite";
import { fileURLToPath, URL } from "node:url";
import { viteBase } from "./src/config/buildTarget";

// The parts below are exported for vitest.config.mts, so component specs resolve imports, components and auto-imports as the site does.
// `dts` writes auto-imports.d.ts and components.d.ts: the site build does, the specs do not.

/** Components of src/components used in a template without an import. */
export const componentsPlugin = (dts: boolean) =>
  Components({
    dirs: ["src/components"],
    dts,
  });

/** What scripts and templates use without importing it. */
export const autoImportPlugin = (dts: boolean) =>
  AutoImport({
    include: [
      /\.[tj]sx?$/, // .ts, .tsx, .js, .jsx
      /\.vue$/,
      /\.vue\?vue/, // .vue
      /\.md$/, // .md
    ],
    imports: ["vue", "vue-router", "@vueuse/core", "vue-i18n", "pinia"],
    dirs: [
      "src/store",
      "src/helpers",
      "src/plugins/utils",
      "src/enums",
      "src/composables",
      "src/types/*/index.ts",
    ],
    vueTemplate: true,
    dts,
  });

export const appAliases = {
  "@": fileURLToPath(new URL("./src", import.meta.url)),
  "@assets": fileURLToPath(new URL("./src/assets", import.meta.url)),
  "@axios": fileURLToPath(new URL("./src/plugins/axios", import.meta.url)),
  "@components": fileURLToPath(
    new URL("./src/components", import.meta.url)
  ),
  "@enums": fileURLToPath(new URL("./src/enums", import.meta.url)),
  "@router": fileURLToPath(new URL("./src/router", import.meta.url)),
  "@locales": fileURLToPath(new URL("./src/locales", import.meta.url)),
  "@styles": fileURLToPath(new URL("./src/styles", import.meta.url)),
  "@mixins": fileURLToPath(new URL("./src/mixins", import.meta.url)),
  "@types": fileURLToPath(new URL("./src/types", import.meta.url)),
  "@views": fileURLToPath(new URL("./src/views", import.meta.url)),
  "@plugins": fileURLToPath(new URL("./src/plugins", import.meta.url)),
  "@store": fileURLToPath(new URL("./src/store", import.meta.url)),
  "@models": fileURLToPath(new URL("./src/models", import.meta.url)),
  "@interfaces": fileURLToPath(
    new URL("./src/interfaces", import.meta.url)
  ),
  "@composables": fileURLToPath(
    new URL("./src/composables", import.meta.url)
  ),
  "@layouts": fileURLToPath(new URL("./src/layouts", import.meta.url)),
  "@helpers": fileURLToPath(new URL("./src/helpers", import.meta.url)),
};

export const appExtensions = [".js", ".json", ".jsx", ".mjs", ".ts", ".tsx", ".vue"];

// https://vitejs.dev/config/
// `--mode itch` builds the folder uploaded to itch.io: relative file paths, since itch serves it from a sub-folder (docs/ITCH.md).
export default defineConfig(({ mode }) => ({
  base: viteBase(mode),
  server: {
    port: 5143,
  },
  build: {
    chunkSizeWarningLimit: 5000,
    minify: false,
  },
  // The face model runs in a module worker (src/input/gaze/faceWorker.ts), which imports the MediaPipe library on demand: that needs the
  // module format, not the default one that cannot split code.
  worker: {
    format: "es",
  },
  plugins: [
    Icons({ compiler: "vue3" }),
    vue({
      template: { transformAssetUrls },
    }),
    vueJsx(),
    // https://github.com/vuetifyjs/vuetify-loader/tree/next/packages/vite-plugin
    vuetify({
      autoImport: true,
      styles: {
        configFile: "src/styles/variables/vuetify.scss",
      },
    }),
    componentsPlugin(true),
    autoImportPlugin(true),
    VueI18nPlugin({
      runtimeOnly: false,
      compositionOnly: true,
      include: [
        fileURLToPath(
          new URL("./src/plugins/i18n/locales/**", import.meta.url)
        ),
      ],
    }),
    DefineOptions(),
  ],
  define: { "process.env": {} },
  resolve: {
    alias: appAliases,
    extensions: appExtensions,
  },
}));
