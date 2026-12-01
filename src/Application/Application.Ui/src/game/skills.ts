/**
 * The skill tree (docs/PROGRESSION.md): an account gets a point for each level past the first and puts it into small permanent bonuses.
 * They count only in a room that lets them (a private room whose host chose so); in open rooms they do not count at all.
 */

/** What a skill changes, as the manager names it. */
export const SKILL_EFFECTS = [
  "Precision",
  "FasterReload",
  "ShotRange",
  "Armor",
  "Regeneration",
  "EventResistance",
  "Magnet",
  "EfficientBoost",
  "Plunder",
] as const;
export type SkillEffect = (typeof SKILL_EFFECTS)[number];

export interface Skill {
  id: string;
  branch: string;
  effect: SkillEffect;
  /** What each rank adds where skills count in full: a share for the shares, world units for the magnet, points for regeneration. */
  perRank: number;
  maxRanks: number;
  /** The skill that needs `requiresRank` ranks first. */
  requires?: string;
  requiresRank?: number;
}

export interface SkillTree {
  pointsPerLevel: number;
  skills: Skill[];
}

/** Where the signed-in account stands in the tree. */
export interface SkillSheet {
  level: number;
  points: number;
  spent: number;
  free: number;
  ranks: Record<string, number>;
}

/** Mass a second each point of regeneration gives (`MassDamageOptions.RegenerationMassPerPoint`). */
const REGENERATION_PER_POINT = 0.05;

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);
const whole = (value: unknown): number | null => (typeof value === "number" && Number.isFinite(value) && value >= 0 ? Math.floor(value) : null);
const isEffect = (value: unknown): value is SkillEffect => SKILL_EFFECTS.some((effect) => effect === value);

function parseSkill(raw: unknown): Skill | null {
  if (!isRecord(raw)) return null;
  const { id, branch, effect, perRank, maxRanks, requires, requiresRank } = raw;
  const ranks = whole(maxRanks);
  if (typeof id !== "string" || id === "" || !isEffect(effect) || ranks === null || ranks < 1) return null;
  if (typeof perRank !== "number" || !Number.isFinite(perRank) || perRank <= 0) return null;
  const skill: Skill = { id, branch: typeof branch === "string" && branch !== "" ? branch : "other", effect, perRank, maxRanks: ranks };
  const needed = whole(requiresRank);
  if (typeof requires === "string" && requires !== "" && needed !== null && needed > 0) {
    skill.requires = requires;
    skill.requiresRank = needed;
  }
  return skill;
}

/** Reads the tree (`GET /skills`, or the tree in `GET /accounts/me/skills`). A skill it cannot use is left out. */
export function parseSkillTree(raw: unknown): SkillTree {
  const body = isRecord(raw) ? raw : {};
  const skills = (Array.isArray(body.skills) ? body.skills : []).map(parseSkill).filter((skill): skill is Skill => skill !== null);
  return { pointsPerLevel: whole(body.pointsPerLevel) ?? 1, skills };
}

/** Reads where an account stands (`GET /accounts/me/skills`); anything odd is made safe. */
export function parseSkillSheet(raw: unknown): SkillSheet {
  const body = isRecord(raw) ? raw : {};
  const ranks: Record<string, number> = {};
  for (const [id, rank] of Object.entries(isRecord(body.ranks) ? body.ranks : {})) {
    const value = whole(rank);
    if (value !== null && value > 0) ranks[id] = value;
  }
  const points = whole(body.points) ?? 0;
  const spent = whole(body.spent) ?? Object.values(ranks).reduce((sum, rank) => sum + rank, 0);
  return { level: Math.max(1, whole(body.level) ?? 1), points, spent, free: whole(body.free) ?? Math.max(0, points - spent), ranks };
}

export interface SkillBranch {
  id: string;
  skills: Skill[];
}

/** The skills by branch, in the order the tree gives them. */
export function skillBranches(skills: readonly Skill[]): SkillBranch[] {
  const branches: SkillBranch[] = [];
  for (const skill of skills) {
    const branch = branches.find((known) => known.id === skill.branch);
    if (branch) branch.skills.push(skill);
    else branches.push({ id: skill.branch, skills: [skill] });
  }
  return branches;
}

/** What a player can do with one skill now. */
export interface SkillState {
  rank: number;
  maxed: boolean;
  /** It needs ranks of another skill first. */
  locked: boolean;
  /** A point can be put in it now. */
  canSpend: boolean;
}

export function skillState(skill: Skill, sheet: SkillSheet | null): SkillState {
  const rank = Math.min(sheet?.ranks[skill.id] ?? 0, skill.maxRanks);
  const maxed = rank >= skill.maxRanks;
  const locked = skill.requires !== undefined && (sheet?.ranks[skill.requires] ?? 0) < (skill.requiresRank ?? 0);
  return { rank, maxed, locked, canSpend: sheet !== null && !maxed && !locked && sheet.free > 0 };
}

/** A number as it is shown: whole when it is, else with one decimal. */
const shown = (value: number): string => (Math.abs(value - Math.round(value)) < 1e-9 ? String(Math.round(value)) : value.toFixed(1));

/**
 * What a skill gives at a rank, where skills count in full: the key of its text and the amount in it (a percent for the shares, world
 * units for the magnet, mass a minute for regeneration).
 */
export function skillAmount(skill: Skill, rank: number): { key: string; amount: string } {
  const total = skill.perRank * Math.max(0, Math.min(rank, skill.maxRanks));
  const key = `skills.effects.${skill.effect}`;
  switch (skill.effect) {
    case "Magnet":
      return { key, amount: shown(total) };
    case "Regeneration":
      return { key, amount: shown(total * REGENERATION_PER_POINT * 60) };
    default:
      return { key, amount: shown(total * 100) };
  }
}

/** The key of the name of a skill, and of its branch. A skill the site has no name for is shown by its id. */
export const skillNameKey = (id: string) => `skills.names.${id}`;
export const skillBranchKey = (id: string) => `skills.branches.${id}`;

/** A text by key, or `fallback` when there is none for it (a skill added to the tree after this site was built). */
export function textOr(text: (key: string) => string, key: string, fallback: string): string {
  const found = text(key);
  return found === key || found === "" ? fallback : found;
}
