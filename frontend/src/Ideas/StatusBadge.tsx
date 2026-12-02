import translate from 'Utilities/String/translate';

import { type IdeaStatus, statusEmoji } from './ideas';
import styles from './Ideas.module.css';

const statusClasses: Record<IdeaStatus, string> = {
  idea: 'statusIdea',
  exploring: 'statusExploring',
  ready: 'statusReady',
  'in-progress': 'statusInProgress',
  paused: 'statusPaused',
  done: 'statusDone',
  dropped: 'statusDropped',
};

/** Where an idea is in its life: the emoji and the word, so that colour and picture are never the only message. */
export default function StatusBadge({ status }: Readonly<{ status: IdeaStatus }>) {
  return (
    <span className={[styles.badge, styles[statusClasses[status]]].filter(Boolean).join(' ')}>
      <span aria-hidden="true">{statusEmoji[status]}</span>
      {translate(`IdeaStatus_${status}`)}
    </span>
  );
}
