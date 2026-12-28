# Handoff: snake game, open gaps and an impeccable design pass

You are picking up work on a multiplayer pixel-art snake game. Repo: `E:\_Development\_repos\dev-vinicius-andrade\snake-game`. It is a **PUBLIC** GitHub repo, `dev-vinicius-andrade/snake-game`. Live at https://snake.web.games.andradev.io (v1.0.82).

## 0. Load memory first (before anything else)

1. Run `/resume`. It loads the Obsidian vault at `$VAULT_DIR` (`E:/repos/github/dev-vinicius-andrade/ai-vault`). Read `<vault>/CLAUDE.md` before writing any note.
2. Read these vault notes:
   - **Project memory:** `personal/snake-game/CLAUDE.md`, the Permanent facts.
   - **Where the work stopped:** the newest log, `personal/snake-game/logs/2026-12-04-snake-game-config-engine-done-game-styles-rule-chain-design-md.md`. Read its "Pending" and "State for resume".
   - **Decisions:**
     - `personal/snake-game/architecture/decisions/2026-12-04-01-rule-mechanics-edited-as-a-chain-of-boxes.md`
     - `personal/snake-game/architecture/decisions/2026-12-03-01-game-styles-live-in-git-read-from-github.md`
     - `personal/snake-game/architecture/decisions/2026-12-02-02-every-rule-tunable-through-one-settings-engine.md`
     - `personal/snake-game/architecture/decisions/2026-11-29-01-bots-are-accounts-that-pass-as-players.md`
   - **Map of every note:** `personal/snake-game/_moc.md`. Open the permanent notes it links when they touch your task, for example `vue-i18n-te-is-true-for-message-groups` and `ci-run-watch-match-by-head-sha`.
   - **Deploy recipe:** `snake-game-deploy-homelab`. Read it only; never run it unless the owner says so.
3. In the repo, read:
   - `CLAUDE.md`
   - `PRODUCT.md` (users, positioning, WCAG 2.2 AA)
   - `DESIGN.md` ("The Night Arcade Cabinet")
   - `.impeccable/config.json`
   - `docs/RULE_MECHANICS.md`
   - `docs/GAME_SETTINGS.md`
   - `docs/MCP.md`
   - `docs/LOCAL_DEV.md`
4. When you finish or pause, run `/save` and then `/sync`.

## 1. State

- **Branch:** `main` at `d0fbee0`, one commit ahead of `origin/main` (`4d760b3` = v1.0.82). That commit is an impeccable detector ignore for the Roboto font. Push it only together with the next change, and only when the owner says.
- **Last green suites:**
  - .NET 433 / 2131 / 3419
  - vitest 232 files / 3498 tests
  - vue-tsc and the build green
  - CI green

## 2. Rules you must follow

- **Style:**
  - Reply to the owner in terse "caveman" style.
  - Code, commits and docs are in normal English.
- **Skills:**
  - .NET work: follow `/develop:dotnet8`.
  - Vue work: follow `/vue-skills-bundle:vue-best-practices`.
  - Frontend is `src/Application/Application.Ui` (Vue). Ignore `Application.Ui.Angular` completely.
- **Change discipline:**
  - Tests first, small commits, plain subjects, no attribution lines.
  - Stage by explicit path.
  - Never commit `src/Application/Application.Ui/auto-imports.d.ts` or `components.d.ts`. Reset them with `git checkout --`.
  - Keep the shell's cwd at the repo root. Use subshells or `git -C`.
- **MCP tools:** every new or changed admin feature gets its MCP tools in the manager's MCP server in the same change (`docs/MCP.md`): read tools, and write tools that take two calls.
- **Parallel workers:** savvy-flow workers run with `isolation: "worktree"`. Review their diffs adversarially before cherry-picking onto `main`.
- **Never do any of these unless the owner says so in chat:**
  - Push, deploy, or push any `v*` tag. Tags trigger the itch.io upload. Itch.io stays unpublished until the gaps and the design pass below are finished and the owner says go.
  - Apply DB migrations. These are applied only by hand, via `SNAKE_DB` from `deploy/homelab/.env`, and never printed.
- **Secrets:**
  - Never print or commit secrets: API keys, the admin key, the Harbor password, the Redis password, the sops age key.
  - Never type passwords or keys into the browser.
  - `podman login` is done by the owner.
- **Bots:**
  - Bots pass for people. `is_bot` and `bot:` ids must never reach a browser or a non-owner MCP key.
  - No public text may reveal disguised bots. Open `BOT_` bots may be mentioned.
  - Bot settings are owner-only.
- **Hands off:** don't touch `deploy/homelab/.env.example`, the untracked `.claude/` or `snake-game.code-workspace`, or the owner's home-lab files.
- **Permission denied:** stop and explain. Don't work around it.
- **Testing traps:**
  - Component specs use `src/test/mountAdmin.ts` and `src/test/fakeAxios.ts`. jsdom applies to `components/**` and `views/**`.
  - Never `vi.mock` a composable that re-imports `useGameSettings`. The auto-import loop hangs vitest.

