import { type FormEvent, useState } from 'react';
import { Link } from 'react-router-dom';

import Alert from 'Components/Alert/Alert';
import Button from 'Components/Form/Button';
import TextField from 'Components/Form/TextField';
import LoadingIndicator from 'Components/LoadingIndicator';
import { icons } from 'Helpers/Props/icons';
import { permissions } from 'Session/session';
import { usePermissions } from 'Session/SessionContext';
import translate from 'Utilities/String/translate';

import { useSearch, useSemanticSearchState } from './notes';
import styles from './Notes.module.css';
import { useNoteAddress } from './readerScope';

const matchLabels = { keywords: 'MatchKeywords', meaning: 'MatchMeaning', both: 'MatchBoth' } as const;

/** What the person should know about the search by meaning: that it works, that it is catching up, or why it does not. */
function MeaningState() {
  const { data } = useSemanticSearchState();
  if (!data || data.state === 'off' || data.state === 'starting') {
    return null;
  }
  if (data.state === 'failed') {
    return <Alert>{translate('MeaningFailed', { reason: data.reason ?? '' })}</Alert>;
  }
  return (
    <>
      {data.computed < data.passages && (
        <p className={styles.meaningState}>
          {translate('MeaningCatchingUp', { computed: data.computed, passages: data.passages })}
        </p>
      )}
      {data.server?.inUse && (
        <p className={styles.meaningState}>{translate('MeaningServer', { device: data.device })}</p>
      )}
      {data.server?.problem && (
        <p className={styles.meaningState}>{translate('MeaningServerProblem', { problem: data.server.problem })}</p>
      )}
      {!data.server && data.device !== 'cpu' && (
        <p className={styles.meaningState}>{translate('MeaningDevice', { device: data.device })}</p>
      )}
    </>
  );
}

function Results({ query, only }: Readonly<{ query: string; only: ReadonlySet<string> | null }>) {
  const { data: found, isFetching, isError } = useSearch(query);
  const { can } = usePermissions();
  const address = useNoteAddress();
  const hits = only ? found?.filter((hit) => only.has(hit.sourceId)) : found;

  if (isFetching) {
    return <LoadingIndicator />;
  }
  if (isError) {
    return <Alert>{translate('SearchError')}</Alert>;
  }
  if (!hits || hits.length === 0) {
    return <p>{translate('NoResults')}</p>;
  }
  return (
    <ul className={styles.results}>
      {hits.map((hit) => (
        <li key={`${hit.sourceId}/${hit.path}/${hit.heading}/${hit.snippet}`}>
          <div className={styles.hitTitle}>
            {can(permissions.notesRead) ? <Link to={address(hit)}>{hit.title}</Link> : hit.title}
          </div>
          <div className={styles.hitWhere}>
            {hit.sourceName} · {hit.path}
            {hit.heading && ` · ${hit.heading}`}
          </div>
          <p className={styles.snippet}>{hit.snippet}</p>
          <p className={styles.hitMatch}>{translate(matchLabels[hit.match])}</p>
        </li>
      ))}
    </ul>
  );
}

/** The search over the notes the person may read (`only` keeps to some sources, in a reader of one kind), by words and by meaning, each hit leading to its note. */
export default function SearchPanel({ only = null }: Readonly<{ only?: ReadonlySet<string> | null }>) {
  const [text, setText] = useState('');
  const [asked, setAsked] = useState('');

  function submit(event: FormEvent) {
    event.preventDefault();
    setAsked(text.trim());
  }

  return (
    <>
      <form className={styles.search} onSubmit={submit}>
        <TextField label={translate('SearchTheNotes')} onChange={(event) => setText(event.target.value)} value={text} />
        <Button type="submit">{translate('Search')}</Button>
      </form>
      <details className={styles.why}>
        <summary>
          <icons.INFO aria-hidden="true" size={14} /> {translate('SearchHowTitle')}
        </summary>
        <p>{translate('SearchHowText')}</p>
        <p>{translate('SearchHowExample')}</p>
      </details>
      <MeaningState />
      {asked && <Results only={only} query={asked} />}
    </>
  );
}
