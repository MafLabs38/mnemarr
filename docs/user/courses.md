# Read your courses

The **Courses** tab of the menu is your course vault, read the way Obsidian shows it, in a browser: on a tablet, or on a computer where you cannot install anything.

## Set it up

1. Put your courses in a Git repository (an Obsidian vault is one).
2. Declare it as a source of kind **Knowledge**: the Sources page, or the `knowledge` section of the [configuration document](../configuration.md) with its `repository` (see [Git sources](../configuration.md#git-sources-git)). A token that can only read is enough to read; to let an assistant write, the source is open for writing and the token must be allowed to push.
3. The **Courses** entry of the menu now lists it. Without a source of that kind, the tab says so.

## What you see

- **At the left, the files** of the vault as folders and notes; a filter above them, and a search over the courses only (by words and by meaning).
- **In the middle, the note**: wikilinks (with their aliases), foldable callouts, tables, task lists, Mermaid diagrams and images, with the width the note asks for (`![[schema.png|700]]`).
- **At the right, the outline** of the note (a click leads to the heading) **and the notes that link to it.**
- A link to another note stays in the Courses tab.

On a tablet held upright the files fold behind a **Show the files** button and fold again when you choose a note. On a touch screen the rows are large enough for a finger.

## What it does not do

- It does not draw formulas, the graph view or canvases of Obsidian.
- It does not replace Obsidian for writing: your vault stays a plain Git repository that Obsidian and its Git plugin open as before.
- Courses are found by meaning like any note, but they are never summarised into the memory.
