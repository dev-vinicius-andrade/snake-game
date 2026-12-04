---
name: Vue.JSnake
description: Multiplayer pixel snake in a night arcade cabinet; square, chunky and pressable.
colors:
  night-cabinet: "#0b0d17"
  panel-navy: "#161a2b"
  raised-navy: "#1f2540"
  bezel-line: "#2c3558"
  screen-white: "#e6e9f5"
  dim-label: "#8b93b8"
  snake-green: "#4ade80"
  snake-green-deep: "#22a45a"
  on-snake-green: "#052e16"
  arcade-violet: "#a78bfa"
  on-arcade-violet: "#1e1b4b"
  food-amber: "#fbbf24"
  signal-blue: "#60a5fa"
  hit-red: "#f87171"
  scrim-black: "#05060d"
typography:
  display:
    fontFamily: "\"Press Start 2P\", ui-monospace, \"Cascadia Mono\", Consolas, monospace"
    fontSize: "0.8rem"
    fontWeight: 400
    lineHeight: 1.6
    letterSpacing: "0.02em"
  label:
    fontFamily: "\"Press Start 2P\", ui-monospace, \"Cascadia Mono\", Consolas, monospace"
    fontSize: "0.65rem"
    fontWeight: 400
    lineHeight: 1.7
    letterSpacing: "0.02em"
  body:
    fontFamily: "Roboto, sans-serif"
    fontSize: "1rem"
    fontWeight: 400
    lineHeight: 1.5
  code:
    fontFamily: "ui-monospace, SFMono-Regular, Menlo, Consolas, monospace"
    fontSize: "0.8125rem"
    fontWeight: 400
rounded:
  none: "0px"
spacing:
  grid: "24px"
  xs: "4px"
  sm: "8px"
  md: "16px"
  lg: "20px"
components:
  button-primary:
    backgroundColor: "{colors.snake-green}"
    textColor: "{colors.on-snake-green}"
    typography: "{typography.label}"
    rounded: "{rounded.none}"
    padding: "8px 16px"
    height: "44px"
  button-secondary:
    backgroundColor: "{colors.arcade-violet}"
    textColor: "{colors.on-arcade-violet}"
    typography: "{typography.label}"
    rounded: "{rounded.none}"
    padding: "8px 16px"
    height: "44px"
  button-text:
    textColor: "{colors.snake-green}"
    typography: "{typography.label}"
    rounded: "{rounded.none}"
  card:
    backgroundColor: "{colors.panel-navy}"
    textColor: "{colors.screen-white}"
    rounded: "{rounded.none}"
    padding: "8px 20px 12px"
  card-title:
    textColor: "{colors.screen-white}"
    typography: "{typography.display}"
    padding: "16px 20px 8px"
  field:
    backgroundColor: "{colors.panel-navy}"
    textColor: "{colors.screen-white}"
    typography: "{typography.body}"
    rounded: "{rounded.none}"
---

# Design System: Vue.JSnake

## Overview

**Creative North Star: "The Night Arcade Cabinet"**

The site is a retro arcade cabinet in a dark room. The page is the cabinet's black body with a faint 24px pixel grid scored into it. Menus are boxed
panels bolted onto that body, with thick bezels and a hard shadow. Buttons are physical: they stand proud of the panel and sink when pressed. The
game board is the lit screen. Everything else stays quiet around it: navy and slate, with a few saturated arcade colors that each mean one thing.

Density sits between game and tool. Player screens (lobby, shop, account) are roomy, with big pressable targets. The admin page uses the same
pieces more tightly: compact fields, tables and small text buttons. It stays in the same cabinet and never switches to a different visual language.

**Key Characteristics:**
- Dark only, on a navy-black body with a faint pixel grid.
- Square corners everywhere (radius 0), set once for every component.
- Thick bezels (3px on cards, 2px on fields) and hard offset shadows; no blur.
- Press Start 2P for titles, buttons and labels; a plain sans for anything read at length.
- Few colors, each with a job: green acts, amber rewards, violet invites, red hurts.

## Colors

A night palette: navy surfaces, slate lines and one saturated color per meaning.

### Primary
- **Snake Green** (snake-green): the main action, the player's snake, success and the selected state. Primary buttons, focus color of fields, links and small text buttons. Text on it is **On Snake Green** (on-snake-green).
- **Deep Snake Green** (snake-green-deep): the shaded side of green, for pressed or secondary green detail and snake body shading.

### Secondary
- **Arcade Violet** (arcade-violet): the second action on a screen and invitations to play with others ("Create private room"). Text on it is **On Arcade Violet** (on-arcade-violet).

### Tertiary
- **Food Amber** (food-amber): food, coins, rewards, highlights and warnings. Badges, earned totals and "something good happened".
- **Signal Blue** (signal-blue): information notices only.
- **Hit Red** (hit-red): damage, errors, danger buttons and destructive actions.

### Neutral
- **Night Cabinet** (night-cabinet): the page body behind everything, with the pixel grid on it.
- **Panel Navy** (panel-navy): cards, dialogs and field backgrounds.
- **Raised Navy** (raised-navy): surfaces inside a panel (variant surfaces, selected rows, chips).
- **Bezel Line** (bezel-line): every border and divider: card bezels, table rules, outlines.
- **Screen White** (screen-white): all body text and titles.
- **Dim Label** (dim-label): captions, hints, help text and secondary numbers.
- **Scrim Black** (scrim-black): the backdrop behind dialogs, nearly opaque.

### Named Rules
**The One Meaning Rule.** Each saturated color means one thing: green acts or is you, amber is reward, violet is with others, red is harm, blue is information. Never use a saturated color for decoration.

