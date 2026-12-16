/**
 * Draws a formula (the `$...$` and `$$...$$` of a note) with KaTeX.
 *
 * A note is untrusted text, so a formula gets KaTeX's strict settings: `trust` stays off (no `\href`, `\url`, `\includegraphics`, no
 * `\htmlStyle`), the size of what a formula may draw and the number of macro expansions are bounded, and what cannot be drawn throws,
 * so that the reader shows the text of the formula instead. KaTeX builds the formula with DOM nodes, not by parsing HTML. The library
 * and its fonts are large, so they are only fetched when a note holds a formula.
 */

/** The longest formula drawn: a note can be hostile, and a real formula is far shorter. */
export const MAX_FORMULA_CHARS = 10_000;

/** The widest a rule or a space may be, in em. */
const MAX_SIZE = 50;

/** The most macro expansions of a formula. */
const MAX_EXPAND = 1000;

type Katex = (typeof import('katex'))['default'];

let loaded: Promise<Katex> | undefined;

function loadKatex(): Promise<Katex> {
  loaded ??= Promise.all([import('katex'), import('katex/dist/katex.min.css')]).then(([katex]) => katex.default);
  // A failed load (a network error) is tried again by the next formula.
  loaded.catch(() => (loaded = undefined));
  return loaded;
}

/** Draws `source` into `target`, in display mode (a block of its own) or inline. Rejects with the reason when it cannot be drawn. */
export async function drawFormula(target: HTMLElement, source: string, display: boolean): Promise<void> {
  if (source.length > MAX_FORMULA_CHARS) {
    throw new Error(`The formula is longer than ${MAX_FORMULA_CHARS} characters.`);
  }
  const katex = await loadKatex();
  katex.render(source, target, {
    displayMode: display,
    throwOnError: true,
    trust: false,
    strict: 'ignore',
    maxSize: MAX_SIZE,
    maxExpand: MAX_EXPAND,
  });
}
