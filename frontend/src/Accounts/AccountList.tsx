import { type FormEvent, useState } from 'react';
import { Link } from 'react-router-dom';

import Alert from 'Components/Alert/Alert';
import Button from 'Components/Form/Button';
import SelectField from 'Components/Form/SelectField';
import TextField from 'Components/Form/TextField';
import LoadingIndicator from 'Components/LoadingIndicator';
import StatusLabel from 'Components/Status/StatusLabel';
import tableStyles from 'Components/Table.module.css';
import { kinds } from 'Helpers/Props/kinds';
import { useSession } from 'Session/SessionContext';
import translate from 'Utilities/String/translate';

import {
  type AccountItem,
  type RoleItem,
  useAccounts,
  useDeleteAccount,
  useLinkIdentity,
  useRoles,
  useSetPassword,
  useUnlinkIdentity,
  useUpdateAccount,
} from './accounts';
import styles from './Accounts.module.css';

function PasswordForm({ account, onDone }: Readonly<{ account: AccountItem; onDone: () => void }>) {
  const [password, setPassword] = useState('');
  const save = useSetPassword(account.id);

  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(password, { onSuccess: onDone });
  }

  return (
    <form className={styles.inline} onSubmit={submit}>
      <TextField
        autoComplete="new-password"
        label={translate('NewPasswordFor', { name: account.name })}
        onChange={(event) => setPassword(event.target.value)}
        required
        type="password"
        value={password}
      />
      <Button disabled={save.isPending} type="submit">
        {translate('Save')}
      </Button>
      <Button onClick={onDone} variant="quiet">
        {translate('Cancel')}
      </Button>
      {save.error && <Alert>{save.error.message}</Alert>}
    </form>
  );
}

/** Links a person to who they are at the identity provider of the MCP endpoint, or says that they are and lets that go (ADR 0051). */
function IdentityForm({ account, onDone }: Readonly<{ account: AccountItem; onDone: () => void }>) {
  const [subject, setSubject] = useState('');
  const link = useLinkIdentity(account.id);
  const unlink = useUnlinkIdentity(account.id);

  function submit(event: FormEvent) {
    event.preventDefault();
    link.mutate(subject, { onSuccess: onDone });
  }

  if (account.identity) {
    return (
      <div className={styles.inline}>
        <p>
          {translate(account.identity.current ? 'IdentityLinked' : 'IdentityOtherProvider', {
            subject: account.identity.subject,
          })}
        </p>
        <Button
          disabled={unlink.isPending}
          onClick={() => unlink.mutate(undefined, { onSuccess: onDone })}
          variant="danger"
        >
          {translate('Unlink')}
        </Button>
        <Button onClick={onDone} variant="quiet">
          {translate('Cancel')}
        </Button>
        {unlink.error && <Alert>{unlink.error.message}</Alert>}
      </div>
    );
  }

  return (
    <form className={styles.inline} onSubmit={submit}>
      <p>{translate('IdentityHelp')}</p>
      <TextField
        autoComplete="off"
        label={translate('IdentitySubject')}
        onChange={(event) => setSubject(event.target.value)}
        required
        value={subject}
      />
      <Button disabled={link.isPending} type="submit">
        {translate('Link')}
      </Button>
      <Button onClick={onDone} variant="quiet">
        {translate('Cancel')}
      </Button>
      {link.error && <Alert>{link.error.message}</Alert>}
    </form>
  );
}

interface RowProps {
  account: AccountItem;
  roles: ReadonlyArray<RoleItem>;
  isSelf: boolean;
  /** What the list shows of the last change: its failure, or nothing once a change has worked. */
  onResult: (error: Error | null) => void;
}

