# Read your courses

The **Courses** tab of the menu is your course vault, read the way Obsidian shows it, in a browser: on a tablet, or on a computer where you cannot install anything.

## Set it up

1. Put your courses in a Git repository (an Obsidian vault is one).
2. Declare it as a source of kind **Knowledge**: the Sources page, or the `knowledge` section of the [configuration document](../configuration.md) with its `repository` (see [Git sources](../configuration.md#git-sources-git)). A token that can only read is enough to read; to let an assistant write, the source is open for writing and the token must be allowed to push.
3. The **Courses** entry of the menu now lists it. Without a source of that kind, the tab says so.

## What you see

- **A bar that stays in view** with a **Files** button (left) and an **Outline** button (right): each opens or closes its panel, as in an editor. A button at the left of the header folds the main menu too.
- **At the left, the files** of the vault as folders and notes; a filter above them, and a search over the courses only (by words and by meaning).
- **In the middle, the note**: wikilinks (with their aliases), foldable callouts, tables, task lists, Mermaid diagrams, mathematical formulas (`$x^2$` in a line, `$$ ... $$` as a block, as in Obsidian) and images, with the width the note asks for (`![[schema.png|700]]`).
- **At the right, the outline** of the note (a click leads to the heading) **and the notes that link to it.**
- A link to another note stays in the Courses tab.

## Make the room you need

- **Drag the edge** of a panel to make it wider or narrower (with a finger too). With the keyboard: focus the edge, then the left and right arrows (Shift for bigger steps), Home and End for the least and the most. A double click goes back to the default width.
- What you open, close and resize is kept on that browser.
- On a wide screen the files, and the outline when there is room, open by themselves; the note always keeps at least 560 pixels.

## On a tablet

- **Held across** (an 11-inch tablet is about 1190 pixels wide): the files are open beside the note. Open the outline from the bar; fold the main menu if you want more room.
- **Held upright** (under 1000 pixels): the panels are **drawers over the note**, shut at first. Tap **Files** or **Outline** to open one; tap the page behind, press Escape, or choose a note or a heading to shut it. The main menu is folded; the button at the left of the header brings it back.
- On a touch screen the rows are large enough for a finger.

## What it does not do

- It does not draw formulas, the graph view or canvases of Obsidian.
- It does not replace Obsidian for writing: your vault stays a plain Git repository that Obsidian and its Git plugin open as before.
- Courses are found by meaning like any note, but they are never summarised into the memory.
