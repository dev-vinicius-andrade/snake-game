// Builds the icons the game ships, so the icon packs themselves are build-time tools and nothing of them ships but the icons used.
// Run it with `npm run icons` after changing a list. It writes:
//  - src/game/gameIcons.json        the bodies of the game-icons.net icons named in src/game/gameIconNames.json
//  - src/game/extraIcons.json       the bodies of the Pixelarticons and Phosphor icons named in src/game/extraIconNames.json ({ pixelarticons, ph }, each with its own width and height)
//  - ../Application.Manager.Api/Mcp/ShippedIcons.json   the names of all three sets, which the manager embeds for its `icons` MCP tool (docs/MCP.md)
// It stops with a message on a name that is not in its pack, is listed twice, or could not be stored by the server.
import { readFileSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const here = (path) => new URL(path, import.meta.url);
const read = (path) => JSON.parse(readFileSync(here(path), "utf8"));
const write = (path, value) => writeFileSync(here(path), JSON.stringify(value, null, 1) + "\n");

/** The server accepts `prefix:name` of at most 40 characters, name = small letters and digits joined by single dashes (IconNames, PerkRules). */
const NAME = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const MAX_LENGTH = 40;

const problems = [];

/** The names of one set that are valid, once each, and in the pack; the pack of the set loaded. */
function check(set, pack, names, { shape }) {
  const seen = new Set();
  for (const name of names) {
    if (seen.has(name)) problems.push(`${set}: "${name}" is listed twice.`);
    seen.add(name);
    if (!pack.icons[name]) problems.push(`${set}: "${name}" is not in the pack @iconify-json/${set}.`);
    if (shape && (!NAME.test(name) || set.length + 1 + name.length > MAX_LENGTH)) problems.push(`${set}: "${name}" cannot be stored by the server (small letters, digits, single dashes, at most ${MAX_LENGTH} characters with its prefix).`);
  }
}

const bodiesOf = (pack, names) => Object.fromEntries([...names].sort().map((name) => [name, pack.icons[name].body]));

const gamePack = require("@iconify-json/game-icons/icons.json");
const gameNames = read("../src/game/gameIconNames.json");
check("game-icons", gamePack, gameNames, { shape: false });

const extraNames = read("../src/game/extraIconNames.json");
const extraSets = { pixelarticons: require("@iconify-json/pixelarticons/icons.json"), ph: require("@iconify-json/ph/icons.json") };
for (const [set, pack] of Object.entries(extraSets)) check(set, pack, extraNames[set] ?? [], { shape: true });
for (const set of Object.keys(extraNames)) if (!extraSets[set]) problems.push(`${set}: there is no such set (the sets are ${Object.keys(extraSets).join(", ")}).`);

if (problems.length > 0) {
  console.error(problems.join("\n"));
  process.exit(1);
}

write("../src/game/gameIcons.json", { width: gamePack.width ?? 512, height: gamePack.height ?? 512, icons: bodiesOf(gamePack, gameNames) });

const extra = {};
for (const [set, pack] of Object.entries(extraSets)) extra[set] = { width: pack.width ?? 24, height: pack.height ?? 24, icons: bodiesOf(pack, extraNames[set] ?? []) };
write("../src/game/extraIcons.json", extra);

const shipped = { "game-icons": [...gameNames].sort() };
for (const set of Object.keys(extraSets)) shipped[set] = [...(extraNames[set] ?? [])].sort();
write("../../Application.Manager.Api/Mcp/ShippedIcons.json", shipped);

console.log(`${gameNames.length} game icons, ${Object.entries(extraSets).map(([set]) => `${shipped[set].length} ${set}`).join(", ")} written.`);
