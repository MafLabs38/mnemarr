import { useEffect, useMemo, useState } from 'react';
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router-dom';

import Alert from 'Components/Alert/Alert';
import TextField from 'Components/Form/TextField';
import LoadingIndicator from 'Components/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { icons } from 'Helpers/Props/icons';
import { permissions } from 'Session/session';
import { usePermissions } from 'Session/SessionContext';
import translate from 'Utilities/String/translate';

import NewNote from './NewNote';
import { PushNotice } from './NoteActions';
import { noteAddress, type NoteEntry, outcomeOf, useNoteTree } from './notes';
import styles from './Notes.module.css';
import NoteTree from './NoteTree';
import NoteView from './NoteView';
import { NOTES_SCOPE, type ReaderScope, ReaderScopeProvider } from './readerScope';
import SearchPanel from './SearchPanel';

/** The note read last on this browser, to come back to it, if it is still one the person may read: never an address of anything else. */
function lastNote(entries: ReadonlyArray<NoteEntry>, scope: ReaderScope): string | null {
  let saved: string | null;
  try {
    saved = localStorage.getItem(scope.lastKey);
  } catch {
    return null;
  }
  if (!saved?.startsWith(`${scope.base}?`)) {
    return null;
  }
  const params = new URLSearchParams(saved.slice(scope.base.length + 1));
  const found = entries.find((entry) => entry.sourceId === params.get('source') && entry.path === params.get('path'));
  return found ? noteAddress(found, null, scope.base) : null;
}

/**
 * The notes reader (D-37): every note a person may read as one tree at the side, the way a file explorer shows them (the categories, then their
 * folders), and the note they chose next to it. The note is in the address, so that it can be linked to and the back button works; the page opens again on
 * the note read last. The same page is the courses' reader (`scope`): only the sources of one kind, and the way Obsidian lays a note out.
 */
export function NotesReader({ scope }: Readonly<{ scope: ReaderScope }>) {
  const { can } = usePermissions();
  const course = scope.kind !== null;
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const source = params.get('source');
  const path = params.get('path');
  const outcome = outcomeOf(useLocation().state);
  const [filter, setFilter] = useState('');
  // The files are open for the note they were opened on: choosing another note shuts them again, with no state to put back.
  const [filesOpenFor, setFilesOpenFor] = useState<string | null>(null);
  const filesOpen = filesOpenFor === `${source}/${path}`;
  const tree = useNoteTree();
  // A reader of one kind keeps to its sources: what it lists, what it searches and where a note may be made.
  const sources = useMemo(
    () => (tree.data?.sources ?? []).filter((source) => scope.kind === null || source.kind === scope.kind),
    [tree.data, scope.kind],
  );
  const sourceIds = useMemo(() => new Set(sources.map((source) => source.id)), [sources]);
  // The page alone (the menu, a bookmark) opens on the note read last; not after something was done here (a note removed), which says so on the page.
  const bare = source === null && path === null && outcome === null;

  useEffect(() => {
    if (source && path) {
      try {
        localStorage.setItem(scope.lastKey, noteAddress({ sourceId: source, path }, null, scope.base));
      } catch {
        // A browser that keeps nothing just opens on the tree.
      }
    }
  }, [scope, source, path]);

  useEffect(() => {
    const last = bare && tree.data ? lastNote(tree.data.notes, scope) : null;
    if (last) {
      navigate(last, { replace: true });
    }
  }, [bare, navigate, scope, tree.data]);

  const words = filter.trim().toLowerCase();
  const entries = (tree.data?.notes ?? []).filter(
    (entry) =>
      (scope.kind === null || sourceIds.has(entry.sourceId)) &&
      (words === '' || `${entry.title} ${entry.path}`.toLowerCase().includes(words)),
  );
  const title = translate(course ? 'Courses' : 'Notes');
  const noVault = course && tree.data !== undefined && sources.length === 0;

  return (
    <ReaderScopeProvider value={scope}>
      <PageContent title={title}>
        <PageContentBody>
          <PageHeading scope={title} title={title} />
          {noVault && (
            <p className={styles.hint}>
              {translate('NoCourseVault')}{' '}
              {can(permissions.sourcesManage) && <Link to="/sources">{translate('NoCourseVaultAdd')}</Link>}
            </p>
          )}
          {course && !noVault && (
            <button
              aria-controls="course-files"
              aria-expanded={filesOpen}
              className={styles.filesToggle}
              onClick={() => setFilesOpenFor(filesOpen ? null : `${source}/${path}`)}
              type="button"
            >
              <icons.FOLDER aria-hidden="true" size={16} /> {translate(filesOpen ? 'HideFiles' : 'ShowFiles')}
            </button>
          )}
          {!noVault && (
            <div className={`${styles.layout} ${course ? styles.courseLayout : ''}`}>
              <div className={`${styles.side} ${filesOpen ? styles.sideOpen : ''}`} id="course-files">
                <div className={styles.sideTools}>
                  <TextField
                    label={translate('FilterNotes')}
                    onChange={(event) => setFilter(event.target.value)}
                    value={filter}
                  />
                  {can(permissions.notesWrite) && tree.data && <NewNote sources={sources} />}
                </div>
                {tree.isPending && <LoadingIndicator />}
                {tree.isError && <Alert>{translate('NotesError')}</Alert>}
                {tree.data && (
                  <NoteTree
                    entries={entries}
                    filtering={words !== ''}
                    selected={source && path ? `${source}/${path}` : null}
                    sources={sources}
                  />
                )}
                {tree.data && !course && tree.data.total > tree.data.notes.length && (
                  <p className={styles.hint}>
                    {translate('TreeCut', { shown: tree.data.notes.length, total: tree.data.total })}
                  </p>
                )}
              </div>
              <div className={styles.main}>
                {can(permissions.search) && (
                  <section aria-label={translate('Search')} className={styles.searchBar}>
                    <SearchPanel only={course ? sourceIds : null} />
                  </section>
                )}
                <PushNotice git={outcome?.git} />
                {outcome?.notesNotRewritten ? (
                  <p className={styles.hint}>{translate('LinksLeftElsewhere', { count: outcome.notesNotRewritten })}</p>
                ) : null}
                {source && path ? (
                  <NoteView key={`${source}/${path}`} path={path} sourceId={source} />
                ) : (
                  <p className={styles.hint}>{translate('SelectANote')}</p>
                )}
              </div>
            </div>
          )}
        </PageContentBody>
      </PageContent>
    </ReaderScopeProvider>
  );
}

export default function Notes() {
  return <NotesReader scope={NOTES_SCOPE} />;
}
