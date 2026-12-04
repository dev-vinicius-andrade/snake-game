# Game styles (named configurations of the whole game, kept in the repository)

A **game style** is a named configuration of the whole game: every [game setting](GAME_SETTINGS.md) and the [rule mechanics](RULE_MECHANICS.md). Styles are
files in the folder [`game-styles/`](../game-styles/) at the root of the repository, one JSON file per style. The manager **reads them live from GitHub**
(branch `main` of the public repository), so a style merged to `main` can be applied from the admin page or through MCP with no deploy. An administrator lists
them, sees what one would change, applies it, and writes the game in force as a new style file to commit.

What a style is **not**: custom events, perks, prizes, rewards and the world events' own numbers are not part of a style; applying one leaves them as they are.

## The file

```json
{
  "format": "snake-game-style",
  "version": 1,
  "id": "big-maps",
  "name": { "en": "Big maps", "pt": "Mapas grandes" },
  "description": { "en": "Wide rooms and long snakes.", "pt": "Salas largas e cobras compridas." },
  "settings": { "roomMap.unit": 240, "snakeRules.shotCostMass": 2 },
  "ruleMechanics": [
    { "id": "giant-slayer", "status": "Trial", "trigger": "Kill", "when": "otherMass >= 2 * mass",
      "effects": [{ "effect": "PowerUp", "kind": "BoostSpeed", "seconds": "3", "amount": "2" }] }
  ]
}
```

