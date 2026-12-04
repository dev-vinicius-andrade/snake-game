/**
 * Mounts a component of the site for a spec, with what the app gives it in main.ts: the app's Vuetify (theme and defaults of
 * src/plugins/vuetify.ts), the app's i18n in the language asked for (English unless told), a fresh Pinia, and a router in memory.
 * Vuetify components, components of src/components and auto-imports resolve as in the site (vitest.config.mts).
 *
 * Use it in a spec under src/components or src/views (those run in jsdom), next to the component:
 *
 *   import { mountAdmin, settle } from "@/test/mountAdmin";
 *
 *   const wrapper = mountAdmin(RulesPendingBar, { props: { count: 2, hasErrors: false, saving: false } });
 *   await wrapper.get("[data-test=rules-save]").trigger("click");
 *   expect(wrapper.emitted("save")).toHaveLength(1);
 *
 * - Find elements by `data-test`, role or text, and assert what the DOM shows and what the component emits, never its internals.
 * - Mock what the component asks the network for at the module boundary: the composable's `http` option, or `vi.mock` of the composable.
 * - Dialogs and menus render in an overlay outside the wrapper: look for them with `bodyFind` / `bodyFindAll`.
 * - `settle()` waits for pending promises and a render, after an action that calls something async.
 * - Every wrapper is unmounted, and the element it was mounted in removed, after each test.
 */
import { DOMWrapper, enableAutoUnmount, flushPromises, mount, type VueWrapper } from "@vue/test-utils";
import { createPinia } from "pinia";
import { afterEach } from "vitest";
import { nextTick, type App, type Component, type Plugin } from "vue";
import { createMemoryHistory, createRouter, type Router } from "vue-router";
import type { AppLocale } from "@/locales/locale";
import i18n from "@/plugins/i18n";
import vuetify from "@/plugins/vuetify";

export interface MountAdminOptions {
  props?: Record<string, unknown>;
  slots?: Record<string, unknown>;
  /** The language of the app while mounted (getText, useLocale). English unless told. */
  locale?: AppLocale;
  /** Components to stub by name, as test-utils takes them. */
  stubs?: Record<string, unknown>;
  /** Values for `provide`, by key. */
  provide?: Record<string | symbol, unknown>;
}

/** jsdom leaves out a few browser parts Vuetify reaches for; they do nothing here. */
function polyfillBrowser() {
  const globals = globalThis as Record<string, unknown>;
  class Observer {
    observe() {}
    unobserve() {}
    disconnect() {}
    takeRecords() {
      return [];
    }
  }
  globals.ResizeObserver ??= Observer;
  globals.IntersectionObserver ??= Observer;
  if (typeof window !== "undefined") {
    window.matchMedia ??= ((query: string) => ({
      matches: false,
      media: query,
      onchange: null,
      addListener() {},
      removeListener() {},
      addEventListener() {},
      removeEventListener() {},
      dispatchEvent: () => false,
    })) as typeof window.matchMedia;
    window.scrollTo = () => {};
    Element.prototype.scrollTo ??= () => {};
  }
}

/** The elements components were mounted in, removed after each test. Vuetify keeps its overlay container, so the page is not wiped. */
const hosts: HTMLElement[] = [];

polyfillBrowser();
enableAutoUnmount(afterEach);
afterEach(() => {
  hosts.splice(0).forEach((host) => host.remove());
  i18n.global.locale.value = "en";
});

/**
 * The app's i18n, installed so that unmounting the component does not end it. vue-i18n stops its global scope when an app that installed
 * it unmounts; the site never unmounts its app, but every spec does, and the language could then no longer change for the next mount.
 */
const appI18n: Plugin = {
  install(app: App) {
    const unmount = app.unmount;
    void i18n.install(app);
    app.unmount = unmount;
  },
};

/** A router that is never at a page of the site: enough for components that read the route or link somewhere. */
export function memoryRouter(): Router {
  return createRouter({ history: createMemoryHistory(), routes: [{ path: "/:pathMatch(.*)*", component: { render: () => null } }] });
}

export function mountAdmin(component: Component, options: MountAdminOptions = {}): VueWrapper {
  i18n.global.locale.value = options.locale ?? "en";
  const host = document.body.appendChild(document.createElement("div"));
  hosts.push(host);
  return mount(component as never, {
    props: options.props as never,
    slots: options.slots as never,
    attachTo: host,
    global: {
      plugins: [createPinia(), memoryRouter(), appI18n, vuetify],
      stubs: options.stubs as never,
      provide: options.provide as never,
    },
  }) as VueWrapper;
}

/** Waits for pending promises and the render that follows them. */
export async function settle(): Promise<void> {
  await flushPromises();
  await nextTick();
}

/** The first element of the page that matches, inside the wrapper or in an overlay (dialog, menu, tooltip); null when there is none. */
export function bodyFind(selector: string): DOMWrapper<Element> | null {
  const element = document.body.querySelector(selector);
  return element ? new DOMWrapper(element) : null;
}

/** Every element of the page that matches, inside the wrapper or in an overlay. */
export function bodyFindAll(selector: string): DOMWrapper<Element>[] {
  return [...document.body.querySelectorAll(selector)].map((element) => new DOMWrapper(element));
}
