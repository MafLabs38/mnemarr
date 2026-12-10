import Alert from 'Components/Alert/Alert';
import LoadingIndicator from 'Components/LoadingIndicator';
import tableStyles from 'Components/Table.module.css';
import { formatDateTime } from 'Utilities/Date/formatDateTime';
import translate from 'Utilities/String/translate';

import { shortActor, useAudit } from './accounts';

const AUDIT_LIMIT = 20;

/** The last things that were done to accounts and keys, and the sign-ins: who, when, to what. */
export default function Activity({ limit = AUDIT_LIMIT }: Readonly<{ limit?: number }>) {
  const { data, isPending, isError } = useAudit(limit);

  if (isPending) {
    return <LoadingIndicator />;
  }
  if (isError) {
    return <Alert>{translate('AccountsError')}</Alert>;
  }
  return (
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
  );
}
