import { outlineOf } from 'Notes/outline';

describe('outlineOf', () => {
  it('lists the headings in order with their level and the id the page gives them', () => {
    expect(outlineOf('# Docker\n\nIntro\n\n## Les images\n\ntext\n\n### Les couches\n\n## Le réseau')).toEqual([
      { level: 1, text: 'Docker', slug: 'docker' },
      { level: 2, text: 'Les images', slug: 'les-images' },
      { level: 3, text: 'Les couches', slug: 'les-couches' },
      { level: 2, text: 'Le réseau', slug: 'le-réseau' },
    ]);
  });

  it('skips what is in a code fence, whichever way it is fenced, and what is not a heading', () => {
    const markdown = [
      '# Real',
      '```bash',
      '# a comment of a script',
      '```',
      '~~~',
      '## also code',
      '~~~',
      '#nospace',
      '####### too deep',
      '    # indented code',
      '## After',
    ].join('\n');

    expect(outlineOf(markdown).map((entry) => entry.text)).toEqual(['Real', 'After']);
  });

  it('is not closed by a fence of the other kind', () => {
    expect(outlineOf('```\n~~~\n# still code\n```\n# Out').map((entry) => entry.text)).toEqual(['Out']);
  });

  it('shows what the page shows: no closing hashes, the words of a link, the alias of a wikilink', () => {
    const markdown =
      '## Title ##\n## See [the docs](https://x.example/a) now\n## Back to [[Other note|the other]]\n## Plain [[Name]]';

    expect(outlineOf(markdown).map((entry) => entry.text)).toEqual([
      'Title',
      'See the docs now',
      'Back to the other',
      'Plain Name',
    ]);
  });

  it('keeps a hash that belongs to the words', () => {
    expect(outlineOf('## C# basics\n## Issue #12').map((entry) => entry.text)).toEqual(['C# basics', 'Issue #12']);
  });

  it('stops listing after a sensible number of headings', () => {
    const many = Array.from({ length: 500 }, (_, index) => `## Part ${index}`).join('\n');

    expect(outlineOf(many)).toHaveLength(120);
  });
});
