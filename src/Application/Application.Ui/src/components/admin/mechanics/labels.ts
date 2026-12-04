import { translate } from "@/components/admin/rules/translate";
import { settingKeyOf } from "@/game/conditionBuilder";
import { ruleLabel } from "@/game/rulesView";
import en from "@/locales/messages/en";

/** The texts of the names the manager gives (triggers, effects, inputs...), the raw name when the locale has none. */
export const triggerLabel = (name: string): string => translate(`admin.mechanics.triggers.${name}`) ?? name;
export const effectLabel = (name: string): string => translate(`admin.mechanics.effects.${name}`) ?? name;
export const inputLabel = (name: string): string => translate(`admin.mechanics.inputs.${name}`) ?? name;
export const targetLabel = (name: string): string => translate(`admin.mechanics.targets.${name}`) ?? name;
export const fieldLabel = (name: string): string => translate(`admin.mechanics.fields.${name}`) ?? name;
export const powerUpLabel = (kind: string): string => translate(`perkEffects.${kind}.name`) ?? kind;

/** An input's name in the condition builder ("My mass"); its name of the formula chips when the builder has none. */
export const builderInputLabel = (name: string): string => translate(`admin.mechanics.builder.inputs.${name}`) ?? inputLabel(name);

/**
 * A game setting a rule reads by name, with the Rules tab's label (its key found by the short name among the Rules tab's label groups); the name
 * when no group has it. Owner-only settings are never offered to rules, and the locale files hold none of their texts.
 */
export function settingLabel(name: string, language: string): string {
  const key = settingKeyOf(name, en.admin.rules.labels as Record<string, unknown>);
  return key ? ruleLabel({ key, label: name }, translate, language) : name;
}
