import { Link } from 'react-router-dom';

import translate from 'Utilities/String/translate';

import type { Note } from './notes';
import styles from './Notes.module.css';
import { useNoteAddress } from './readerScope';

/** The notes that link to this one. */
export default function Backlinks({ note }: Readonly<{ note: Note }>) {
  const address = useNoteAddress();
  return (
    <section aria-label={translate('Backlinks')} className={styles.backlinks}>
      <h2 className={styles.backlinksTitle}>{translate('Backlinks')}</h2>
      {note.backlinks.length === 0 ? (
        <p className={styles.hint}>{translate('NoBacklinks')}</p>
      ) : (
        <ul>
          {note.backlinks.map((backlink) => (
            <li key={`${backlink.sourceId}/${backlink.path}`}>
              <Link to={address(backlink)}>{backlink.title}</Link>
              <span className={styles.hint}>
                {' '}
                · {backlink.sourceName} · {backlink.path}
              </span>
            </li>
          ))}
        </ul>
      )}
      {note.backlinksTotal > note.backlinks.length && (
        <p className={styles.hint}>
          {translate('BacklinksCut', { shown: note.backlinks.length, total: note.backlinksTotal })}
        </p>
      )}
    </section>
  );
}