function AccountRow({ account, roles, isSelf, onResult }: Readonly<RowProps>) {
  const [editingPassword, setEditingPassword] = useState(false);
  const [editingIdentity, setEditingIdentity] = useState(false);
  const [confirmingDelete, setConfirmingDelete] = useState(false);
  const update = useUpdateAccount(account.id);
  const remove = useDeleteAccount(account.id);
  const outcome = { onSuccess: () => onResult(null), onError: onResult };
  const roleOptions = roles
    .filter((role) => (account.kind === 'User' ? role.forUsers : role.forServices))
    .map((role) => ({ value: role.name, label: role.name }));

  return (
    <>
      <tr>
        <th scope="row" data-label={translate('Name')}>
          {account.name}
        </th>
        <td data-label={translate('Kind')}>{translate(account.kind === 'User' ? 'User' : 'Service')}</td>
        <td data-label={translate('Role')}>
          <SelectField
            aria-label={translate('RoleOf', { name: account.name })}
            disabled={update.isPending}
            label=""
            onChange={(event) => update.mutate({ role: event.target.value, enabled: account.enabled }, outcome)}
            options={roleOptions}
            value={account.role}
          />
        </td>
        <td data-label={translate('State')}>
          <StatusLabel kind={account.enabled ? kinds.SUCCESS : kinds.DANGER}>
            {translate(account.enabled ? 'Enabled' : 'Disabled')}
          </StatusLabel>
        </td>
        <td data-label={translate('Actions')}>
          <div className={styles.actions}>
            <Button
              disabled={update.isPending}
              onClick={() => update.mutate({ role: account.role, enabled: !account.enabled }, outcome)}
              variant="quiet"
            >
              {translate(account.enabled ? 'Disable' : 'Enable')}
            </Button>
            {account.kind === 'User' && !isSelf && (
              <Button onClick={() => setEditingPassword(true)} variant="quiet">
                {translate('SetPassword')}
              </Button>
            )}
            {account.kind === 'User' && (
              <Button
                aria-label={translate('AssistantSignInOf', { name: account.name })}
                onClick={() => setEditingIdentity(true)}
                variant="quiet"
              >
                {translate('AssistantSignIn')}
              </Button>
            )}
            {account.kind === 'Service' && (
              <Link aria-label={translate('KeysOf', { name: account.name })} to={`/accounts/${account.id}/keys`}>
                {translate('Keys')}
              </Link>
            )}
            {!isSelf && (
              <>
                <Button
                  disabled={remove.isPending}
                  onClick={() => (confirmingDelete ? remove.mutate(undefined, outcome) : setConfirmingDelete(true))}
                  variant="danger"
                >
                  {confirmingDelete ? translate('ConfirmDelete', { name: account.name }) : translate('Delete')}
                </Button>
                {confirmingDelete && (
                  <Button onClick={() => setConfirmingDelete(false)} variant="quiet">
                    {translate('Cancel')}
                  </Button>
                )}
              </>
            )}
          </div>
        </td>
      </tr>
      {editingPassword && (
        <tr>
          <td colSpan={5}>
            <PasswordForm account={account} onDone={() => setEditingPassword(false)} />
          </td>
        </tr>
      )}
      {editingIdentity && (
        <tr>
          <td colSpan={5}>
            <IdentityForm account={account} onDone={() => setEditingIdentity(false)} />
          </td>
        </tr>
      )}
    </>
  );
}

export default function AccountList() {
  const { data: accounts, isPending, isError } = useAccounts();
  const { data: roles, isPending: rolesPending, isError: rolesError } = useRoles();
  const session = useSession();
  const [error, setError] = useState<Error | null>(null);

  if (isPending || rolesPending) {
    return <LoadingIndicator />;
  }
  if (isError || rolesError) {
    return <Alert>{translate('AccountsError')}</Alert>;
  }

  return (
    <>
      {error && <Alert>{error.message}</Alert>}
      <table className={tableStyles.table}>
        <thead>
          <tr>
            <th scope="col">{translate('Name')}</th>
            <th scope="col">{translate('Kind')}</th>
            <th scope="col">{translate('Role')}</th>
            <th scope="col">{translate('State')}</th>
            <th scope="col">{translate('Actions')}</th>
          </tr>
        </thead>
        <tbody>
          {accounts.map((account) => (
            <AccountRow
              account={account}
              isSelf={account.id === session.accountId}
              key={account.id}
              onResult={setError}
              roles={roles}
            />
          ))}
        </tbody>
      </table>
    </>
  );
}
