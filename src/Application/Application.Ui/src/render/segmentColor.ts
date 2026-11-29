export const DAMAGE_COLOR = "#ff2a2a";

type Rgb = readonly [number, number, number];

function parseHex(color: string): Rgb | null {
  const match = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(color.trim());
  if (!match) return null;
  const hex = match[1].length === 3 ? [...match[1]].map((digit) => digit + digit).join("") : match[1];
  return [0, 2, 4].map((offset) => parseInt(hex.slice(offset, offset + 2), 16)) as unknown as Rgb;
}

const toHex = (channel: number) => channel.toString(16).padStart(2, "0");

/** The most colours kept by one function before it starts over. Health comes in whole percents, so a game stays far under it. */
const MAX_KEPT = 4000;

/**
 * Keeps what a colour function answered for a colour and a number. The renderer asks for the colour of every body segment on every
 * frame, and working one out parses the colour and builds a new string: with long snakes that was most of the time of a frame.
 */
function kept(work: (base: string, amount: number) => string): (base: string, amount: number) => string {
  const byBase = new Map<string, Map<number, string>>();
  let count = 0;
  return (base, amount) => {
    let byAmount = byBase.get(base);
    if (!byAmount) {
      byAmount = new Map();
      byBase.set(base, byAmount);
    }
    let color = byAmount.get(amount);
    if (color === undefined) {
      if (count >= MAX_KEPT) {
        byBase.clear();
        byAmount = new Map();
        byBase.set(base, byAmount);
        count = 0;
      }
      color = work(base, amount);
      byAmount.set(amount, color);
      count++;
    }
    return color;
  };
}

/**
 * Colour of a body segment: the snake colour at full health, fading to the damage colour as health drops.
 * Colours that are not `#rgb` / `#rrggbb` are returned unchanged.
 */
export function segmentColor(base: string, healthRatio: number, damageColor: string = DAMAGE_COLOR): string {
  let mix = mixesByDamageColor.get(damageColor);
  if (!mix) {
    mix = kept((color, health) => mixWithDamage(color, health, damageColor));
    mixesByDamageColor.set(damageColor, mix);
  }
  return mix(base, healthRatio);
}

/** One kept mix per damage colour: there is one in a game. */
const mixesByDamageColor = new Map<string, (base: string, healthRatio: number) => string>();

function mixWithDamage(base: string, healthRatio: number, damageColor: string): string {
  const from = parseHex(base);
  const to = parseHex(damageColor);
  if (!from || !to) return base;

  const health = Number.isNaN(healthRatio) ? 1 : Math.min(1, Math.max(0, healthRatio));
  const damage = 1 - health;
  const mixed = from.map((channel, index) => Math.round(channel + (to[index] - channel) * damage));
  return `#${mixed.map(toHex).join("")}`;
}

const HEAD_SHIFT = 0.45;
/** Above this luminance a colour is too light to be made lighter, so the head goes darker instead. */
const LIGHT_LIMIT = 0.8;

const luminanceOf = ([r, g, b]: Rgb) => (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255;

/**
 * Colour of a snake's head: the body colour pushed toward white, or toward black when the body is already very light,
 * so the head can always be told from the body. The server sends the same fill and border colour, so this cannot come
 * from the border. Colours that are not `#rgb` / `#rrggbb` are returned unchanged.
 */
export function headColor(base: string): string {
  return keptHeadColor(base, 0);
}

const keptHeadColor = kept((base) => {
  const from = parseHex(base);
  if (!from) return base;

  const target = luminanceOf(from) < LIGHT_LIMIT ? 255 : 0;
  const mixed = from.map((channel) => Math.round(channel + (target - channel) * HEAD_SHIFT));
  return `#${mixed.map(toHex).join("")}`;
});

/** The colour multiplied by `factor` (0..1) in every channel: darker. Colours that are not `#rgb` / `#rrggbb` are returned unchanged. */
export function shadeColor(base: string, factor: number): string {
  return keptShade(base, factor);
}

const keptShade = kept((base, factor) => {
  const from = parseHex(base);
  if (!from) return base;
  const clamped = Number.isNaN(factor) ? 1 : Math.min(1, Math.max(0, factor));
  return `#${from.map((channel) => toHex(Math.round(channel * clamped))).join("")}`;
});

/** The colour moved toward white by `share` (0..1): lighter. Colours that are not `#rgb` / `#rrggbb` are returned unchanged. */
export function lightenColor(base: string, share: number): string {
  return keptLighten(base, share);
}

const keptLighten = kept((base, share) => {
  const from = parseHex(base);
  if (!from) return base;
  const clamped = Number.isNaN(share) ? 0 : Math.min(1, Math.max(0, share));
  return `#${from.map((channel) => toHex(Math.round(channel + (255 - channel) * clamped))).join("")}`;
});

const DARK = "#0b0d17";
const LIGHT = "#ffffff";

/** A colour that can be read on top of `base`: dark on light colours, white on dark ones. */
export function contrastColor(base: string): string {
  return keptContrast(base, 0);
}

const keptContrast = kept((base) => {
  const from = parseHex(base);
  return from && luminanceOf(from) < 0.5 ? LIGHT : DARK;
});

