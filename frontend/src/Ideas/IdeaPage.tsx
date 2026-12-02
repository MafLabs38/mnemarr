import { type FormEvent, useId, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';

import Alert from 'Components/Alert/Alert';
import Card from 'Components/Card';
import Button from 'Components/Form/Button';
import TextField from 'Components/Form/TextField';
import LoadingIndicator from 'Components/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import translate from 'Utilities/String/translate';

import {
  historyOf,
  type Idea,
  type IdeaChange,
  type IdeaStatus,
  useChangeIdea,
  useDeleteIdea,
  useIdea,
  useIdeas,
} from './ideas';
import styles from './Ideas.module.css';
import StatusBadge from './StatusBadge';

const CONFLICT = /changed since/i;

function noteLink(idea: Idea, path: string): string {
  return `/notes?source=${encodeURIComponent(idea.sourceId)}&path=${encodeURIComponent(path)}`;
}

/** What the form needs of a save: it is the page's, not the form's, because the form is drawn again when the card is read again after a save. */
interface SaveState {
  save: (change: IdeaChange) => void;
  pending: boolean;
  error: Error | null;
}

function CardForm({ idea, themes, saving }: Readonly<{ idea: Idea; themes: string[]; saving: SaveState }>) {
  const [title, setTitle] = useState(idea.title);
  const [pitch, setPitch] = useState(idea.pitch);
  const [theme, setTheme] = useState(idea.theme);
  const [next, setNext] = useState(idea.next);
  const [summary, setSummary] = useState(idea.summary);
  const [links, setLinks] = useState(idea.links.join('\n'));
  const listId = useId();

  function submit(event: FormEvent) {
    event.preventDefault();
    saving.save({
      version: idea.version,
      title,
      pitch,
      theme,
      next,
      summary,
      links: links
        .split('\n')
        .map((line) => line.trim())
        .filter(Boolean),
    });
  }

  return (
    <form className={styles.form} onSubmit={submit}>
      {saving.error && (
        <Alert>{CONFLICT.test(saving.error.message) ? translate('IdeaChangedSince') : saving.error.message}</Alert>
      )}
      <TextField
        label={translate('IdeaTitle')}
        maxLength={200}
        onChange={(e) => setTitle(e.target.value)}
        required
        value={title}
      />
      <TextField
        label={translate('IdeaPitch')}
        maxLength={400}
        onChange={(e) => setPitch(e.target.value)}
        value={pitch}
      />
      <TextField
        label={translate('IdeaTheme')}
        list={listId}
        maxLength={80}
        onChange={(e) => setTheme(e.target.value)}
        value={theme}
      />
      <datalist id={listId}>
        {themes.map((known) => (
          <option key={known} value={known} />
        ))}
      </datalist>
      <TextField label={translate('IdeaNext')} maxLength={400} onChange={(e) => setNext(e.target.value)} value={next} />
      <label className={styles.area}>
        <span>{translate('IdeaSummary')}</span>
        <textarea onChange={(e) => setSummary(e.target.value)} rows={6} value={summary} />
        <small>{translate('IdeaSummaryHelp')}</small>
      </label>
      <label className={styles.area}>
        <span>{translate('IdeaLinks')}</span>
        <textarea onChange={(e) => setLinks(e.target.value)} rows={3} value={links} />
        <small>{translate('IdeaLinksHelp')}</small>
      </label>
      <div className={styles.actions}>
        <Button disabled={saving.pending || title.trim() === ''} type="submit">
          {translate('Save')}
        </Button>
      </div>
    </form>
  );
}

function Danger({ idea }: Readonly<{ idea: Idea }>) {
  const navigate = useNavigate();
  const remove = useDeleteIdea(idea.slug);
  const [sure, setSure] = useState(false);
  return (
    <div className={styles.danger}>
      {remove.error && <Alert>{remove.error.message}</Alert>}
      <p className={styles.hint}>{translate('IdeaDeleteHint')}</p>
      {sure ? (
        <Button onClick={() => remove.mutate(undefined, { onSuccess: () => navigate('/incubator') })} variant="danger">
          {translate('IdeaDeleteConfirm')}
        </Button>
      ) : (
        <Button onClick={() => setSure(true)} variant="quiet">
          {translate('IdeaDelete')}
        </Button>
      )}
    </div>
  );
}

/** One idea: its card, where it is in its life and the buttons that move it, its history and its files. */
export default function IdeaPage() {
  const { slug = '' } = useParams();
  const { data: idea, isPending, error, refetch } = useIdea(slug);
  const { data: list } = useIdeas(true);
  const move = useChangeIdea(slug);
  // The save is kept here, not in the form: the card is read again after a save and the form is drawn again with the new version, which would take its notice with it.
  const save = useChangeIdea(slug);

  let body;
  if (isPending) {
    body = <LoadingIndicator />;
  } else if (error) {
    body = <Alert>{error.message}</Alert>;
  } else {
    const history = historyOf(idea.body);
    const statuses = list?.statuses ?? [];
    body = (
      <>
        <div className={styles.ideaHead}>
          <StatusBadge status={idea.status} />
          {idea.theme && <span className={styles.theme}>{idea.theme}</span>}
        </div>
        {idea.pitch && <p className={styles.lead}>{idea.pitch}</p>}
        {idea.canWrite && (
          <div className={styles.moves}>
            {move.error && (
              <Alert>{CONFLICT.test(move.error.message) ? translate('IdeaChangedSince') : move.error.message}</Alert>
            )}
            {statuses
              .filter((status: IdeaStatus) => status !== idea.status)
              .map((status: IdeaStatus) => (
                <Button
                  disabled={move.isPending}
                  key={status}
                  onClick={() => move.mutate({ version: idea.version, status })}
                  variant="quiet"
                >
                  {translate('IdeaMoveTo', { status: translate(`IdeaStatus_${status}`) })}
                </Button>
              ))}
          </div>
        )}
        {save.isSuccess && <output>{translate('IdeaSaved')}</output>}
        <Card title={translate('IdeaCard')}>
          {idea.canWrite ? (
            <CardForm
              idea={idea}
              key={idea.version}
              saving={{ save: (change) => save.mutate(change), pending: save.isPending, error: save.error }}
              themes={list?.themes ?? []}
            />
          ) : (
            <div>
              <p>{idea.summary}</p>
              {idea.next && (
                <p>
                  <strong>{translate('IdeaNext')}:</strong> {idea.next}
                </p>
              )}
            </div>
          )}
        </Card>
        <Card title={translate('IdeaFiles')}>
          <p className={styles.hint}>{translate('IdeaFilesHelp')}</p>
          <ul className={styles.files}>
            {idea.files.map((path) => (
              <li key={path}>
                <Link to={noteLink(idea, path)}>{path.slice(idea.slug.length + 1)}</Link>
              </li>
            ))}
          </ul>
        </Card>
        {history.length > 0 && (
          <Card title={translate('IdeaHistory')}>
            <ul className={styles.history}>
              {history.map((line, index) => (
                // The same dated line can be there twice (a move and its undo on one day): the position is what tells them apart.
                <li key={`${index}-${line}`}>{line}</li>
              ))}
            </ul>
          </Card>
        )}
        {idea.canWrite && <Danger idea={idea} />}
      </>
    );
  }

  return (
    <PageContent title={idea?.title ?? translate('Incubator')}>
      <PageContentBody>
        <PageHeading scope={translate('Incubator')} title={idea?.title ?? translate('Incubator')} />
        <p>
          <Link to="/incubator">{translate('IdeaBack')}</Link>
          {error && (
            <>
              {' '}
              <Button
                onClick={() => {
                  refetch().catch(() => undefined);
                }}
                variant="quiet"
              >
                {translate('IdeaReload')}
              </Button>
            </>
          )}
        </p>
        {body}
      </PageContentBody>
    </PageContent>
  );
}
