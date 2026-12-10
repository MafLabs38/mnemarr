import { Link } from 'react-router-dom';

import { shortActor, useAudit } from 'Accounts/accounts';
import BrandLogo from 'Components/BrandLogo';
import Card from 'Components/Card';
import LoadingIndicator from 'Components/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import StatusLabel from 'Components/Status/StatusLabel';
import tableStyles from 'Components/Table.module.css';
import { useMachines } from 'Machines/machines';
import { permissions } from 'Session/session';
import { usePermissions } from 'Session/SessionContext';
import { useSources } from 'Sources/sources';
import { healthLook, useSystemHealth } from 'System/Status/useSystemHealth';
import { formatDateTime } from 'Utilities/Date/formatDateTime';
import translate from 'Utilities/String/translate';

import styles from './Overview.module.css';

const RECENT_EVENTS = 5;

/**
 * The state of Mnemarr in one sentence, from the health of its checks (docs/SPEC.md, F-HLT-01). While the answer is not there the page says
 * nothing rather than "everything is working": the sentence is never a guess.
 */
function Headline() {
  const { data, isError, isPending } = useSystemHealth();
  if (isPending) {
    return <LoadingIndicator />;
  }
  if (isError || !data) {
    return (
      <output>
        <StatusLabel kind={healthLook.unhealthy.kind}>{translate('Unreachable')}</StatusLabel>
      </output>
    );
  }
  const look = healthLook[data.status];
  const problems = data.checks.filter((check) => check.status !== 'healthy').length;
  return (
    <>
      <output>
        <StatusLabel kind={look.kind}>{translate(look.text)}</StatusLabel>
      </output>
      <p className={styles.headline}>
        {problems === 0 ? translate('OverviewAllWell') : translate('OverviewNeedsAttention', { count: problems })}
      </p>
    </>
  );
}

function Tile({ label, value, hint, to }: Readonly<{ label: string; value: string; hint?: string; to: string }>) {
  return (
    <Link className={styles.tile} to={to}>
      <span className={styles.tileLabel}>{label}</span>
      <span className={styles.tileValue}>{value}</span>
      {hint && <span className={styles.tileHint}>{hint}</span>}
    </Link>
  );
}

/** What the memory holds: the notes of every source, from the list of sources (an operator reads it). */
function NotesTile() {
  const { data } = useSources();
  if (!data) {
    return null;
  }
  const notes = data.reduce((sum, source) => sum + source.notes, 0);
  return (
    <Tile
      hint={translate('OverviewNotesIn', { count: data.length })}
      label={translate('Notes')}
      to="/sources"
      value={notes.toLocaleString('en')}
    />
  );
}

/** The machines that send conversations, and how many answer right now. */
function MachinesTile() {
  const { data } = useMachines();
  if (!data) {
    return null;
  }
  const online = data.filter((machine) => machine.state === 'online').length;
  return (
    <Tile
      hint={translate('OverviewMachinesOnline', { online, total: data.length })}
      label={translate('Machines')}
      to="/machines"
      value={`${online}/${data.length}`}
    />
  );
}

/** The checks that are not healthy, with the sentence each wrote: the one place that says what to do something about. */
function Attention() {
  const { data } = useSystemHealth();
  const problems = data?.checks.filter((check) => check.status !== 'healthy') ?? [];
  if (problems.length === 0) {
    return null;
  }
  return (
    <Card title={translate('OverviewAttention')}>
      <ul className={styles.problems}>
        {problems.map((check) => {
          const look = healthLook[check.status];
          return (
            <li key={check.name}>
              <StatusLabel kind={look.kind}>{check.name}</StatusLabel>
              {check.description && <span className={styles.problemText}>{check.description}</span>}
            </li>
          );
        })}
      </ul>
    </Card>
  );
}

/** The last things that happened, whoever did them: a person, a machine or an agent. */
function Recent() {
  const { data } = useAudit(RECENT_EVENTS);
  if (!data || data.length === 0) {
    return null;
  }
  return (
    <Card title={translate('RecentActivity')}>
      <table className={tableStyles.table}>
        <thead>
          <tr>
            <th scope="col">{translate('When')}</th>
            <th scope="col">{translate('Who')}</th>
            <th scope="col">{translate('Action')}</th>
            <th scope="col">{translate('Target')}</th>
          </tr>
        </thead>
        <tbody>
          {data.map((event) => (
            <tr key={event.id}>
              <td data-label={translate('When')}>{formatDateTime(event.at)}</td>
              <td data-label={translate('Who')} title={event.actor}>
                {shortActor(event.actor)}
              </td>
              <td data-label={translate('Action')}>{event.action}</td>
              <td data-label={translate('Target')}>{event.target}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Card>
  );
}

/** The home page: how Mnemarr is, what it holds, what needs a person. Each part is there only for who may read it. */
export default function Overview() {
  const { can } = usePermissions();
  const canSystem = can(permissions.systemRead);

  return (
    <PageContent title={translate('Overview')}>
      <PageContentBody>
        <PageHeading scope={translate('AppName')} title={translate('Overview')} />
        <Card>
          <div className={styles.hero}>
            <div className={styles.logo}>
              <BrandLogo size={96} />
            </div>
            <div className={styles.text}>
              {canSystem ? <Headline /> : <p className={styles.headline}>{translate('OverviewWelcome')}</p>}
              <p className={styles.intro}>{translate(canSystem ? 'OverviewIntro' : 'OverviewIntroReader')}</p>
            </div>
          </div>
        </Card>
        {(can(permissions.sourcesManage) || can(permissions.conversationsRead)) && (
          <div className={styles.tiles}>
            {can(permissions.sourcesManage) && <NotesTile />}
            {can(permissions.conversationsRead) && <MachinesTile />}
          </div>
        )}
        {canSystem && <Attention />}
        {can(permissions.auditRead) && <Recent />}
      </PageContentBody>
    </PageContent>
  );
}
