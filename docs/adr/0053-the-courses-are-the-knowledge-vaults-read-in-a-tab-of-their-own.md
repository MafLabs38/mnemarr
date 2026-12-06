# 0053 — The courses are the knowledge vaults, read in a tab of their own

- **Status**: proposed
- **Date**: 2026-12-06
- **Spec**: D-73 (builds on D-37, D-05)

## Context

The maintainer keeps his courses in an Obsidian vault, versioned in Git (ADR 0003), and wants to read and extend them from anywhere: a tablet, a work computer where nothing can be installed. The knowledge vault, the notes reader (ADR 0017, 0049), the Git source (ADR 0022) and the writing tools (ADR 0023) already exist; what was missing is a place where **only the courses** are read, laid out the way Obsidian lays out a vault, and usable with a finger.

A real course vault (70 notes: wikilinks with aliases, foldable callouts, tables, Mermaid diagrams, one image with a width) was read note by note in a browser before this was built. Everything but the width of an embedded image was already drawn right; the reader needed no new library.

## Decision

1. **A tab of its own, `/courses`, which is the notes reader limited to one kind of source.** It is the same component, given a scope: the kind it keeps to (`Knowledge`) and the address its links lead to (`/courses`). The tree, the search, the places a note may be made and the notes a link leads to stay in the courses; the reader of all the notes (`/notes`) is unchanged. No second reader, no second set of permissions: the tab obeys `notes.read` and the scope of a key like the rest.
2. **Obsidian's layout, with the panels of an editor: files at the left, the note, and at the right its outline and the notes that link to it.** The outline is read from the headings of the note (a line in a code fence is not one) and a click leads to the heading. In the courses the backlinks are beside the note, not under it. A **bar that is always in view** has a button for each panel (Files, Outline) that opens and closes it, and an edge of each panel is dragged (a pointer, a finger or the keyboard: arrows, Shift, Home, End; a double click goes back to the default width) to change its width. What the person chose is kept on the browser.
3. **It is made for an 11-inch tablet, held across and upright.** Beside the note, which panels start open is decided by the room the note keeps (at least 560 pixels): across, the files; wide, both. Under 1000 pixels the panels are **drawers over the note**: shut at first, one at a time, opened from the bar, shut by a tap on the page behind, by Escape, or when a note or a heading is chosen. A button of the header folds the **main menu** (it starts folded under 1000 pixels, and is still a bar on a phone). On a touch screen the rows and buttons are at least 44 pixels high.
4. **An embedded image keeps the width its note asks for** (`![[picture.png|700]]`, or `|700x300`, the height is left to the picture): the server carries it in the text of the image (`picture.png|700`), as Obsidian writes it, and the interface turns it into a width, never wider than the column. A value that is not a sensible number of pixels (0, negative, above 4000, a caption) asks for none.
5. **Courses are not consolidated.** The consolidation reads conversations and writes the memory vault only; a knowledge vault is indexed and embedded like any source (so it is found by meaning) and is never summarised.

## Consequences

- No new dependency, no new endpoint, no change of the permissions.
- A source is a course if its kind is `Knowledge`; with none, the tab says so and, to a person who manages sources, where to add one.
- The button that folds the main menu is in the header of every page, not only of the courses; the menu starts folded on a screen between 768 and 1000 pixels wide, and the choice is kept.
- Writing in the courses from an assistant (branches, merging, conflicts) is not here: it is the next decision, because it replaces the rule of ADR 0022 that a checkout is only ever fast-forwarded.

## Alternatives considered

- **A separate page with its own code.** Two readers to keep in step (links, rights, search, rendering); every fix twice.
- **A filter in the notes page.** Obsidian's layout and the tablet behaviour do not fit the page that mixes memory, conversations and ideas; a tab named for what the person is doing (studying) is found by asking for it.
- **A library for formulas, a graph view, canvases.** The real vault uses none; they are added when a vault needs them (a dependency is the maintainer's decision).
