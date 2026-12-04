# default

## Project setup

```
# yarn
yarn

# npm
npm install

# pnpm
pnpm install
```

### Compiles and hot-reloads for development

```
# yarn
yarn dev

# npm
npm run dev

# pnpm
pnpm dev
```

### Compiles and minifies for production

```
# yarn
yarn build

# npm
npm run build

# pnpm
pnpm build
```

### Customize configuration

See [Configuration Reference](https://vitejs.dev/config/).

## Specs

```
npm test                                            # every spec (vitest run)
npx vitest run src/components/admin/rules           # the specs of one folder
```

Specs are `*.spec.ts` files next to the code they test. Most test plain TypeScript and run in node.

### Component specs

A spec under `src/components` or `src/views` runs in jsdom (`vitest.config.mts`), so it can mount a component. Elsewhere, a spec that needs a
DOM starts with `// @vitest-environment jsdom`. `.vue` files, Vuetify components, components of `src/components` and auto-imports resolve as
in the site build: `vitest.config.mts` takes them from `vite.config.ts`.

Mount with `mountAdmin` from `src/test/mountAdmin.ts`: it gives the component the app's Vuetify, the app's i18n (English, or
`locale: "pt"`), a fresh Pinia and a router in memory, and unmounts it after the test.

```ts
import { mountAdmin, settle } from "@/test/mountAdmin";
import RulesPendingBar from "./RulesPendingBar.vue";

it("asks to save", async () => {
  const wrapper = mountAdmin(RulesPendingBar, { props: { count: 2, hasErrors: false, saving: false } });

  await wrapper.get("[data-test=rules-save]").trigger("click");

  expect(wrapper.emitted("save")).toHaveLength(1);
});
```

- Test what a user sees and does: find elements by `data-test`, role or text; assert the DOM and the emitted events, not the component's
  internals. No snapshot-only specs.
- Mock the network at the module boundary: give a composable a fake `http` when the spec creates it (most take one); when the component
  creates it with no options, fake axios with `src/test/fakeAxios.ts` (routes by method and path, requests kept in `calls`).
  Avoid `vi.mock` of a composable with `importOriginal`: auto-imports tie some composables in a cycle (`useAccount` gets `call` from
  `useGameSettings`), and the mock then waits for itself and the run hangs. A `vi.mock` that replaces a module whole is fine.
- Dialogs, menus and tooltips render outside the wrapper: find them with `bodyFind` / `bodyFindAll`.
- After an action that calls something async, `await settle()`. Composables that wait before calling the server (checks, previews) are
  driven with `vi.useFakeTimers()` and `vi.advanceTimersByTimeAsync`.
