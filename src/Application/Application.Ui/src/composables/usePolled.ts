import { getCurrentScope, onScopeDispose, shallowRef, type ShallowRef } from "vue";

/** `loading`: nothing came yet. `ready`: `data` is what the last good answer said. `error`: no answer ever came. */
export type PolledStatus = "loading" | "ready" | "error";

export interface PollTimers {
  setInterval(callback: () => void, ms: number): unknown;
  clearInterval(handle: unknown): void;
}

export interface UsePolledOptions {
  /** How long between two asks. */
  intervalMs: number;
  /** True while nobody can see the page: that turn is skipped, so a tab left open in the background asks for nothing. */
  isHidden?: () => boolean;
  timers?: PollTimers;
}

export interface Polled<T> {
  status: ShallowRef<PolledStatus>;
  data: ShallowRef<T | null>;
  /** Asks once now. Never rejects. */
  load(): Promise<void>;
  /** Asks now and then every `intervalMs`, until `stop` or until the scope it was made in ends. */
  start(): void;
  stop(): void;
}

function pageHidden(): boolean {
  return typeof document !== "undefined" && document.hidden;
}

const browserTimers: PollTimers = {
  setInterval: (callback, ms) => setInterval(callback, ms),
  clearInterval: (handle) => clearInterval(handle as ReturnType<typeof setInterval>),
};

/**
 * Something read from the manager again and again, for a block that only shows it. A failed ask keeps what was shown before (a stale number
 * is better than an error flashing every time one request is lost); it is only an `error` while there is nothing to show.
 */
export function usePolled<T>(ask: () => Promise<T>, options: UsePolledOptions): Polled<T> {
  const isHidden = options.isHidden ?? pageHidden;
  const timers = options.timers ?? browserTimers;

  const status = shallowRef<PolledStatus>("loading");
  const data = shallowRef<T | null>(null);
  let asking = false;
  let handle: unknown = null;

  async function load() {
    if (asking) return;
    asking = true;
    try {
      data.value = await ask();
      status.value = "ready";
    } catch {
      if (data.value === null) status.value = "error";
    } finally {
      asking = false;
    }
  }

  function stop() {
    if (handle === null) return;
    timers.clearInterval(handle);
    handle = null;
  }

  function start() {
    if (handle !== null) return;
    void load();
    handle = timers.setInterval(() => {
      if (!isHidden()) void load();
    }, options.intervalMs);
  }

  if (getCurrentScope()) onScopeDispose(stop);

  return { status, data, load, start, stop };
}
