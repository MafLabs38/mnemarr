import { useMutation, useQueryClient } from '@tanstack/react-query';

import { apiSend } from 'Helpers/Api/apiGet';
import { isApiPath, useApiQuery } from 'Helpers/Hooks/useApiQuery';

/** The life of an idea, in the order it is lived (ADR 0052): the words are the server's, written in the cards. */
export type IdeaStatus = 'idea' | 'exploring' | 'ready' | 'in-progress' | 'paused' | 'done' | 'dropped';

export interface IdeaSummary {
  slug: string;
  title: string;
  pitch: string;
  theme: string;
  status: IdeaStatus;
  next: string;
  created: string;
  updated: string;
  /** The start of the summary: what the tooltip of the list shows. */
  summary: string;
  /** Done or dropped: out of the incubator, and still there. */
  closed: boolean;
}

export interface IdeaList {
  /** False when no ideas vault is declared. */
  vault: boolean;
  ideas: IdeaSummary[];
  themes: string[];
  statuses: IdeaStatus[];
  canWrite: boolean;
}

export interface Idea {
  sourceId: string;
  slug: string;
  title: string;
  pitch: string;
  theme: string;
  status: IdeaStatus;
  next: string;
  created: string;
  updated: string;
  links: string[];
  summary: string;
  body: string;
  /** The version of the card: sent back with a change, so that a card changed since is refused. */
  version: string;
  /** Paths in the ideas vault, the card first: opened in the notes reader. */
  files: string[];
  canWrite: boolean;
}

export interface NewIdea {
  title: string;
  pitch?: string;
  theme?: string;
}

export interface IdeaChange {
  version: string;
  title?: string;
  pitch?: string;
  theme?: string;
  status?: IdeaStatus;
  next?: string;
  summary?: string;
  links?: string[];
}

/** The emoji that says where an idea is in its life, next to its name. */
export const statusEmoji: Record<IdeaStatus, string> = {
  idea: '💡',
  exploring: '🔍',
  ready: '🚀',
  'in-progress': '🛠️',
  paused: '⏸️',
  done: '✅',
  dropped: '🗑️',
};

const isIdeasQuery = (query: { queryKey: readonly unknown[] }) => isApiPath(query, '/ideas', '/notes', '/search');

export function useIdeas(includeClosed: boolean) {
  return useApiQuery<IdeaList>(includeClosed ? '/ideas?includeClosed=true' : '/ideas');
}

export function useIdea(slug: string) {
  return useApiQuery<Idea>(`/ideas/${encodeURIComponent(slug)}`);
}

export function useCreateIdea() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (idea: NewIdea) => apiSend<Idea>('POST', '/ideas', idea),
    onSuccess: () => client.invalidateQueries({ predicate: isIdeasQuery }),
  });
}

export function useChangeIdea(slug: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (change: IdeaChange) => apiSend<Idea>('PATCH', `/ideas/${encodeURIComponent(slug)}`, change),
    onSuccess: () => client.invalidateQueries({ predicate: isIdeasQuery }),
  });
}

export function useDeleteIdea(slug: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend('DELETE', `/ideas/${encodeURIComponent(slug)}`),
    onSuccess: () => client.invalidateQueries({ predicate: isIdeasQuery }),
  });
}

export type Grouping = 'theme' | 'status';

/** The ideas in groups, in the order the page shows them: themes by name, the ones without a theme last; statuses in the order of their life. */
export function groupIdeas(
  ideas: ReadonlyArray<IdeaSummary>,
  by: Grouping,
  statuses: ReadonlyArray<IdeaStatus>,
): Array<{ key: string; ideas: IdeaSummary[] }> {
  const groups = new Map<string, IdeaSummary[]>();
  for (const idea of ideas) {
    const key = by === 'theme' ? idea.theme : idea.status;
    groups.set(key, [...(groups.get(key) ?? []), idea]);
  }
  const keys = [...groups.keys()];
  if (by === 'status') {
    keys.sort((a, b) => statuses.indexOf(a as IdeaStatus) - statuses.indexOf(b as IdeaStatus));
  } else {
    // The ideas with no theme come last.
    keys.sort((a, b) => Number(a === '') - Number(b === '') || a.localeCompare(b));
  }
  return keys.map((key) => ({ key, ideas: groups.get(key) ?? [] }));
}

const DAY = 24 * 60 * 60 * 1000;

/** How long since a day: "today", "yesterday", "5 days ago", "3 months ago", read against `now`. */
export function sinceDay(
  day: string,
  now: Date,
): { unit: 'today' | 'yesterday' | 'days' | 'months' | 'years'; count: number } {
  const days = Math.max(
    0,
    Math.floor((Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate()) - Date.parse(day)) / DAY),
  );
  if (Number.isNaN(days) || days === 0) {
    return { unit: 'today', count: 0 };
  }
  if (days === 1) {
    return { unit: 'yesterday', count: 1 };
  }
  if (days < 60) {
    return { unit: 'days', count: days };
  }
  return days < 730
    ? { unit: 'months', count: Math.floor(days / 30) }
    : { unit: 'years', count: Math.floor(days / 365) };
}

/** The dated lines of the History section of a card, oldest first, as written. */
export function historyOf(body: string): string[] {
  const lines = body.split('\n');
  const start = lines.findIndex((line) => /^##\s+history\s*$/i.test(line.trim()));
  if (start < 0) {
    return [];
  }
  const rest = lines.slice(start + 1);
  const end = rest.findIndex((line) => line.startsWith('#'));
  return (end < 0 ? rest : rest.slice(0, end)).map((line) => line.replace(/^\s*[-*]\s*/, '').trim()).filter(Boolean);
}
