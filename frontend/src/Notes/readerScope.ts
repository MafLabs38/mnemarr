import { createContext, useContext } from 'react';

import type { SourceKind } from 'Sources/sources';

import { noteAddress, type NoteRef } from './notes';

/**
 * Which reader a page is: the notes of everything a person may read, or one kind of source read as a library (the courses). The reader is the same
 * component; the scope is what it keeps to (`kind`) and where its addresses lead (`base`), so that a link inside a course stays in the courses.
 */
export interface ReaderScope {
  base: '/notes' | '/courses';
  /** The kind of source this reader keeps to; null for all of them. */
  kind: SourceKind | null;
  /** Where the page remembers the note read last, on this browser. */
  lastKey: string;
}

export const NOTES_SCOPE: ReaderScope = { base: '/notes', kind: null, lastKey: 'mnemarr.notes.last' };
export const COURSES_SCOPE: ReaderScope = { base: '/courses', kind: 'Knowledge', lastKey: 'mnemarr.courses.last' };

const ReaderScopeContext = createContext<ReaderScope>(NOTES_SCOPE);

export const ReaderScopeProvider = ReaderScopeContext.Provider;

export function useReaderScope(): ReaderScope {
  return useContext(ReaderScopeContext);
}

/** The address of a note in the reader the page is in. */
export function useNoteAddress(): (note: Pick<NoteRef, 'sourceId' | 'path'>, heading?: string | null) => string {
  const { base } = useReaderScope();
  return (note, heading) => noteAddress(note, heading, base);
}
