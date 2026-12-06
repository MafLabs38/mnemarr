import { headingSlug } from './notes';

/** One heading of a note: its level (1 to 6), its words and the id the page gives it, so that a link can lead to it. */
export interface OutlineEntry {
  level: number;
  text: string;
  slug: string;
}

/** A note that holds more headings than this is not a course page: the rest is not listed. */
const MAX_ENTRIES = 120;

/** Markdown that a heading can hold and that the page does not show as written: a link keeps its words, a wikilink its alias or its name. */
function words(heading: string): string {
  return heading
    .replaceAll(/\[\[[^\]|]{0,200}\|([^\]]{0,200})\]\]/gu, '$1')
    .replaceAll(/\[\[([^\]]{0,200})\]\]/gu, '$1')
    .replaceAll(/\[([^\]]{0,200})\]\([^)]{0,500}\)/gu, '$1')
    .trim();
}

/** The closing hashes of a heading (`## Title ##`) are not part of it. */
function withoutClosingHashes(text: string): string {
  let end = text.length;
  while (end > 0 && text[end - 1] === '#') {
    end--;
  }
  return end > 0 && end < text.length && text[end - 1] === ' ' ? text.slice(0, end).trimEnd() : text;
}

/** The fence a line opens or closes: the character that fences code, or null when the line is not a fence. */
function fenceOf(line: string): string | null {
  const text = line.trimStart();
  const mark = text.charAt(0);
  return line.length - text.length <= 3 && (mark === '`' || mark === '~') && text.startsWith(mark.repeat(3))
    ? mark
    : null;
}

/** A heading line (`#` to `######`, then a space and its words): its level and its words, or null. */
function headingOf(line: string): { level: number; text: string } | null {
  const text = line.trimStart();
  let level = 0;
  while (text[level] === '#') {
    level++;
  }
  return line.length - text.length <= 3 && level >= 1 && level <= 6 && text[level] === ' '
    ? { level, text: words(withoutClosingHashes(text.slice(level + 1).trim())) }
    : null;
}

/** The fence that is open after a line: the one a fence line opens, the same line closes it, anything else changes nothing. */
function fenceAfter(line: string, fence: string | null): string | null {
  const mark = fenceOf(line);
  if (mark === null) {
    return fence;
  }
  // A fence is closed by the same character that opened it.
  return fence === null || fence !== mark ? (fence ?? mark) : null;
}

/**
 * The headings of a note, as Obsidian's outline shows them: in order, with their level. A line in a code fence is not a heading. The id is the one the page
 * draws (`headingSlug`), so a heading that the page names differently from this list is the one thing to keep in step (see the test).
 */
export function outlineOf(markdown: string): OutlineEntry[] {
  const entries: OutlineEntry[] = [];
  let fence: string | null = null;
  for (const line of markdown.split('\n')) {
    const after = fenceAfter(line, fence);
    const heading = after === null && fenceOf(line) === null ? headingOf(line) : null;
    fence = after;
    if (heading) {
      entries.push({ ...heading, slug: headingSlug(heading.text) });
    }
    if (entries.length >= MAX_ENTRIES) {
      break;
    }
  }
  return entries;
}
