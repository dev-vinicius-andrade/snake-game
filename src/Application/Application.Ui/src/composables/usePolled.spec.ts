import { effectScope } from "vue";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { usePolled } from "./usePolled";

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

describe("usePolled", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it("is loading with nothing until the first answer, then ready with it", async () => {
    const polled = usePolled(async () => 7, { intervalMs: 1000 });

    expect(polled.status.value).toBe("loading");
    expect(polled.data.value).toBeNull();

    await polled.load();

    expect(polled.status.value).toBe("ready");
    expect(polled.data.value).toBe(7);
  });

  it("is an error when the first ask fails, and ready once a later one works", async () => {
    const ask = vi.fn<[], Promise<number>>().mockRejectedValueOnce(new Error("down")).mockResolvedValueOnce(3);
    const polled = usePolled(ask, { intervalMs: 1000 });

    await polled.load();
    expect(polled.status.value).toBe("error");
    expect(polled.data.value).toBeNull();

    await polled.load();
    expect(polled.status.value).toBe("ready");
    expect(polled.data.value).toBe(3);
  });

  it("keeps what it had when a later ask fails", async () => {
    const ask = vi.fn<[], Promise<number>>().mockResolvedValueOnce(5).mockRejectedValueOnce(new Error("down"));
    const polled = usePolled(ask, { intervalMs: 1000 });

    await polled.load();
    await polled.load();

    expect(polled.status.value).toBe("ready");
    expect(polled.data.value).toBe(5);
  });

  it("asks at once when started and again every interval", async () => {
    const ask = vi.fn(async () => 1);
    const polled = usePolled(ask, { intervalMs: 1000, isHidden: () => false });

    polled.start();
    expect(ask).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(999);
    expect(ask).toHaveBeenCalledTimes(1);
    await vi.advanceTimersByTimeAsync(1);
    expect(ask).toHaveBeenCalledTimes(2);
    await vi.advanceTimersByTimeAsync(2000);
    expect(ask).toHaveBeenCalledTimes(4);
    polled.stop();
  });

  it("does not start twice", async () => {
    const ask = vi.fn(async () => 1);
    const polled = usePolled(ask, { intervalMs: 1000, isHidden: () => false });

    polled.start();
    polled.start();
    await vi.advanceTimersByTimeAsync(1000);

    expect(ask).toHaveBeenCalledTimes(2);
    polled.stop();
  });

  it("asks no more once stopped, and can be started again", async () => {
    const ask = vi.fn(async () => 1);
    const polled = usePolled(ask, { intervalMs: 1000, isHidden: () => false });

    polled.start();
    polled.stop();
    await vi.advanceTimersByTimeAsync(5000);
    expect(ask).toHaveBeenCalledTimes(1);

    polled.start();
    expect(ask).toHaveBeenCalledTimes(2);
    polled.stop();
  });

  it("skips the turns while the page is hidden", async () => {
    let hidden = true;
    const ask = vi.fn(async () => 1);
    const polled = usePolled(ask, { intervalMs: 1000, isHidden: () => hidden });

    polled.start();
    await vi.advanceTimersByTimeAsync(3000);
    expect(ask).toHaveBeenCalledTimes(1);

    hidden = false;
    await vi.advanceTimersByTimeAsync(1000);
    expect(ask).toHaveBeenCalledTimes(2);
    polled.stop();
  });

  it("does not ask again while an answer is still on its way", async () => {
    const slow = deferred<number>();
    const ask = vi.fn(() => slow.promise);
    const polled = usePolled(ask, { intervalMs: 1000, isHidden: () => false });

    polled.start();
    await vi.advanceTimersByTimeAsync(3000);
    expect(ask).toHaveBeenCalledTimes(1);

    slow.resolve(9);
    await vi.advanceTimersByTimeAsync(1000);
    expect(polled.data.value).toBe(9);
    expect(ask).toHaveBeenCalledTimes(2);
    polled.stop();
  });

  it("stops when the scope it was made in ends", async () => {
    const ask = vi.fn(async () => 1);
    const scope = effectScope();
    scope.run(() => usePolled(ask, { intervalMs: 1000, isHidden: () => false }).start());

    scope.stop();
    await vi.advanceTimersByTimeAsync(5000);

    expect(ask).toHaveBeenCalledTimes(1);
  });
});
