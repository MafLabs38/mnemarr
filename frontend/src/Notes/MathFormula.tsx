import { useEffect, useRef, useState } from 'react';

import { drawFormula } from './math';
import styles from './Notes.module.css';

/**
 * A formula of a note. While KaTeX is being fetched, and when the formula cannot be drawn (a command KaTeX does not know, a typo), the
 * text of the formula is shown as it was written, with the reason on a failure.
 */
export default function MathFormula({ source, display }: Readonly<{ source: string; display: boolean }>) {
  const target = useRef<HTMLSpanElement>(null);
  const [state, setState] = useState<{ drawn: boolean; error?: string }>({ drawn: false });

  useEffect(() => {
    let current = true;
    if (target.current !== null) {
      drawFormula(target.current, source, display).then(
        () => current && setState({ drawn: true }),
        (error: unknown) =>
          current && setState({ drawn: false, error: error instanceof Error ? error.message : String(error) }),
      );
    }
    return () => {
      current = false;
    };
  }, [source, display]);

  // A span in both cases: an inline `$$...$$` sits in a paragraph, where a div cannot.
  return (
    <>
      <span className={`${display ? styles.mathDisplay : styles.math} ${state.drawn ? '' : styles.undrawn}`}>
        <span ref={target} />
      </span>
      {!state.drawn && (
        <code className={state.error === undefined ? styles.mathSource : styles.mathError} title={state.error}>
          {display ? `$$${source}$$` : `$${source}$`}
        </code>
      )}
    </>
  );
}
