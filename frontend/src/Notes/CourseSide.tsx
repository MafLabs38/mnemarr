import { Link } from 'react-router-dom';

import translate from 'Utilities/String/translate';

import Backlinks from './Backlinks';
import { useNote } from './notes';
import styles from './Notes.module.css';
import { outlineOf } from './outline';
import { useNoteAddress } from './readerScope';

/**
 * What Obsidian shows beside a note: its outline (a click leads to the heading), then the notes that link to it. It reads the note the page shows (the same request,
 * answered once) and says nothing until it is there.
 */
export default function CourseSide({
  sourceId,
  path,
  page,
  onNavigate,
}: Readonly<{ sourceId: string; path: string; page: number; onNavigate: () => void }>) {
  const address = useNoteAddress();
  const { data: note } = useNote(sourceId, path, page);
  if (!note) {
    return null;
  }
  const outline = outlineOf(note.markdown).filter((entry) => entry.slug !== '');
  const top = Math.min(...outline.map((entry) => entry.level));
  return (
    <div className={styles.courseSide}>
      {outline.length > 0 && (
        <nav aria-label={translate('OnThisPage')} className={styles.outline}>
          <h2 className={styles.backlinksTitle}>{translate('OnThisPage')}</h2>
          <ul>
            {outline.map((entry, index) => (
              <li key={`${entry.slug}-${index}`} style={{ paddingLeft: `${(entry.level - top) * 12}px` }}>
                <Link onClick={onNavigate} to={address(note, entry.slug)}>
                  {entry.text}
                </Link>
              </li>
            ))}
          </ul>
        </nav>
      )}
      <Backlinks note={note} />
    </div>
  );
}
