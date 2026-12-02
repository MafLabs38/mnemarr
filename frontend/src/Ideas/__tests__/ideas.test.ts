import { groupIdeas, historyOf, type IdeaStatus, type IdeaSummary, sinceDay } from '../ideas';

const statuses: IdeaStatus[] = ['idea', 'exploring', 'ready', 'in-progress', 'paused', 'done', 'dropped'];

function idea(slug: string, theme: string, status: IdeaStatus): IdeaSummary {
  return {
    slug,
    title: slug,
    pitch: '',
    theme,
    status,
    next: '',
    created: '2026-12-01',
    updated: '2026-12-01',
    summary: '',
    closed: status === 'done' || status === 'dropped',
  };
}

describe('groupIdeas', () => {
  const ideas = [
    idea('a', 'Mobile', 'paused'),
    idea('b', '', 'idea'),
    idea('c', 'Games', 'ready'),
    idea('d', 'Mobile', 'idea'),
  ];

  it('groups by theme, by name, and puts the ideas with no theme last', () => {
    const groups = groupIdeas(ideas, 'theme', statuses);

    expect(groups.map((group) => group.key)).toEqual(['Games', 'Mobile', '']);
    expect(groups[1]?.ideas.map((item) => item.slug)).toEqual(['a', 'd']);
  });

  it('groups by status in the order of an idea’s life, not alphabetically', () => {
    const groups = groupIdeas(ideas, 'status', statuses);

    expect(groups.map((group) => group.key)).toEqual(['idea', 'ready', 'paused']);
  });
});

describe('sinceDay', () => {
  const now = new Date('2026-12-02T15:00:00Z');

  it.each([
    ['2026-12-02', 'today', 0],
    ['2026-12-01', 'yesterday', 1],
    ['2026-11-20', 'days', 12],
    ['2026-08-02', 'months', 4],
    ['2023-12-02', 'years', 3],
    ['2027-01-01', 'today', 0],
    ['not a date', 'today', 0],
  ])('says how long since %s', (day, unit, count) => {
    expect(sinceDay(day, now)).toEqual({ unit, count });
  });
});

describe('historyOf', () => {
  it('reads the dated lines of the History section and nothing after it', () => {
    const body =
      'Summary\n\n## History\n- 2026-12-02: created (idea)\n- 2026-12-03: idea → exploring\n\n## Later\n- not history';

    expect(historyOf(body)).toEqual(['2026-12-02: created (idea)', '2026-12-03: idea → exploring']);
  });

  it('says nothing when there is no History section', () => {
    expect(historyOf('Just a summary')).toEqual([]);
  });
});
