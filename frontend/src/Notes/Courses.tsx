import { NotesReader } from './Notes';
import { COURSES_SCOPE } from './readerScope';

/** The courses: the knowledge vaults (the notes a person wrote to learn), read the way Obsidian shows them, on a screen or on a tablet. */
export default function Courses() {
  return <NotesReader scope={COURSES_SCOPE} />;
}
