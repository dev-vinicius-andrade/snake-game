import { translate } from "@/components/admin/rules/translate";

/** The texts of the names the manager gives (triggers, effects, inputs...), the raw name when the locale has none. */
export const triggerLabel = (name: string): string => translate(`admin.mechanics.triggers.${name}`) ?? name;
export const effectLabel = (name: string): string => translate(`admin.mechanics.effects.${name}`) ?? name;
export const inputLabel = (name: string): string => translate(`admin.mechanics.inputs.${name}`) ?? name;
export const targetLabel = (name: string): string => translate(`admin.mechanics.targets.${name}`) ?? name;
export const fieldLabel = (name: string): string => translate(`admin.mechanics.fields.${name}`) ?? name;
export const powerUpLabel = (kind: string): string => translate(`perkEffects.${kind}.name`) ?? kind;
