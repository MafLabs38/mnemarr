import Alert from 'Components/Alert/Alert';
import Card from 'Components/Card';
import LoadingIndicator from 'Components/LoadingIndicator';
import StatusLabel from 'Components/Status/StatusLabel';
import tableStyles from 'Components/Table.module.css';
import translate from 'Utilities/String/translate';

import { healthLook, useSystemHealth } from './useSystemHealth';

/** What Mnemarr can and cannot do right now, check by check: the reason of whatever is not healthy is said in words. */
export default function Health() {
  const { data, error, isPending } = useSystemHealth();

  return (
    <Card title={translate('Health')}>
      {isPending && <LoadingIndicator />}
      {/* A failed refresh keeps the last good data in the query: show the error, never the stale values under it. */}
      {error && <Alert>{translate('SystemHealthError', { message: error.message })}</Alert>}
      {data && !error && (
        <table className={tableStyles.table}>
          <thead>
            <tr>
              <th scope="col">{translate('Check')}</th>
              <th scope="col">{translate('State')}</th>
              <th scope="col">{translate('Details')}</th>
            </tr>
          </thead>
          <tbody>
            {data.checks.map((check) => {
              const look = healthLook[check.status];
              return (
                <tr key={check.name}>
                  <th data-label={translate('Check')} scope="row">
                    {check.name}
                  </th>
                  <td data-label={translate('State')}>
                    <StatusLabel kind={look.kind}>{translate(look.text)}</StatusLabel>
                  </td>
                  <td data-label={translate('Details')}>{check.description ?? ''}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
    </Card>
  );
}
