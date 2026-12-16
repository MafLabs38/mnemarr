import { type MarkdownNode } from './markdownTree';

/** A node of the tree with where it was written: `remark-math` gives a formula its place in the text. */
interface PlacedNode extends MarkdownNode {
  position?: { start: { offset?: number }; end: { offset?: number } };
}

const WHITESPACE_AT_START = /^\s/u;
const WHITESPACE_AT_END = /\s$/u;
const DIGIT = /^\d/u;

/**
 * Obsidian's rule for `$...$`: the opening `$` is not followed by a space, the closing one is not preceded by a space and not followed by
 * a digit. That is what keeps `$5 and $10`, or `echo $HOME and $PATH` in a conversation, from becoming a formula. `$$...$$` has no such rule.
 */
function isFormula(source: string, node: PlacedNode): boolean {
  const start = node.position?.start.offset;
  const end = node.position?.end.offset;
  if (start === undefined || end === undefined) {
    return true;
  }
  const written = source.slice(start, end);
  if (written.startsWith('$$')) {
    return true;
  }
  const inside = written.slice(1, -1);
  return (
    !WHITESPACE_AT_START.test(inside) && !WHITESPACE_AT_END.test(inside) && !DIGIT.test(source.slice(end, end + 1))
  );
}

/**
 * Gives back to the text what `remark-math` took for a formula but Obsidian would not: the `$...$` that break its rule become the words
 * they were written as. And a `$$...$$` written inside a paragraph (on one line, right after a sentence) is a block in Obsidian, as it is
 * when it has lines of its own: it is marked as one. Run it after `remark-math`.
 */
export default function remarkMathRules() {
  return (tree: PlacedNode, file: { value?: unknown }) => {
    const source = typeof file.value === 'string' ? file.value : '';
    visit(tree, source);
  };
}

function visit(node: PlacedNode, source: string) {
  node.children?.forEach((child: PlacedNode, index) => {
    if (child.type === 'inlineMath') {
      const start = child.position?.start.offset ?? 0;
      const end = child.position?.end.offset ?? 0;
      if (isFormula(source, child)) {
        markBlock(child, source.startsWith('$$', start));
      } else {
        (node.children as MarkdownNode[])[index] = { type: 'text', value: source.slice(start, end) };
      }
    } else {
      visit(child, source);
    }
  });
}

/** What the component reads: the class `math-display` makes the formula a block. */
function markBlock(node: PlacedNode, doubled: boolean) {
  const classes = node.data?.hProperties?.className as string[] | undefined;
  if (doubled && Array.isArray(classes) && !classes.includes('math-display')) {
    classes.push('math-display');
  }
}