**The Dark Cabinet Rule.** There is no light theme. Every surface is a navy step on the night body; text is Screen White or Dim Label.

## Typography

**Display Font:** Press Start 2P (with ui-monospace, Cascadia Mono, Consolas, monospace)
**Body Font:** Roboto (with sans-serif)
**Label/Mono Font:** Press Start 2P for labels; ui-monospace for expressions, formulas and scripts

**Character:** A blocky 8-bit face for anything you press or scan at a glance, beside a neutral sans for anything you read. The pixel face is small and set loose (0.02em) because it is wide and dense.

### Hierarchy
- **Display** (400, 0.8rem, line-height 1.6): card and dialog titles, the logo line, section headings in the pixel face; wraps rather than truncates.
- **Label** (400, 0.65rem, line-height 1.7, 0.02em): buttons, tabs, chips, HUD labels and the boxes of the rule chain. Never uppercase.
- **Body** (400, 1rem, line-height 1.5): descriptions, help text, table cells, form values and everything read as sentences.
- **Code** (400, 0.8125rem): rule expressions, formulas and perk scripts in monospace.

### Named Rules
**The Wrap, Never Clip Rule.** Pixel type is wide: a long button or title wraps onto another line (white-space normal) instead of being cut or shrunk below 0.65rem.

## Layout

Pages sit in a centered container (Vuetify grid) on the 24px pixel grid. Cards use 20px side padding, 16px above the title and 8 to 12px around content.
Buttons are at least 44px tall for touch. Player screens stack into a single column on phones; the admin page puts lists beside forms on wide screens and stacks
them on narrow ones. The game screen fills the window with no page scrollbar. Text rows and fields keep comfortable density; admin tables use the
comfortable table density too.

## Elevation & Depth

Depth is drawn like an 8-bit sprite: hard offset shadows in near-black (55% black), never blurred. Panels sit 4px off the body to the right and down;
buttons stand 4px proud and drop to 1px when pressed, moving down 3px. Flat text buttons and icon buttons carry no shadow. Dialogs float over a nearly
opaque black scrim rather than a blur.

### Shadow Vocabulary
- **Panel drop** (`box-shadow: 4px 4px 0 rgba(0, 0, 0, 0.55)`): every card and boxed panel.
- **Button stand** (`box-shadow: 0 4px 0 rgba(0, 0, 0, 0.55)`): filled buttons at rest.
- **Button pressed** (`box-shadow: 0 1px 0 rgba(0, 0, 0, 0.55)` with `translateY(3px)`): filled buttons while held.

### Named Rules
**The Hard Shadow Rule.** Shadows have a zero blur radius and a solid offset. No glows, no soft shadows, no gradients on surfaces.

## Shapes

Every corner is square (radius 0): the theme sets it once for every component, and custom pieces follow it. Edges are thick and visible: 3px bezels
on cards, 2px outlines on fields and the rule chain's boxes, 1px rules inside tables. Dashed borders mark something optional or secondary (the Pace
box, an "add" slot). Shapes are rectangles; circles appear only in the game itself.

## Components

### Buttons
Chunky and pressable, like cabinet buttons.
- **Shape:** square (0px), at least 44px tall, pixel label that wraps.
- **Primary:** Snake Green fill with On Snake Green text; flat, with the Button stand shadow.
- **Hover / Focus / Active:** Vuetify's overlay tint on hover and a visible focus ring; held down it sinks 3px and its shadow shrinks to 1px (50ms).
- **Secondary:** Arcade Violet fill for the second choice on a screen.
- **Text / Plain:** no fill and no shadow, green label; for row actions, "Refresh" and tight admin toolbars. Destructive text buttons are red.

### Cards / Containers
- **Corner Style:** square (0px).
- **Background:** Panel Navy.
- **Shadow Strategy:** Panel drop (see Elevation & Depth).
- **Border:** 3px Bezel Line.
- **Internal Padding:** title 16px 20px 8px; content 8px 20px 12px; actions 8px 16px 16px.

### Inputs / Fields
- **Style:** outlined, square, 2px outline at 35% opacity, comfortable density; hint and error text appear only when needed.
- **Focus:** the outline turns Snake Green.
- **Error / Disabled:** error text and outline in Hit Red; disabled fields dim.

### Navigation
Tabs in the pixel label face across the top of a card; the active tab is marked in Snake Green. The top bar carries the logo and the account; on phones
the tabs scroll sideways.

### Rule chain (signature)
On the admin page a rule mechanic reads as a horizontal chain of small square boxes (about 128 by 84px, 2px bezels; caption in the pixel face, summary in the sans): When, Only if, Then 1 to 4, a dashed "+" slot and a dashed Pace box, joined by arrows. Each box shows a lower-case caption and a few words; clicking it opens that part in a dialog. The selected or hovered box takes a green bezel; a box with a problem takes a red one and a "!". The chain wraps into a column on narrow screens.

## Do's and Don'ts

### Do:
- **Do** keep every corner square (0px), including custom components and dialogs.
- **Do** give panels a 3px Bezel Line border and the 4px hard Panel drop.
- **Do** let filled buttons sink 3px when pressed, and keep them at least 44px tall.
- **Do** use Press Start 2P for titles, buttons, tabs and labels, and the sans for sentences.
- **Do** keep each saturated color to its one meaning (The One Meaning Rule).
- **Do** honor reduced motion: transitions and animations collapse to near zero.

### Don't:
- **Don't** round a corner anywhere.
- **Don't** use soft, blurred or glowing shadows, or gradients on surfaces; shadows are hard offsets only.
- **Don't** add a light theme or a light surface; the site is dark only.
- **Don't** set long text in the pixel face or below 0.65rem; wrap instead of clipping.
