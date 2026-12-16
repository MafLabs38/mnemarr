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
 * when it has lines of its own: it is marked as one. Run it after `remark-math`, as a plugin
 * of the processor: it reads a refused span again with the parser of that processor, which is the one that knows the formulas and the tables.
 */
export default function remarkMathRules(this: { parse(text: string): PlacedNode }) {
  const parse = (text: string) => this.parse(text);
  return (tree: PlacedNode, file: { value?: unknown }) => {
    const source = typeof file.value === 'string' ? file.value : '';
    visit(tree, source, parse);
  };
}

function visit(node: PlacedNode, source: string, parse: (text: string) => PlacedNode) {
  if (node.children === undefined) {
    return;
  }
  const children: PlacedNode[] = [];
  for (const child of node.children as PlacedNode[]) {
    if (child.type !== 'inlineMath') {
      visit(child, source, parse);
      children.push(child);
    } else if (isFormula(source, child)) {
      markBlock(child, source.startsWith('$$', child.position?.start.offset ?? 0));
      children.push(child);
    } else {
      children.push(
        ...refused(source.slice(child.position?.start.offset ?? 0, child.position?.end.offset ?? 0), parse),
      );
    }
  }
  node.children = children;
}

/**
 * What a refused `$...$` becomes: its two dollars as text, and what lies between them read again as Markdown, because `remark-math` swallowed
 * it (the bold, the link or the code between two prices must stay what it is).
 */
function refused(written: string, parse: (text: string) => PlacedNode): PlacedNode[] {
  const inside = written.slice(1, -1);
  const paragraphs = (parse(inside).children ?? []) as PlacedNode[];
  const paragraph = paragraphs.length === 1 ? paragraphs[0] : undefined;
  if (paragraph?.type !== 'paragraph') {
    return [{ type: 'text', value: written }];
  }
  visit(paragraph, inside, parse);
  // Reading it again as a paragraph drops the spaces at its two ends, and the rule refused the formula for them.
  const before = inside.slice(0, inside.length - inside.trimStart().length);
  const after = inside.slice(inside.trimEnd().length);
  return [
    { type: 'text', value: `$${before}` },
    ...(paragraph.children as PlacedNode[]),
    { type: 'text', value: `${after}$` },
  ];
}

/** What the component reads: the class `math-display` makes the formula a block. */
function markBlock(node: PlacedNode, doubled: boolean) {
  const classes = node.data?.hProperties?.className as string[] | undefined;
  if (doubled && Array.isArray(classes) && !classes.includes('math-display')) {
    classes.push('math-display');
  }
}
