import type { SourceKind } from 'Sources/sources';

import { kindOrder } from './kinds';
import type { NoteEntry, NoteSource } from './notes';

/** A folder of a source, as the tree draws it: its sub-folders, then its notes. */
export interface Folder {
  name: string;
  /** From the root of the source, without a slash at either end; empty for the root. */
  path: string;
  folders: Folder[];
  notes: NoteEntry[];
}

const DATED = /^(\d{4}-\d{2}-\d{2})-/u;

/** The day a note was written when its file name starts with it (a conversation: `2026-11-26-<id>.md`), or null. */
export function dateOf(path: string): string | null {
  const name = path.split('/').pop() ?? '';
  return DATED.exec(name)?.[1] ?? null;
}

const byName = new Intl.Collator(undefined, { sensitivity: 'base', numeric: true });

/**
 * The notes of one source as folders. Folders come by name; notes by title, except where they are dated (conversations): the newest first, since a
 * machine gathers them day after day and the last ones are the ones a person comes back to.
 */
export function buildFolders(entries: ReadonlyArray<NoteEntry>, newestFirst: boolean): Folder {
  const root: Folder = { name: '', path: '', folders: [], notes: [] };
  const index = new Map<string, Folder>([['', root]]);
  for (const entry of entries) {
    const parts = entry.path.split('/').slice(0, -1);
    let folder = root;
    for (const part of parts) {
      const path = folder.path === '' ? part : `${folder.path}/${part}`;
      let next = index.get(path);
      if (!next) {
        next = { name: part, path, folders: [], notes: [] };
        index.set(path, next);
        folder.folders.push(next);
      }
      folder = next;
    }
    folder.notes.push(entry);
  }
  for (const folder of index.values()) {
    folder.folders.sort((a, b) => byName.compare(a.name, b.name));
    folder.notes.sort((a, b) => {
      const dated = newestFirst && dateOf(a.path) !== null && dateOf(b.path) !== null;
      return dated ? b.path.localeCompare(a.path) : byName.compare(a.title, b.title);
    });
  }
  return root;
}

/** The folders on the way to the note being read (`source/folder/sub-folder`), from the top: they are open when the tree is drawn. */
export function ancestorsOf(selected: string | null): Set<string> {
  const open = new Set<string>();
  const [sourceId, ...parts] = selected?.split('/') ?? [];
  for (let end = 1; sourceId && end < parts.length; end++) {
    open.add(`${sourceId}/${parts.slice(0, end).join('/')}`);
  }
  return open;
}

/** How many notes a folder holds, all its sub-folders included. */
export function countNotes(folder: Folder): number {
  return folder.notes.length + folder.folders.reduce((total, child) => total + countNotes(child), 0);
}

/** The sources in the order of their kind (the memory first), and by name within a kind. */
export function orderedSources(sources: ReadonlyArray<NoteSource>): NoteSource[] {
  const rank = (kind: SourceKind) => kindOrder.indexOf(kind);
  return [...sources].sort((a, b) => rank(a.kind) - rank(b.kind) || byName.compare(a.name, b.name));
}
