import { useEffect, useState } from 'react';
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom';

import Alert from 'Components/Alert/Alert';
import TextField from 'Components/Form/TextField';
import LoadingIndicator from 'Components/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { permissions } from 'Session/session';
import { usePermissions } from 'Session/SessionContext';
import translate from 'Utilities/String/translate';

import NewNote from './NewNote';
import { PushNotice } from './NoteActions';
import { noteAddress, type NoteEntry, outcomeOf, useNoteTree } from './notes';
import styles from './Notes.module.css';
import NoteTree from './NoteTree';
import NoteView from './NoteView';
import SearchPanel from './SearchPanel';

const LAST_NOTE = 'mnemarr.notes.last';

/** The note read last on this browser, to come back to it, if it is still one the person may read: never an address of anything else. */
function lastNote(entries: ReadonlyArray<NoteEntry>): string | null {
  let saved: string | null;
  try {
    saved = localStorage.getItem(LAST_NOTE);
  } catch {
    return null;
  }
  if (!saved?.startsWith('/notes?')) {
    return null;
  }
  const params = new URLSearchParams(saved.slice('/notes?'.length));
  const found = entries.find((entry) => entry.sourceId === params.get('source') && entry.path === params.get('path'));
  return found ? noteAddress(found) : null;
}

/**
 * The notes reader (D-37): every note a person may read as one tree at the side, the way a file explorer shows them (the categories, then their
 * folders), and the note they chose next to it. The note is in the address, so that it can be linked to and the back button works; the page opens again on
 * the note read last.
 */
export default function Notes() {
  const { can } = usePermissions();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const source = params.get('source');
  const path = params.get('path');
  const outcome = outcomeOf(useLocation().state);
  const [filter, setFilter] = useState('');
  const tree = useNoteTree();
  // The page alone (the menu, a bookmark) opens on the note read last; not after something was done here (a note removed), which says so on the page.
  const bare = source === null && path === null && outcome === null;

  useEffect(() => {
    if (source && path) {
      try {
        localStorage.setItem(LAST_NOTE, noteAddress({ sourceId: source, path }));
      } catch {
        // A browser that keeps nothing just opens on the tree.
      }
    }
  }, [source, path]);

  useEffect(() => {
    const last = bare && tree.data ? lastNote(tree.data.notes) : null;
    if (last) {
      navigate(last, { replace: true });
    }
  }, [bare, navigate, tree.data]);

  const words = filter.trim().toLowerCase();
  const entries = (tree.data?.notes ?? []).filter(
    (entry) => words === '' || `${entry.title} ${entry.path}`.toLowerCase().includes(words),
  );

  return (
    <PageContent title={translate('Notes')}>
      <PageContentBody>
        <PageHeading scope={translate('Notes')} title={translate('Notes')} />
        <div className={styles.layout}>
          <div className={styles.side}>
            <div className={styles.sideTools}>
              <TextField
                label={translate('FilterNotes')}
                onChange={(event) => setFilter(event.target.value)}
                value={filter}
              />
              {can(permissions.notesWrite) && tree.data && <NewNote sources={tree.data.sources} />}
            </div>
            {tree.isPending && <LoadingIndicator />}
            {tree.isError && <Alert>{translate('NotesError')}</Alert>}
            {tree.data && (
              <NoteTree
                entries={entries}
                filtering={words !== ''}
                selected={source && path ? `${source}/${path}` : null}
                sources={tree.data.sources}
              />
            )}
            {tree.data && tree.data.total > tree.data.notes.length && (
              <p className={styles.hint}>
                {translate('TreeCut', { shown: tree.data.notes.length, total: tree.data.total })}
              </p>
            )}
          </div>
          <div className={styles.main}>
            {can(permissions.search) && (
              <section aria-label={translate('Search')} className={styles.searchBar}>
                <SearchPanel />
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
      </PageContentBody>
    </PageContent>
  );
}
