import { type CSSProperties, useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';

import { icons } from 'Helpers/Props/icons';
import translate from 'Utilities/String/translate';

import { RightsChip } from './KindBadge';
import { kindLook } from './kinds';
import { type NoteEntry, type NoteSource } from './notes';
import styles from './Notes.module.css';
import { useNoteAddress } from './readerScope';
import { ancestorsOf, buildFolders, countNotes, dateOf, type Folder, orderedSources } from './tree';

const OPENED = 'mnemarr.notes.opened';
const CLOSED = 'mnemarr.notes.closed';

/** What the person opened or closed by hand, kept on this browser so that the tree looks the same next time. */
function remembered(key: string): ReadonlySet<string> {
  try {
    const saved: unknown = JSON.parse(localStorage.getItem(key) ?? '[]');
    return new Set(Array.isArray(saved) ? saved.filter((item): item is string => typeof item === 'string') : []);
  } catch {
    return new Set();
  }
}

function remember(key: string, set: ReadonlySet<string>) {
  try {
    localStorage.setItem(key, JSON.stringify([...set]));
  } catch {
    // A browser that keeps nothing opens the tree as it opens by default.
  }
}

/** What was closed by hand, minus the way to the note being read: that way is always open when a note is opened. */
function withoutWayTo(closed: ReadonlySet<string>, selected: string | null): ReadonlySet<string> {
  if (!selected) {
    return closed;
  }
  const kept = new Set([...closed].filter((key) => !selected.startsWith(`${key}/`)));
  return kept.size === closed.size ? closed : kept;
}

/** What every branch needs: which folders are open, how to open or close one, and the note being read. */
interface Branches {
  sourceId: string;
  /** The conversations: the first level is the machines, open from the start. */
  machines: boolean;
  selected: string | null;
  isOpen: (key: string, byDefault: boolean) => boolean;
  toggle: (key: string, open: boolean) => void;
}

/** The indentation of a level, and where its guide runs. */
const depthStyle = (depth: number) => ({ '--depth': depth }) as CSSProperties;

function NoteLeaf({ note, depth, selected }: Readonly<{ note: NoteEntry; depth: number; selected: string | null }>) {
  const date = dateOf(note.path);
  const address = useNoteAddress();
  return (
    <li>
      <Link
        aria-current={selected === `${note.sourceId}/${note.path}` ? 'page' : undefined}
        className={`${styles.row} ${styles.leaf}`}
        style={depthStyle(depth)}
        title={note.title}
        to={address(note)}
      >
        <icons.NOTE aria-hidden="true" className={styles.rowIcon} size={14} />
        <span className={styles.rowLabel}>{note.title}</span>{' '}
        {date && <span className={styles.rowMeta}>{date.slice(5)}</span>}
      </Link>
    </li>
  );
}

/** The sub-folders, then the notes, of a folder, one level further in. */
function Children({ folder, depth, branches }: Readonly<{ folder: Folder; depth: number; branches: Branches }>) {
  return (
    <ul className={styles.group} style={depthStyle(depth)}>
      {folder.folders.map((child) => (
        <FolderBranch branches={branches} depth={depth} folder={child} key={child.path} />
      ))}
      {folder.notes.map((note) => (
        <NoteLeaf depth={depth} key={note.path} note={note} selected={branches.selected} />
      ))}
    </ul>
  );
}

function FolderBranch({ folder, depth, branches }: Readonly<{ folder: Folder; depth: number; branches: Branches }>) {
  const key = `${branches.sourceId}/${folder.path}`;
  const machine = branches.machines && depth === 0;
  const open = branches.isOpen(key, machine);
  const Icon = machine ? icons.MACHINE : icons.FOLDER;
  return (
    <li>
      <button
        aria-expanded={open}
        className={styles.row}
        onClick={() => branches.toggle(key, open)}
        style={depthStyle(depth)}
        title={folder.name}
        type="button"
      >
        <icons.OPEN_FOLDER aria-hidden="true" className={open ? styles.chevronOpen : styles.chevron} size={14} />
        <Icon aria-hidden="true" className={styles.rowIcon} size={14} />
        <span className={styles.rowLabel}>{folder.name}</span>{' '}
        <span className={styles.rowMeta}>{countNotes(folder)}</span>
      </button>
      {open && <Children branches={branches} depth={depth + 1} folder={folder} />}
    </li>
  );
}

/** One category: a header in the colour of its kind, which stays at the top while its notes scroll, and its notes under it. */
function SourceBranch({
  source,
  entries,
  branches,
}: Readonly<{
  source: NoteSource;
  entries: ReadonlyArray<NoteEntry>;
  branches: Omit<Branches, 'sourceId' | 'machines'>;
}>) {
  const look = kindLook[source.kind];
  const Icon = look.icon;
  const machines = source.kind === 'Conversations';
  const open = branches.isOpen(source.id, true);
  return (
    <li aria-label={source.name} className={`${styles.category} ${styles[look.className] ?? ''}`}>
      <button
        aria-expanded={open}
        className={styles.categoryHeader}
        onClick={() => branches.toggle(source.id, open)}
        title={translate(look.purpose)}
        type="button"
      >
        <icons.OPEN_FOLDER aria-hidden="true" className={open ? styles.chevronOpen : styles.chevron} size={14} />
        <Icon aria-hidden="true" className={styles.categoryIcon} size={16} />
        <span className={styles.categoryTitle}>{translate(look.title)}</span>{' '}
        <span className={styles.rowMeta}>{entries.length}</span>
      </button>
      {open && (
        <>
          <p className={styles.categoryWhere}>
            {source.name} <RightsChip rights={source.rights} />
          </p>
          {entries.length === 0 ? (
            <p className={`${styles.hint} ${styles.empty}`}>{translate('EmptySource')}</p>
          ) : (
            <Children
              branches={{ ...branches, sourceId: source.id, machines }}
              depth={0}
              folder={buildFolders(entries, machines)}
            />
          )}
        </>
      )}
    </li>
  );
}

/**
 * The notes as one tree, the way a file explorer shows them: every category at once, each under a header in the colour of its kind, then its folders,
 * one level further in each time, with a faint guide. The machines of the conversations are open from the start, the way to the note being read is
 * always open, and what the person opens or closes is kept for next time. While a filter is typed, the tree keeps only what matches, open.
 */
export default function NoteTree({
  entries,
  sources,
  selected,
  filtering = false,
}: Readonly<{
  entries: ReadonlyArray<NoteEntry>;
  sources: ReadonlyArray<NoteSource>;
  selected: string | null;
  filtering?: boolean;
}>) {
  const [opened, setOpened] = useState(() => remembered(OPENED));
  const [closed, setClosed] = useState(() => withoutWayTo(remembered(CLOSED), selected));
  const nav = useRef<HTMLElement>(null);
  const ancestors = ancestorsOf(selected);

  // The way to a note that is opened (from the tree, a link, the search) opens again, even where it was closed by hand.
  const [seen, setSeen] = useState(selected);
  if (seen !== selected) {
    setSeen(selected);
    setClosed(withoutWayTo(closed, selected));
  }

  // The note being read is brought into view in the tree, wherever the tree was scrolled.
  useEffect(() => {
    nav.current?.querySelector('[aria-current="page"]')?.scrollIntoView?.({ block: 'nearest' });
  }, [selected]);

  const shown = orderedSources(sources).filter(
    (source) => !filtering || entries.some((entry) => entry.sourceId === source.id),
  );
  if (shown.length === 0) {
    return <p>{translate('NoNotes')}</p>;
  }

  const branches = {
    selected,
    isOpen: (key: string, byDefault: boolean) => {
      if (filtering) {
        return true;
      }
      if (closed.has(key)) {
        return false;
      }
      return opened.has(key) || byDefault || ancestors.has(key) || (selected?.startsWith(`${key}/`) ?? false);
    },
    toggle: (key: string, open: boolean) => {
      const without = (set: ReadonlySet<string>) => new Set([...set].filter((item) => item !== key));
      const nextOpened = open ? without(opened) : new Set([...opened, key]);
      const nextClosed = open ? new Set([...closed, key]) : without(closed);
      setOpened(nextOpened);
      setClosed(nextClosed);
      remember(OPENED, nextOpened);
      remember(CLOSED, nextClosed);
    },
  };

  return (
    <nav aria-label={translate('Notes')} className={styles.tree} ref={nav}>
      <ul className={styles.roots}>
        {shown.map((source) => (
          <SourceBranch
            branches={branches}
            entries={entries.filter((entry) => entry.sourceId === source.id)}
            key={source.id}
            source={source}
          />
        ))}
      </ul>
    </nav>
  );
}