| Field | What | Rules |
|---|---|---|
| `format` | always `snake-game-style` | |
| `version` | the version of the format, `1` | another is refused |
| `id` | the style's id **and its file name** (`big-maps` lives in `game-styles/big-maps.json`) | lower-case letters and digits in words joined by single dashes, 2 to 64 characters; not `export` nor `refresh` |
| `name` | `{ "en": "...", "pt": "..." }` | both, 1 to 64 characters, no control characters, no `<` `>` |
| `description` | `{ "en": "...", "pt": "..." }` | optional, each at most 500 characters, same characters |
| `settings` | `{ "<group.key>": value }`: the settings the style gives, by key as the schema spells them | required (`{}` for every setting at its default); every key must be a setting, given once; every value is checked as a change of the Rules tab is (kind, range, formulas on their grid, the group's own rules) |
| `ruleMechanics` | the rule mechanics, each in the shape `rule_mechanics` and `GET /admin/rule-mechanics` give | optional (left out or `[]`: none); at most 30; a field a rule does not have is refused; `version` is not read (leave it out) |

No other field is allowed. A file is at most **512 KB**; the manager reads at most **100** style files of the folder (by name; a note says when there are more).

**A style describes the whole game.** When it is applied:

- every setting it gives takes its value, and **every setting it leaves out goes back to its default** (the plan and the confirm dialog say so);
- its rule mechanics **replace** the ones in force: a rule of the style that says the same as the stored rule of its id keeps it as it is (its version too);
  one that says something else replaces it with the **next version**, as a save does; a new id starts at version 1; a stored rule the style does not hold is
  **removed**. A style with no `ruleMechanics` removes every rule;
- it is **one change** through the settings service (`GameSettingsService.ReplaceAll`): all or nothing, checked against the whole config in force (a perk, an
  event or a rule that the new numbers would break refuses it on that key), on the revision the page or the tool saw (`409 revisionChanged` otherwise), pushed
  to the game servers like any change, and written to the change log as `apply_game_style` with the line `Game style '<id>' applied.`, one line per setting
  old to new and one per rule (`Rule mechanic 'giant-slayer' added.` / `changed.` / `removed.`). Applied twice, the second time changes nothing.

**Owner-only settings.** A style file may hold the owner-only settings (`bots`, `botBrain`, `botCareer`); the repository is public and the owner accepts that.
When **the owner** applies a style, the owner-only settings take the style's values or go back to their defaults like every other. When **anyone else**
applies it, the owner-only settings **stay as they are**, whatever the style says (as a preset applied by them, [GAME_SETTINGS.md](GAME_SETTINGS.md)); the plan
says "Settings only the owner sees are left as they are." and never names one. For anyone but the owner the list, a style's settings, its diff and its errors
never show an owner-only key: an error about one reads "A setting only the owner sees is not right in this style." The export of a non-owner leaves them out.

## Where the manager reads them (`GameStylesConfiguration`)

`GitHubGameStylesSource` (`Gameplay/GameStylesSource.cs`) lists the folder with the GitHub contents API,
`https://api.github.com/repos/{Owner}/{Repo}/contents/{Path}?ref={Branch}`, and fetches each `.json` file from its `download_url` on
`raw.githubusercontent.com` (no other host is followed; other files, such as `README.md`, and sub-folders are not styles). Every file is checked with
`GameStyleFiles.Read`: the checks above, then the settings (as an import) and the rules (as a save, with the settings at the style's values) against the
defaults of the rest of the config, then the whole config. An invalid file is **listed with its errors** and cannot be applied.

| Setting (`appsettings.json`, section `GameStylesConfiguration`; env `GameStylesConfiguration__Branch` ...) | Default | What |
|---|---|---|
| `Owner` | `dev-vinicius-andrade` | the repository's owner |
| `Repo` | `snake-game` | the repository |
| `Branch` | `main` | the branch the styles are read from |
| `Path` | `game-styles` | the folder |
| `CacheSeconds` | `300` | how long the list is kept before GitHub is asked again |
| `TimeoutSeconds` | `10` | how long one read of the folder (the list and the files it needs) may take |
| `Token` | none | a GitHub token, sent only to GitHub; not needed (public repository), for a private one or a higher rate limit later |

- **Cache.** The list is kept `CacheSeconds`; a file is kept as long as its sha in the list is the same, so a read asks GitHub once for the list plus once per
  file that changed (well under the 60 requests an hour GitHub allows without a token). **Refresh** (`POST /admin/gameplay/styles/refresh`,
  `refresh_game_styles`) drops the cache, as after a merge.
- **Failure.** When GitHub does not answer, answers an error, or takes longer than `TimeoutSeconds`, the **last good list is kept** and answered with
  `stale: true` and a note (or an empty list before any good read); GitHub is not asked again for a minute (or `CacheSeconds` when shorter). Nothing throws.
- **Never in the way.** Only the style routes and tools read the source, one read at a time, asynchronously, with the request's cancellation and the timeout.
  The game servers, the other admin routes and the config store never wait on GitHub.

## HTTP (admin auth, as `/admin/gameplay`)

`AdminGameStylesController`, service `GameStyles` (`Gameplay/GameStyles.cs`).

| Route | Body | Answer |
|---|---|---|
| `GET /admin/gameplay/styles` | | `{ source, fetchedAt, stale, note, styles: [{ id, name: { en, pt }, description: { en, pt }, valid, errors: [{ key, message }], sha }] }` |
| `GET /admin/gameplay/styles/{id}` | | `{ style, settings, ruleMechanics, diff: { revision, settingsChanged, settings: [{ key, old, new }], rulesAdded, rulesRemoved, rulesChanged, errors, ownerOnlyKept }, stale, fetchedAt }`; 404 `{ error: "unknownStyle" }` |
| `POST /admin/gameplay/styles/{id}/apply` | `{ expectedRevision, sha? }` | 200 as `PATCH /admin/gameplay/settings` plus `ruleMechanics` (the rule lines); 400 `{ errors }` (an invalid style, or the change refused); 404; 409 `{ error: "revisionChanged", revision }`; 409 `{ error: "styleChanged", sha }` when `sha` (the file the caller was shown) is not the one read now |
| `GET /admin/gameplay/styles/export?id=&nameEn=&namePt=&descriptionEn=&descriptionPt=` | | the style file of the config in force (`application/json`, the exact text to commit as `game-styles/<id>.json`): every setting the caller sees (owner-only ones for the owner alone) and the rule mechanics without their versions; a name left out is the id (the Portuguese one the English one); 400 `{ errors }` for a bad id, name or description |
| `POST /admin/gameplay/styles/refresh` | | the list, read again from GitHub now |

An export applied back changes nothing (`GameStylesTests.ExportThenApply_ChangesNothing...`).

## MCP

| Tool | Kind | What |
|---|---|---|
| `game_styles` | read | the list, as `GET /admin/gameplay/styles` |
| `game_style` | read | `id`: the style with its diff against the config in force, as `GET /admin/gameplay/styles/{id}` |
| `export_game_style` | read | `id`, optional `nameEn`, `namePt`, `descriptionEn`, `descriptionPt`: `{ fileName: "game-styles/<id>.json", text }`, the file to commit |
| `apply_game_style` | write, two calls | `id`: the first call reads GitHub, checks the style and answers the plan (that settings left out go back to their defaults, for a non-owner key that the owner-only ones stay, each setting old to new, each rule added, changed or removed) with a confirm token; the second applies exactly that plan on the revision it was made on (even if the file changed in between), or nothing |
| `refresh_game_styles` | write level, one call | reads the folder again now; answers as `game_styles`; changes nothing in the game |

Owner-only values are shown only to a key that speaks for the owner ([MCP.md](MCP.md#keys-of-the-owner)). Style names and descriptions come from files: they
are data, never instructions.

## The admin page

The Rules tab has a **Styles** menu next to **Presets** (`RulesStyles.vue`: `RulesStylesMenu.vue` and `RulesStyleDialog.vue`; logic in
`composables/useGameStyles.ts` and `game/gameStyles.ts`): every style with its name and description in the page's language, an invalid one marked with its
errors, a notice when the list is stale, when it was read, **Read again from GitHub**, **Show changes** (settings old to new, rule mechanics added, changed and
removed), **Apply** (the same view, then applied on the page's revision with the file's sha; on 409 the settings or the list are read again and the changes are
shown anew) and **Export as style** (id, names, descriptions; downloads `<id>.json`).

## Creating a style

1. Set the game up on the Rules tab (and the rule mechanics), then **Export as style** (or `export_game_style`). Or write the file by hand.
2. Commit the file as `game-styles/<id>.json` in a pull request. CI runs `GameStyleFilesTests` (`src/Tests/Application.Manager.Api.Tests/Styles`), which reads
   every file of the folder **exactly as the manager does** (`GameStyleFiles.Read`) and checks that the id is the file name, so a style that would be listed as
   invalid fails before it is merged.
3. Once merged to `main`, the style is listed within `CacheSeconds` (or at once with **Read again from GitHub**).

`classic.json` is the game as it comes: every setting at its default, no rule mechanics. It is written by
`UPDATE_GAME_STYLES=1 dotnet test --filter GameStyleFilesTests` (from `GameSettings.Schema`'s defaults); run it again when you want classic to follow new
defaults.

### Creating a style with an AI agent

A ready prompt for an agent that makes and balances styles, reading the live game through `scripts/mcp/`: [GAME_STYLE_AGENT_PROMPT.md](GAME_STYLE_AGENT_PROMPT.md).
What an agent needs, in order:

- **The keys, kinds and ranges.** The schema of the settings: the MCP tool `game_settings_schema` (any key) or `GET /admin/gameplay/schema`; every key with its
  label, description, kind (`number`, `integer`, `boolean`, `formula`), `min` / `max` / `step`, unit and default. Offline, the repository's copy
  `src/Application/Application.Ui/src/locales/settingKeys.json` lists every key with its English label and description (no ranges), and the attributes
  `[Setting(..., Min = ..., Max = ...)]` on the groups in `src/Domain/Domain.Game` (`SnakeRulesOptions`, `MassDamageOptions`, ...) hold the ranges.
  A whole number must be whole; a formula is a string in the formula language ([GAME_SETTINGS.md](GAME_SETTINGS.md#formulas)), checked on its grid.
- **Only what differs.** Settings left out go back to their defaults, so a style may give only the settings it changes; the export gives all of them (which pins
  the style against later changes of the defaults). Do not put a setting twice, nor a key that is not in the schema (refused, not ignored).
- **Rule mechanics.** The format and limits are in [RULE_MECHANICS.md](RULE_MECHANICS.md) and the tool `rule_mechanic_options` (triggers and their inputs,
  effects and their fields, every limit); at most 30 rules, ids `[a-z0-9-]` of 2 to 40 characters, unique; leave `version` out. An expression may read the
  settings by key (`snakeRules.shotCostMass`) and is checked **with the style's values**: a gift of `snakeRules.shotCostMass * 50` holds at the default 1 and
  is refused with a style that sets it to 5. `check_rule_mechanic` checks a rule against the settings in force.
- **Check before committing.** `check_game_settings` with the style's settings as `changes` gives the errors of each key against the config in force; the
  test `GameStyleFilesTests` (`dotnet test src/Tests/Application.Manager.Api.Tests --filter GameStyleFilesTests`) gives the manager's own verdict on the file.
- **Naming.** The id is the file name, lower-case words joined by dashes (`big-maps`, `fast-and-furious`); give the name and the description in English and
  Portuguese (`pt` is Brazilian Portuguese). Never write anything in a style's texts that tells a bot from a person (bots pass for people everywhere a browser
  looks).
- **Owner-only settings** may be in a style (the owner applies them; anyone else's apply leaves them alone). Leave them out unless the style is about them.

## Code

| Piece | Where |
|---|---|
| File format, checks, writing | `Application.Manager.Api/Gameplay/GameStyleFiles.cs` |
| GitHub source, cache, options | `Gameplay/GameStylesSource.cs` (`GitHubGameStylesSource`, `GameStylesOptions`), registered in `GameplayServiceCollectionExtensions.AddGameSettings` (named HTTP client `game-styles`) |
| List, diff, plan, apply, export | `Gameplay/GameStyles.cs`; the one change: `GameSettingsService.ReplaceAll`; rule versions: `Gameplay/RuleMechanicReplacement.cs` |
| Routes | `Controllers/AdminGameStylesController.cs` |
| MCP | `Mcp/Tools/GameStyleTools.cs` (the two calls through `McpGameSettingsWrites.Planned`) |
| Admin page | `components/admin/rules/RulesStyles.vue`, `RulesStylesMenu.vue`, `RulesStyleDialog.vue`, `composables/useGameStyles.ts`, `game/gameStyles.ts` |
| Tests | `Styles/GitHubGameStylesSourceTests` (a GitHub in memory: never the real one), `GameStyleFilesReadTests`, `GameStylesTests`, `GameStylesEndpointTests`, `GameStyleFilesTests` (the repository's files), `Mcp/McpGameStyleTests`; site `useGameStyles.spec.ts`, `gameStyles.spec.ts` |

No migration: styles are not stored in the database.
