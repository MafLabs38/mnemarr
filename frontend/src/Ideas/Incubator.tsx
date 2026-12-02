import { type FormEvent, useId, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';

import Alert from 'Components/Alert/Alert';
import Button from 'Components/Form/Button';
import SelectField from 'Components/Form/SelectField';
import TextField from 'Components/Form/TextField';
import LoadingIndicator from 'Components/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { permissions } from 'Session/session';
import { usePermissions } from 'Session/SessionContext';
import translate from 'Utilities/String/translate';

import {
  groupIdeas,
  type Grouping,
  type IdeaList,
  type IdeaStatus,
  type IdeaSummary,
  sinceDay,
  useCreateIdea,
  useIdeas,
} from './ideas';
import styles from './Ideas.module.css';
import StatusBadge from './StatusBadge';

/** How long ago an idea last changed, in words. */
export function updatedWords(day: string, now = new Date()): string {
  const since = sinceDay(day, now);
  switch (since.unit) {
    case 'today':
      return translate('IdeaToday');
    case 'yesterday':
      return translate('IdeaYesterday');
    case 'days':
      return translate('IdeaDaysAgo', { count: since.count });
    case 'months':
      return translate('IdeaMonthsAgo', { count: since.count });
    default:
      return translate('IdeaYearsAgo', { count: since.count });
  }
}

/** `showTheme` is false when the ideas are grouped by theme: the heading already says it. */
function IdeaLine({ idea, showTheme }: Readonly<{ idea: IdeaSummary; showTheme: boolean }>) {
  const [open, setOpen] = useState(false);
  const summaryId = useId();
  return (
    <li className={`${styles.line} ${idea.closed ? styles.closed : ''}`}>
      <div className={styles.lineMain}>
        <Link className={styles.lineTitle} to={`/incubator/${idea.slug}`}>
          {idea.title}
        </Link>
        <StatusBadge status={idea.status} />
        {showTheme && idea.theme && <span className={styles.theme}>{idea.theme}</span>}
        <span className={styles.when}>{translate('IdeaUpdated', { when: updatedWords(idea.updated) })}</span>
        <button
          aria-controls={summaryId}
          aria-expanded={open}
          aria-label={translate('IdeaSummaryOf', { title: idea.title })}
          className={styles.unfold}
          onClick={() => setOpen((value) => !value)}
          type="button"
        >
          {open ? '−' : '+'}
        </button>
      </div>
      {idea.pitch && <p className={styles.pitch}>{idea.pitch}</p>}
      <div className={`${styles.summary} ${open ? styles.summaryOpen : ''}`} id={summaryId} role="note">
        {idea.summary || translate('IdeaNoSummary')}
        {idea.next && (
          <p className={styles.nextStep}>
            <strong>{translate('IdeaNext')}:</strong> {idea.next}
          </p>
        )}
      </div>
    </li>
  );
}

function NewIdeaForm({ themes, onDone }: Readonly<{ themes: string[]; onDone: () => void }>) {
  const navigate = useNavigate();
  const create = useCreateIdea();
  const [title, setTitle] = useState('');
  const [pitch, setPitch] = useState('');
  const [theme, setTheme] = useState('');
  const listId = useId();

  function submit(event: FormEvent) {
    event.preventDefault();
    create.mutate(
      { title, pitch: pitch || undefined, theme: theme || undefined },
      {
        onSuccess: (idea) => {
          onDone();
          navigate(`/incubator/${idea.slug}`);
        },
      },
    );
  }

  return (
    <form className={styles.form} onSubmit={submit}>
      {create.error && <Alert>{create.error.message}</Alert>}
      <TextField
        label={translate('IdeaTitle')}
        maxLength={200}
        onChange={(event) => setTitle(event.target.value)}
        required
        value={title}
      />
      <TextField
        label={translate('IdeaPitch')}
        maxLength={400}
        onChange={(event) => setPitch(event.target.value)}
        value={pitch}
      />
      <TextField
        label={translate('IdeaTheme')}
        list={listId}
        maxLength={80}
        onChange={(event) => setTheme(event.target.value)}
        value={theme}
      />
      <datalist id={listId}>
        {themes.map((known) => (
          <option key={known} value={known} />
        ))}
      </datalist>
      <div className={styles.actions}>
        <Button disabled={create.isPending || title.trim() === ''} type="submit">
          {translate('NewIdea')}
        </Button>
        <Button onClick={onDone} variant="quiet">
          {translate('Cancel')}
        </Button>
      </div>
    </form>
  );
}

interface ToolbarState {
  by: Grouping;
  setBy: (by: Grouping) => void;
  showClosed: boolean;
  setShowClosed: (show: boolean) => void;
}

/** The toolbar and the groups of a vault that exists. */
function IdeaGroups({ data, state }: Readonly<{ data: IdeaList; state: ToolbarState }>) {
  const [adding, setAdding] = useState(false);
  const { by, setBy, showClosed, setShowClosed } = state;
  const groups = groupIdeas(data.ideas, by, data.statuses);
  return (
    <>
      <div className={styles.toolbar}>
        <SelectField
          label={translate('IdeaGroupBy')}
          onChange={(event) => setBy(event.target.value as Grouping)}
          options={[
            { value: 'theme', label: translate('IdeaByTheme') },
            { value: 'status', label: translate('IdeaByStatus') },
          ]}
          value={by}
        />
        <label className={styles.check}>
          <input checked={showClosed} onChange={(event) => setShowClosed(event.target.checked)} type="checkbox" />
          {translate('IdeaShowClosed')}
        </label>
        {data.canWrite && !adding && <Button onClick={() => setAdding(true)}>{translate('NewIdea')}</Button>}
      </div>
      {!data.canWrite && <p className={styles.hint}>{translate('IdeaReadOnly')}</p>}
      {adding && <NewIdeaForm onDone={() => setAdding(false)} themes={data.themes} />}
      {groups.length === 0 && <p className={styles.empty}>{translate('IncubatorEmpty')}</p>}
      {groups.map((group) => (
        <section className={styles.group} key={group.key}>
          <h2 className={styles.groupTitle}>
            {by === 'status' ? <StatusBadge status={group.key as IdeaStatus} /> : group.key || translate('IdeaNoTheme')}
            <span className={styles.count}>{group.ideas.length}</span>
          </h2>
          <ul className={styles.lines}>
            {group.ideas.map((idea) => (
              <IdeaLine idea={idea} key={idea.slug} showTheme={by === 'status'} />
            ))}
          </ul>
        </section>
      ))}
    </>
  );
}

/** Every idea at a glance (ADR 0052): grouped by theme or by status, the summary one hover or one tap away, and the ones that are done or dropped folded out of the way. */
export default function Incubator() {
  const { can } = usePermissions();
  const [by, setBy] = useState<Grouping>('theme');
  const [showClosed, setShowClosed] = useState(false);
  const { data, isPending, error } = useIdeas(showClosed);

  let body;
  if (isPending) {
    body = <LoadingIndicator />;
  } else if (error) {
    body = <Alert>{error.message}</Alert>;
  } else if (data.vault) {
    body = <IdeaGroups data={data} state={{ by, setBy, showClosed, setShowClosed }} />;
  } else {
    body = (
      <div className={styles.empty}>
        <p>{translate('IncubatorNoVault')}</p>
        <p className={styles.hint}>
          {translate('IncubatorNoVaultHint')}{' '}
          {can(permissions.sourcesManage) && <Link to="/sources">{translate('IncubatorNoVaultAdmin')}</Link>}
        </p>
      </div>
    );
  }

  return (
    <PageContent title={translate('Incubator')}>
      <PageContentBody>
        <PageHeading scope={translate('Notes')} title={translate('Incubator')} />
        <p className={styles.lead}>{translate('IncubatorLead')}</p>
        {body}
      </PageContentBody>
    </PageContent>
  );
}
