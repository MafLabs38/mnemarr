# 0049 — The notes reader is an explorer tree and no longer shows tags

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-01
- **Spec**: D-37 (partly supersedes point 1 of [0017](0017-a-notes-reader-in-the-interface.md))

## Context

ADR 0017 gave the interface a notes reader that "lists the backlinks and the tags of a note". The Notes page showed the sources as stacked boxes, one under the other. The maintainer disliked them from the start and, on 2026-11-26, tried three layouts in the sandbox: columns (rejected: "a table", each category had to be opened to be seen), a tree that grows to the right (rejected: it looked like a draft), then an explorer at the side, as in VS Code, Notion, Obsidian or Drive, which he accepted. He also found the tags of the reader useless there.

## Decision

1. **The reader is an explorer tree at the side, with the note on the right.** Every category is visible at once, one colour per kind of source (memory, conversations, knowledge), with a header that sticks while scrolling; the way to the open note always opens; the folders a person opens or closes are remembered by the browser, and forgotten at sign-out with the last note read (they are paths of the memory).
2. **The reader no longer shows the tags.** They are still read when a note is indexed (D-41), listed by the API and by the MCP tool `list_tags`; a search finds a tag only where it is written in the text of a note.

The rest of ADR 0017 holds.

## Consequences

- The `/notes?tag=` view of the interface goes away; the API that served it stays for the API and MCP clients.
- What the browser remembers of the Notes page (`mnemarr.notes.*` in `localStorage`) is cleared with the rest of the session's data when a person signs out.

## Alternatives considered

- **Columns, one per folder level**: rejected by the maintainer (a table; a category is seen only once opened).
- **A tree that grows to the right**: rejected by the maintainer (not natural, looks unfinished).
- **Keeping the tags in the reader**: rejected by the maintainer; a graph view in the style of Obsidian may come later.
