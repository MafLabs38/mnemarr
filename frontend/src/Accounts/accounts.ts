import { useMutation, useQueryClient } from '@tanstack/react-query';

import { apiSend } from 'Helpers/Api/apiGet';
import { isApiPath, useApiQuery } from 'Helpers/Hooks/useApiQuery';

/** Who a person is at the identity provider of the MCP endpoint (ADR 0051): the subject of the tokens an assistant of claude.ai presents. */
export interface AccountIdentity {
  issuer: string;
  subject: string;
  linkedAt: string;
  /** False when the link was made at another identity provider than the one that is configured now: it opens nothing. */
  current: boolean;
}

export interface AccountItem {
  id: string;
  name: string;
  kind: 'User' | 'Service';
  role: string;
  enabled: boolean;
  createdAt: string;
  /** Null when no identity is linked to the account. */
  identity?: AccountIdentity | null;
}

export interface RoleItem {
  name: string;
  description: string;
  permissions: string[];
  forUsers: boolean;
  forServices: boolean;
}

export interface ApiKeyItem {
  id: string;
  name: string;
  prefix: string;
  sources: string[] | null;
  createdAt: string;
  expiresAt: string | null;
  lastUsedAt: string | null;
  revokedAt: string | null;
}

/** A key that has just been created: the secret is in this answer and nowhere else, ever. */
export interface CreatedApiKey {
  key: ApiKeyItem;
  secret: string;
}

export interface AuditItem {
  id: number;
  at: string;
  actor: string;
  action: string;
  target: string;
  detail: string;
}

/** What a change to an account makes stale: the list, the account itself, its keys, and the activity that records the change. */
const isAccountsQuery = (query: { queryKey: readonly unknown[] }) => isApiPath(query, '/accounts', '/audit');

export function useAccounts() {
  return useApiQuery<AccountItem[]>('/accounts');
}

export function useAccount(id: string) {
  return useApiQuery<AccountItem>(`/accounts/${id}`);
}

export function useApiKeys(accountId: string) {
  return useApiQuery<ApiKeyItem[]>(`/accounts/${accountId}/keys`);
}

/**
 * Who did it, for a person to read: an agent acts through a job whose identifier is a long GUID, so it is cut to its first eight characters here
 * (the whole actor stays in the title of the cell).
 */
export function shortActor(actor: string): string {
  return actor.replace(/\(via job:([0-9a-f]{8})[0-9a-f-]*\)/i, '(job $1)');
}

export function useAudit(limit: number) {
  return useApiQuery<AuditItem[]>(`/audit?limit=${limit}`);
}

export function useRoles() {
  return useApiQuery<RoleItem[]>('/roles', { staleTime: Infinity });
}

/**
 * The role a new account starts with: the one that can do the least, the first of the list on a tie. The server owns the list of roles;
 * a default that could not be read from it would have to be kept in step with it.
 */
export function leastPrivilegedRole(roles: ReadonlyArray<RoleItem>): string | undefined {
  return roles.reduce<RoleItem | undefined>(
    (least, role) => (!least || role.permissions.length < least.permissions.length ? role : least),
    undefined,
  )?.name;
}

export interface NewAccount {
  name: string;
  kind: AccountItem['kind'];
  role: string;
  /** A person has a password; a service has keys. */
  password?: string;
}

/** Writes go through here, next to the reads and the keys they refresh: a component keeps its form and nothing of the API. */
export function useCreateAccount() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (account: NewAccount) => apiSend('POST', '/accounts', account),
    gcTime: 0,
    onSuccess: () => client.invalidateQueries({ predicate: isAccountsQuery }),
  });
}

export function useUpdateAccount(id: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (change: { role: string; enabled: boolean }) => apiSend('PUT', `/accounts/${id}`, change),
    onSuccess: () => client.invalidateQueries({ predicate: isAccountsQuery }),
  });
}

export function useDeleteAccount(id: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend('DELETE', `/accounts/${id}`),
    onSuccess: () => client.invalidateQueries({ predicate: isAccountsQuery }),
  });
}

/** An administrator sets the password of a person. */
export function useSetPassword(id: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (password: string) => apiSend('PUT', `/accounts/${id}/password`, { password }),
    gcTime: 0,
    onSuccess: () => client.invalidateQueries({ predicate: isAccountsQuery }),
  });
}

/** A person changes their own password, with the current one. */
export function useChangeOwnPassword() {
  return useMutation({
    mutationFn: (passwords: { currentPassword: string; newPassword: string }) =>
      apiSend('PUT', '/auth/password', passwords),
    gcTime: 0,
  });
}

export function useCreateApiKey(accountId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (key: { name: string; expiresAt?: string }) =>
      apiSend<CreatedApiKey>('POST', `/accounts/${accountId}/keys`, key),
    // The secret is in the answer and nowhere else: the mutation does not keep it once the page lets go.
    gcTime: 0,
    onSuccess: () => client.invalidateQueries({ predicate: isAccountsQuery }),
  });
}

export function useRevokeApiKey(accountId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (keyId: string) => apiSend('DELETE', `/accounts/${accountId}/keys/${keyId}`),
    onSuccess: () => client.invalidateQueries({ predicate: isAccountsQuery }),
  });
}

/** An administrator links a person to the subject of the tokens of the identity provider of the MCP endpoint. */
export function useLinkIdentity(id: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (subject: string) => apiSend('PUT', `/accounts/${id}/identity`, { subject }),
    gcTime: 0,
    onSuccess: () => client.invalidateQueries({ predicate: isAccountsQuery }),
  });
}

export function useUnlinkIdentity(id: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend('DELETE', `/accounts/${id}/identity`),
    onSuccess: () => client.invalidateQueries({ predicate: isAccountsQuery }),
  });
}
