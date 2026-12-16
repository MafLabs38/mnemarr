import { screen, waitFor } from '@testing-library/react';

import { renderWithProviders } from '__tests__/render';
import NoteMarkdown from 'Notes/NoteMarkdown';
import type { Note } from 'Notes/notes';

function noteWith(rendered: string): Note {
  return {
    sourceId: '11111111-1111-4111-8111-111111111111',
    sourceName: 'cours',
    path: 'algebra/determinant.md',
    title: 'Determinant',
    markdown: rendered,
    rendered,
    tags: [],
    links: [],
    backlinks: [],
    backlinksTotal: 0,
    raw: rendered,
    version: 'v1',
    writable: false,
    sourceKind: 'Knowledge',
    sourceMode: 'ReadOnly',
    rights: { canWrite: false, reason: 'source-read-only', role: 'Admin' },
    cut: false,
    page: 0,
    pages: 1,
  };
}

function show(...lines: string[]) {
  return renderWithProviders(<NoteMarkdown note={noteWith(lines.join('\n'))} />);
}

describe('the formulas of a note', () => {
  it('draws an inline formula and a block formula, as Obsidian does', async () => {
    const { container } = show(
      String.raw`The determinant is $\det\begin{pmatrix}a & b\\ c & d\end{pmatrix} = ad - bc$ here.`,
      '',
      '$$',
      String.raw`A\mathbf{x} = \lambda \mathbf{x}`,
      '$$',
    );

    await waitFor(() => expect(container.querySelectorAll('.katex')).toHaveLength(2));
    expect(container.querySelectorAll('.katex-display')).toHaveLength(1);
    expect(container.querySelector('annotation')?.textContent).toContain(String.raw`\det`);
    // The block is not a code block: no frame around it.
    expect(container.querySelector('pre')).toBeNull();
  });

  it('draws a block that follows a line of text without a blank line, and a double-dollar formula inside a sentence', async () => {
    const { container } = show('We expand:', '$$D(u,v) = ad - bc.$$', 'Then $$x^2$$ inside a sentence.');

    await waitFor(() => expect(container.querySelectorAll('.katex')).toHaveLength(2));
    expect(screen.getByText(/We expand/u)).toBeInTheDocument();
    // Both are blocks, as in Obsidian: `$$` is a display formula wherever it is written.
    expect(container.querySelectorAll('.katex-display')).toHaveLength(2);
  });

  it('draws a formula inside a table cell and inside a callout', async () => {
    const { container } = show(
      '| Space | Dimension |',
      '| --- | --- |',
      String.raw`| $\mathbb{K}^n$ | $n$ |`,
      '',
      '> [!note] Definition',
      String.raw`> A map $f : E \to F$ is linear.`,
    );

    await waitFor(() => expect(container.querySelectorAll('td .katex')).toHaveLength(2));
    expect(container.querySelectorAll('.katex')).toHaveLength(3);
  });

  it('leaves a dollar sign that is not a formula as text, by the rule of Obsidian', async () => {
    const { container } = show('It costs $5 and then $10. Run echo $HOME and $PATH, and use $x$ here.');

    await waitFor(() => expect(container.querySelectorAll('.katex')).toHaveLength(1));
    expect(container).toHaveTextContent('It costs $5 and then $10. Run echo $HOME and $PATH, and use');
    expect(container.querySelector('annotation')?.textContent).toBe('x');
  });

  it('refuses a formula that starts with a space or is followed by a digit, and a span that holds other Markdown keeps it', async () => {
    const { container } = show(
      'A $ x$ b and $y$5 here.',
      '',
      'It costs $5 for **Pro** or `code` and $10 later, with $z$ after.',
    );

    await waitFor(() => expect(container.querySelectorAll('.katex')).toHaveLength(1));
    expect(container.querySelector('annotation')?.textContent).toBe('z');
    expect(container).toHaveTextContent('A $ x$ b and $y$5 here.');
    expect(container.querySelector('strong')).toHaveTextContent('Pro');
    expect(container.querySelector('p:last-of-type code')).toHaveTextContent('code');
    expect(container).toHaveTextContent('It costs $5 for Pro or code and $10 later, with');
  });

  it('shows as written a formula whose macros expand without end', async () => {
    const { container } = show(String.raw`$\def\a{\a\a}\a$ and $y$`);

    expect(await screen.findByTitle(/expansions/iu)).toBeInTheDocument();
    await waitFor(() => expect(container.querySelectorAll('.katex')).toHaveLength(1));
  });

  it('does not show the formula that was in a place while another one is drawn there', async () => {
    const { container, rerender } = show('First $a$ here.');
    await waitFor(() => expect(container.querySelectorAll('.katex')).toHaveLength(1));

    rerender(<NoteMarkdown note={noteWith('First $b$ here.')} />);

    expect(container.querySelectorAll('.katex')).toHaveLength(0);
    await waitFor(() => expect(container.querySelector('annotation')?.textContent).toBe('b'));
  });

  it('leaves a dollar sign in code as it is', () => {
    const { container } = show('Use `$x$` here.', '', '```bash', 'echo $HOME and $PATH', '```');

    expect(container.querySelectorAll('.katex')).toHaveLength(0);
    expect(container.querySelectorAll('code')).toHaveLength(2);
  });

  it('shows the text of a formula that cannot be drawn, with the reason, and keeps drawing the others', async () => {
    const { container } = show(String.raw`Broken $\notacommand{x}$ and fine $y$.`);

    const broken = await screen.findByTitle(/notacommand/u);
    expect(broken).toHaveTextContent(String.raw`$\notacommand{x}$`);
    await waitFor(() => expect(container.querySelectorAll('.katex')).toHaveLength(1));
  });

  it('never makes a link or loads anything from a formula (KaTeX is not trusted)', async () => {
    const { container } = show(
      String.raw`$\href{javascript:alert(1)}{click}$ $\url{https://example.org}$ $\includegraphics{https://example.org/a.png}$`,
    );

    // With `trust` off KaTeX does not fail: it writes the command as red text, with no link and no image.
    await waitFor(() => expect(container.querySelectorAll('.katex')).toHaveLength(3));
    expect(container.querySelector('a')).toBeNull();
    expect(container.querySelector('img')).toBeNull();
    expect(container.querySelector('[href]')).toBeNull();
  });

  it('does not draw a formula longer than the limit', async () => {
    show(`$${'x+'.repeat(6000)}y$`);

    expect(await screen.findByTitle(/longer than/u)).toBeInTheDocument();
  });
});
