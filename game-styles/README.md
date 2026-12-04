# Game styles

Each `.json` file here is a **game style**: a named configuration of the whole game (every game setting and the rule mechanics). The manager reads
this folder live from GitHub (branch `main`), so a style merged here can be applied from the admin page (Rules tab, **Styles**) or through MCP
(`game_styles`, `apply_game_style`) without a deploy.

- One style per file; the file name is the style's `id` (`big-maps.json` holds `"id": "big-maps"`).
- Settings a style leaves out go back to their defaults when it is applied; its rule mechanics replace the ones in force.
- CI checks every file here exactly as the manager does (`GameStyleFilesTests`), so a broken style fails before it is merged.

The format, the rules and how to make one (with an AI agent too): [docs/GAME_STYLES.md](../docs/GAME_STYLES.md).