## 3. Gaps to close (one commit or a small series each, with tests)

1. **Gameplay tab skips the revision check.** It does not send `expectedRevision` on PUT, so two admins can overwrite each other. Send it the way the Rules tab does, and handle the 409 with a reload prompt.
2. **403 shown as "invalid key".** When the server answers a presets request with 403 `ownerOnly`, the UI says "invalid key". Show an owner-only message instead, in en and pt.
3. **No rate limit on rule check/evaluate.**
   - The manager endpoints that check or evaluate rule expressions have no rate limit. Add one with the .NET 8 rate limiter, per key, and make the numbers configurable.
   - Add tests.
   - Expose it via MCP if it is a setting.
4. **Mechanics picker loses the sort.** When a rule is open, the list folds into a picker (`MechanicRulePicker`), and the picker ignores the sort the table had (`useSortableTable`). Keep the same order.
5. **Weak summary for multi-row groups.** In the chain box, a group with several rows summarises only as "all of N" / "any of N" (`game/conditionSummary.ts`, `RuleChainBox.vue`).
   - Show the first row plus "+N more".
   - Truncation must wrap and never clip (DESIGN.md rule "Wrap Never Clip").
6. **IconPicker warnings.** A passed `class` is dropped (fallthrough attrs), and a required prop triggers a warning. Fix both and add a spec.
7. **ESLint doesn't run.** It is missing the generated auto-import ESLint config (it is absent in fresh worktrees). Make `npm run lint` work from a clean checkout without committing generated `.d.ts` files, then fix or report the lint errors it shows.
8. **Report only, don't change:** list in your final report any Portuguese owner-only labels that read oddly ("graus", "Mite", "antecipação", "visão à frente", "gula", "ousadia", "impacto/raio", "prêmio do cofre"). The owner decides the wording.

## 4. Impeccable design pass

Use the `impeccable` skill.

1. **Set up:**
   - Run `impeccable context` once.
   - Respect `DESIGN.md`: square corners only, hard offset shadows only (no blur), dark only, Press Start 2P for display and labels, Roboto for body text, and its named rules One Meaning, Dark Cabinet, Wrap Never Clip, Hard Shadow.
   - Respect `PRODUCT.md`: casual players first, eye/face-tracking players are first-class, WCAG 2.2 AA.
2. **Critique** (`/impeccable critique`), then **audit** (`/impeccable audit`), on:
   - The admin **Mechanics** tab: the rule chain, the part dialogs, the picker. It shipped in v1.0.82 and nobody has seen it in a browser yet.
   - The other admin tabs: Rules, Gameplay, Rooms, Rewards.
   - The player flow: home and join, the in-game HUD, the death screen, and the private room host screen. Check eye/face control affordances, target sizes and focus visibility.
   - The itch.io store page `docs/itch-page.html`. The impeccable hook already flags 6 low-contrast texts there (lines 8, 10, 16 and more), so fix them to WCAG AA. Also fix `docs/itch/cover.html`, where the hook flags tiny body text at line 66 (the footer line, under 12px; use at least 14px). If `docs/itch/cover.png` is rendered from that file, re-render it, and check `docs/itch/banner.html` for the same problems. These pages are Persuade surfaces, so they may be bolder than the app, but they stay inside DESIGN.md's world. Change only these files. The game will not be published on itch.io until this handoff's work is finished and the owner says so. Never push a `v*` tag or trigger `itch.yml`.
3. **Fix the material findings** with the matching refine commands (`polish`, `layout`, `typeset`, `clarify`, `harden`, `adapt`). Stay in refinement mode: keep the incumbent world, copy and behaviour. Ask before changing factual copy.
4. **Verify by looking:**
   - Run the UI locally per `docs/LOCAL_DEV.md` (port 5143). Use `impeccable shot <page>` or the built-in browser preview.
   - Check desktop and phone widths.
   - Admin pages need the local dev key from the committed local appsettings, never a production key. If you cannot reach a page locally, say so; don't guess.
5. **Keep DESIGN.md in sync:** if a fix adds or changes a token or a component rule, update `DESIGN.md` and `.impeccable/design.json` in the same commit.

## 5. Done means

- Every gap in section 3 is fixed with tests, or explained if not fixed.
- Design findings are fixed, or listed with a reason.
- The suites are green:
  - From `src/`: `dotnet build SnakeGame.sln` and `dotnet test SnakeGame.sln`.
  - From `src/Application/Application.Ui`: `npm test`, `npm run build`, `npm run lint`.
- Commits are on local `main`, not pushed.
- Final report to the owner:
  - What changed, per gap.
  - Design findings: fixed or deferred.
  - Before/after screenshots of the Mechanics tab, the itch page and the itch cover.
  - The Portuguese labels list.
  - What still needs the owner: push and deploy, an MCP read key for `scripts/mcp/.env`, label wording.
- Then `/save` and `/sync`.
