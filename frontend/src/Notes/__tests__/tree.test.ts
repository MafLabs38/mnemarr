import type { NoteEntry, NoteSource } from 'Notes/notes';
import { ancestorsOf, buildFolders, countNotes, dateOf, orderedSources } from 'Notes/tree';

const entry = (path: string, title = path): NoteEntry => ({ sourceId: 's', sourceName: 's', path, title, topic: '' });

describe('the tree of notes', () => {
  it('builds the folders of a source, folders by name and notes by title, and counts the notes under a folder', () => {
    const root = buildFolders(
      [
        entry('b/zeta.md', 'Zeta'),
        entry('b/alpha.md', 'Alpha'),
        entry('a/one.md'),
        entry('a/deep/two.md'),
        entry('top.md'),
      ],
      false,
    );

    expect(root.folders.map((folder) => folder.path)).toEqual(['a', 'b']);
    expect(root.folders[1]?.notes.map((note) => note.title)).toEqual(['Alpha', 'Zeta']);
    expect(root.folders[0]?.folders.map((folder) => folder.path)).toEqual(['a/deep']);
    expect(root.notes.map((note) => note.path)).toEqual(['top.md']);
    expect(countNotes(root)).toBe(5);
  });

  it('puts the newest dated notes first where asked (the conversations), and reads the day from the file name', () => {
    const root = buildFolders(
      [entry('m/p/2026-11-01-a.md', 'Old'), entry('m/p/2026-11-26-b.md', 'New'), entry('m/p/2026-11-09-c.md', 'Mid')],
      true,
    );

    expect(root.folders[0]?.folders[0]?.notes.map((note) => note.title)).toEqual(['New', 'Mid', 'Old']);
    expect(dateOf('m/p/2026-11-26-b.md')).toBe('2026-11-26');
    expect(dateOf('m/p/notes.md')).toBeNull();
  });

  it('opens the folders on the way to the note being read', () => {
    expect([...ancestorsOf('s1/machine/project/2026-11-26-a.md')]).toEqual(['s1/machine', 's1/machine/project']);
    expect([...ancestorsOf('s1/top.md')]).toEqual([]);
    expect([...ancestorsOf(null)]).toEqual([]);
  });

  it('orders the sources by kind, the memory first, then by name', () => {
    const source = (id: string, kind: NoteSource['kind']): NoteSource => ({
      id,
      name: id,
      kind,
      mode: 'ReadOnly',
      rights: { canWrite: false, reason: 'source-read-only', role: 'Admin' },
    });

    expect(
      orderedSources([
        source('z', 'Knowledge'),
        source('docs', 'ApplicationDocs'),
        source('a', 'Knowledge'),
        source('mem', 'Memory'),
        source('conv', 'Conversations'),
      ]).map((item) => item.id),
    ).toEqual(['mem', 'conv', 'a', 'z', 'docs']);
  });
});
