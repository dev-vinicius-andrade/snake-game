/** Accepts "09291", "9291" or "#09291" (1 to 5 digits). Anything else is null. */
export function parseTag(input: string | null | undefined): number | null {
  const match = /^#?(\d{1,5})$/.exec((input ?? "").trim());
  return match ? Number(match[1]) : null;
}

export function formatTag(tag: number): string {
  return String(tag).padStart(5, "0");
}

export function formatDisplay(username: string, tag: number): string {
  return `${username}#${formatTag(tag)}`;
}

/** What the name of a bot a host asked for in a private room starts with (docs/BOTS.md); nobody else's name may. */
export const OPEN_BOT_PREFIX = "BOT_";

/** A name that starts with {@link OPEN_BOT_PREFIX}, whatever its case: only bots that play openly as bots have one. */
export function isOpenBotName(name: string): boolean {
  return name.trimStart().toUpperCase().startsWith(OPEN_BOT_PREFIX);
}

/** A guest may not pose as an account (no nickname ending in '#' and digits) nor as an open bot (none starting with BOT_). */
export function isGuestNicknameAllowed(nickname: string): boolean {
  return guestNicknameErrorKey(nickname) === null;
}

/** The text that says what is wrong with a guest's nickname, or null when nothing is. */
export function guestNicknameErrorKey(nickname: string): "account.guestNickname" | "account.guestNicknameBot" | null {
  if (/#\d+$/.test(nickname.trim())) return "account.guestNickname";
  return isOpenBotName(nickname) ? "account.guestNicknameBot" : null;
}

/** Client side hint only; the server decides what is valid. */
export function cleanUsername(input: string): string {
  return input.trim().replace(/\s+/g, " ");
}
