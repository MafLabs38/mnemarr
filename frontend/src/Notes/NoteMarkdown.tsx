import { Children, createContext, type ReactNode, useContext } from 'react';
import Markdown, { type Components } from 'react-markdown';
import { Link } from 'react-router-dom';
import remarkGfm from 'remark-gfm';
import remarkMath from 'remark-math';

import { apiUrl } from 'Helpers/Api/apiGet';
import translate from 'Utilities/String/translate';

import { FILE_SCHEME, NOTE_SCHEME, parseFileAddress, parseNoteAddress, UNRESOLVED_SCHEME } from './addresses';
import MathFormula from './MathFormula';
import MermaidDiagram from './MermaidDiagram';
import { filePath, headingSlug, type Note } from './notes';
import styles from './Notes.module.css';
import { useNoteAddress } from './readerScope';
import remarkCallouts from './remarkCallouts';
import remarkLineBreaks from './remarkLineBreaks';
import remarkMathRules from './remarkMathRules';

const MERMAID_CLASS = 'language-mermaid';
const MATH_CLASS = 'language-math';
const ALLOWED = new Set(['http:', 'https:', 'mailto:', NOTE_SCHEME, FILE_SCHEME, UNRESOLVED_SCHEME]);

/** The note being rendered: its links and embeds say where an address leads, and its path is where a relative address starts. */
const NoteContext = createContext<Note | null>(null);

/**
 * What a link or an image may point at. A note is untrusted text (it can quote a web page or a tool's output): only these schemes
 * survive, a relative address is the source's own, and anything else (`javascript:`, `data:`) becomes nothing.
 */
function transformUrl(url: string): string {
  const scheme = /^([a-zA-Z][a-zA-Z0-9+.-]*:)/.exec(url)?.[1]?.toLowerCase();
  return scheme === undefined || ALLOWED.has(scheme) ? url : '';
}

function useNoteBeingRendered(): Note {
  const note = useContext(NoteContext);
  if (note === null) {
    throw new Error('A note is rendered by NoteMarkdown.');
  }
  return note;
}

/** What `remark-math` writes for a formula: `language-math`, with `math-display` for a block (`$$`) and `math-inline` for the others. */
function isMath(className: string | undefined): boolean {
  return className?.split(' ').includes(MATH_CLASS) === true;
}

function NoteCode({ className, children }: Readonly<{ className?: string; children?: ReactNode }>) {
  if (className === MERMAID_CLASS) {
    return <MermaidDiagram source={String(children).replace(/\n$/, '')} />;
  }
  if (isMath(className)) {
    const display = className?.includes('math-display') === true;
    const source = String(children).replace(/\n$/, '');
    // Another formula in the same place starts again undrawn, rather than showing the one before.
    return <MathFormula key={`${display}${source}`} display={display} source={source} />;
  }
  return <code className={className}>{children}</code>;
}

/** A block that is drawn by a component of its own (a diagram, a formula) is not a code block: it has no frame. */
function NotePre({ children }: Readonly<{ children?: ReactNode }>) {
  const code = Children.toArray(children)[0];
  const className =
    typeof code === 'object' && 'props' in code ? (code.props as { className?: string }).className : undefined;
  return className === MERMAID_CLASS || isMath(className) ? <>{children}</> : <pre>{children}</pre>;
}

function NoteAnchor({ href, children }: Readonly<{ href?: string; children?: ReactNode }>) {
  const address = useNoteAddress();
  if (href?.startsWith(NOTE_SCHEME)) {
    const target = parseNoteAddress(href);
    return target ? <Link to={address(target, target.heading)}>{children}</Link> : <span>{children}</span>;
  }
  if (href?.startsWith(UNRESOLVED_SCHEME)) {
    return (
      <span className={styles.unresolved} title={translate('UnresolvedLink')}>
        {children}
      </span>
    );
  }
  if (href && /^(https?:|mailto:)/i.test(href)) {
    return (
      <a href={href} rel="noopener noreferrer nofollow" target="_blank">
        {children}
      </a>
    );
  }
  // What the server did not rewrite (a relative address that leaves the source, a file that is not a note) is text here.
  return <span>{children}</span>;
}

/** The words of an image and the width it asks for: the server writes it in the words, as Obsidian does (`schema.png|700`). */
function imageAsked(alt: string | undefined): { words: string; width: number | undefined } {
  const asked = /^(.*)\|(\d{1,4})$/u.exec(alt ?? '');
  return asked ? { words: asked[1] ?? '', width: Number(asked[2]) } : { words: alt ?? '', width: undefined };
}

function NoteImage({ src, alt }: Readonly<{ src?: string; alt?: string }>) {
  const note = useNoteBeingRendered();
  const path = src?.startsWith(FILE_SCHEME) ? parseFileAddress(note.sourceId, src) : null;
  const { words, width } = imageAsked(alt);
  return path ? (
    // The page never makes it wider than its column (`max-width` in the style of the note).
    <img alt={words} loading="lazy" src={apiUrl(filePath(note.sourceId, path))} width={width} />
  ) : (
    <span className={styles.unresolved}>{translate('ImageNotShown', { name: words })}</span>
  );
}

/** The text of what a heading holds (its words, not its markup), for its id. */
function textOf(children: ReactNode): string {
  return Children.toArray(children)
    .map((child) => {
      if (typeof child === 'string' || typeof child === 'number') {
        return String(child);
      }
      return typeof child === 'object' && 'props' in child
        ? textOf((child.props as { children?: ReactNode }).children)
        : '';
    })
    .join('');
}

/** A heading with an id, so that a link to `[[note#Heading]]` can lead to it. */
function heading(Tag: 'h1' | 'h2' | 'h3' | 'h4' | 'h5' | 'h6') {
  return function NoteHeading({ children }: Readonly<{ children?: ReactNode }>) {
    return <Tag id={headingSlug(textOf(children))}>{children}</Tag>;
  };
}

// Defined once, outside any component: a new function at each render would be a new component type, and the diagrams would be drawn again.
const components: Components = {
  code: NoteCode,
  pre: NotePre,
  a: NoteAnchor,
  img: NoteImage,
  h1: heading('h1'),
  h2: heading('h2'),
  h3: heading('h3'),
  h4: heading('h4'),
  h5: heading('h5'),
  h6: heading('h6'),
};
const remarkPlugins = [remarkGfm, remarkMath, remarkMathRules, remarkCallouts, remarkLineBreaks];

/** The Markdown of a note, rendered without raw HTML, with its wikilinks resolved, its images fetched from its own source, its callouts and its formulas. */
export default function NoteMarkdown({ note }: Readonly<{ note: Note }>) {
  return (
    <NoteContext.Provider value={note}>
      <div className={styles.markdown}>
        <Markdown components={components} remarkPlugins={remarkPlugins} urlTransform={transformUrl}>
          {note.rendered}
        </Markdown>
      </div>
    </NoteContext.Provider>
  );
}
