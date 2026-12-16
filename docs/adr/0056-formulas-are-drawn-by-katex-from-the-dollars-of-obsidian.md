# 0056 — Formulas are drawn by KaTeX, from the dollar signs of Obsidian

- **Status**: proposed
- **Date**: 2026-12-15
- **Spec**: D-76 (builds on D-41, D-73)

## Context

A course vault written in Obsidian is full of formulas (`$A\mathbf{x}=\lambda\mathbf{x}$` in a sentence, `$$ ... $$` as a block). Obsidian draws them with MathJax. The notes reader showed them as the raw text, which made the algebra courses unreadable on the web: the first real case was a linear algebra course of seventeen notes and about twelve thousand formulas, with matrices, sums, hats and underbraces, in sentences, in callouts and in table cells.

A note is untrusted text (D-41): nothing a formula says may run, load or link anything.

## Decision

1. **The reader draws `$...$` (in a line) and `$$...$$` (a block, or inside a sentence) as Obsidian does.** `remark-math` finds them in the Markdown, as it finds the rest of the syntax, so that a formula in a table cell, a callout or a list works like any other text. A block that follows a line of text without a blank line is still a block.
2. **A dollar sign that is not a formula stays text, by the rule of Obsidian**: the opening `$` is not followed by a space, the closing one is not preceded by a space and not followed by a digit. `It costs $5 and $10` and `echo $HOME and $PATH` (a conversation, a shell lesson) are not formulas. A small plugin gives back to the text what `remark-math` took for a formula and Obsidian would not.
3. **KaTeX draws the formula, in a component of its own, fetched when a note has one.** Like the Mermaid diagrams, the library, its stylesheet and its fonts are loaded only by a page that shows a formula, and the text of the formula is shown while it loads. A formula that KaTeX cannot draw (a command it does not know, a typo) is shown as it was written, with the reason as a tooltip; the others on the page are drawn. A wide formula scrolls inside its block.
4. **A formula stays untrusted.** `trust` is off (no `\href`, `\url`, `\includegraphics`, `\htmlStyle`: KaTeX writes the command in red and makes no link, no image), the size of what a formula may draw and its macro expansions are bounded, a formula is limited in length, and KaTeX builds the result with DOM nodes, never by parsing HTML. The Content-Security-Policy does not change: the fonts come from the same origin, and the stylesheet is a file.
5. **It is the reader of notes, so it is everywhere a note is shown**: the Notes page, the Courses tab and the preview of the editor. The chat renders its own Markdown and is not part of this decision.

## Consequences

- Two direct dependencies, `remark-math` and `katex` (already in the image through Mermaid, now pinned), and what `remark-math` brings (`mdast-util-math`, `micromark-extension-math`, `unist-util-remove-position`, the types of KaTeX). `micromark-extension-math` declares KaTeX 0.16 for a function the reader does not use; it stays in the lockfile and out of the page (checked in the build: only KaTeX 0.18 is shipped).
- The image carries the fonts of KaTeX (about 1.2 MB in three formats); a browser fetches the few it needs, and only when a formula is on the page.
- Obsidian draws with MathJax, KaTeX with its own list of commands. All the formulas of the real vault (12,682) were drawn by KaTeX in strict mode without one failure; a command that MathJax knows and KaTeX does not would show its text and its reason, not break the page.
- A formula that contains a pipe inside a table cell needs `\|`, as in Obsidian.

## Alternatives considered

- **`rehype-katex`.** The usual pairing with `remark-math`, but it asks for KaTeX 0.16, so it would bring a second copy of the library (or a forced version), and it turns the output into a tree by parsing HTML, which a note should not get near. The component is thirty lines.
- **MathJax, the engine of Obsidian.** The closest rendering, but the library is several times larger and draws by injecting SVG; KaTeX is faster, smaller, accessible (it writes MathML for screen readers), and covers what the vault uses.
- **Drawing on the server.** A formula would reach the page as markup, the thing D-41 avoids, and the server would need a JavaScript engine.
