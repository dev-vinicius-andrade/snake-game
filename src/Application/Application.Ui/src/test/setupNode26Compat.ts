/**
 * Node 26+ ships globalThis.localStorage and globalThis.sessionStorage as own properties whose value is undefined
 * unless --localstorage-file is passed. In jsdom environments this shadows the real Storage jsdom would install,
 * causing "Cannot read properties of undefined (reading 'clear')" in beforeEach hooks. In plain node environments
 * there is no jsdom to provide storage, so specs that reference sessionStorage also break.
 *
 * This setup file replaces the broken undefined-valued globals with minimal in-memory Storage implementations
 * that satisfy the Web Storage API surface used by the test suite (getItem, setItem, removeItem, clear, key, length).
 * When jsdom later initializes in a jsdom-environment spec it overwrites these with its own full implementation.
 */

export {};

class MemoryStorage implements Storage {
 private store = new Map<string, string>();

 get length(): number {
 return this.store.size;
 }

 clear(): void {
 this.store.clear();
 }

 getItem(key: string): string | null {
 return this.store.get(key) ?? null;
 }

 key(index: number): string | null {
 const keys = Array.from(this.store.keys());
 return keys[index] ?? null;
 }

 removeItem(key: string): void {
 this.store.delete(key);
 }

 setItem(key: string, value: string): void {
 this.store.set(key, String(value));
 }
}

for (const name of ["localStorage", "sessionStorage"] as const) {
 const descriptor = Object.getOwnPropertyDescriptor(globalThis, name);
 // Install a working Storage also when the global is absent entirely (Node <= 24 in a plain node
 // environment, as on CI), not only when it is Node 26's undefined-valued own property.
 if (!descriptor || descriptor.value === undefined) {
 Object.defineProperty(globalThis, name, {
 value: new MemoryStorage(),
 writable: true,
 configurable: true,
 enumerable: true,
 });
 }
}