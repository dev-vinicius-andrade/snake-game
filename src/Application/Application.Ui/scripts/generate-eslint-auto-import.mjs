// Generates .eslintrc-auto-import.json so ESLint knows about auto-imported globals.
// Mirrors the autoImportPlugin config from vite.config.ts.
import { createRequire } from "node:module";
const require = createRequire(import.meta.url);
const AutoImport = require("unplugin-auto-import").vite;

const plugin = AutoImport({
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
  dts: false,
  eslintrc: { enabled: true, filepath: "./.eslintrc-auto-import.json" },
});

// Building the plugin writes nothing: buildStart scans the dirs and buildEnd writes the file, as in a vite build.
await plugin.buildStart.call({});
await plugin.buildEnd.call({});