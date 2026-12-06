import type { KeyboardEvent, PointerEvent } from 'react';

import type { TranslationKey } from 'Utilities/String/en';
import translate from 'Utilities/String/translate';

import { type Pane, PANE_WIDTHS } from './courseLayout';
import styles from './Notes.module.css';

const KEY_STEP = 16;
const KEY_STEP_BIG = 64;

/**
 * The edge of a panel that a person drags to make it wider or narrower, like the one of the chat: a window splitter, taken by the pointer (a finger too) and by the
 * keyboard (the arrows, with Shift for a bigger step; Home and End for the least and the most; a double click goes back to the width it started with).
 */
export default function PanelResizer({
  pane,
  width,
  edge,
  label,
  onResize,
  onReset,
}: Readonly<{
  pane: Pane;
  width: number;
  /** The edge of the panel it sits on: dragging away from the panel widens it. */
  edge: 'left' | 'right';
  label: TranslationKey;
  onResize: (width: number) => void;
  onReset: () => void;
}>) {
  const { min, max } = PANE_WIDTHS[pane];
  const grows = edge === 'right' ? 1 : -1;

  const start = (event: PointerEvent<HTMLDivElement>) => {
    const startX = event.clientX;
    const startWidth = width;
    const target = event.currentTarget;
    target.setPointerCapture(event.pointerId);
    const move = (moved: globalThis.PointerEvent) => onResize(startWidth + grows * (moved.clientX - startX));
    const stop = () => {
      target.removeEventListener('pointermove', move);
      target.removeEventListener('pointerup', stop);
      target.removeEventListener('pointercancel', stop);
    };
    target.addEventListener('pointermove', move);
    target.addEventListener('pointerup', stop);
    target.addEventListener('pointercancel', stop);
  };

  const keys = (event: KeyboardEvent<HTMLDivElement>) => {
    const step = event.shiftKey ? KEY_STEP_BIG : KEY_STEP;
    const direction = { ArrowRight: grows, ArrowLeft: -grows }[event.key];
    if (direction !== undefined) {
      onResize(width + direction * step);
    } else if (event.key === 'Home') {
      onResize(min);
    } else if (event.key === 'End') {
      onResize(max);
    } else {
      return;
    }
    event.preventDefault();
  };

  return (
    <>
      {/* eslint-disable jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/no-noninteractive-tabindex -- a focusable separator is the WAI-ARIA window splitter: it takes the keyboard and the pointer. */}
      <div // NOSONAR
        aria-label={translate(label)}
        aria-orientation="vertical"
        aria-valuemax={max}
        aria-valuemin={min}
        aria-valuenow={width}
        className={`${styles.resizer} ${edge === 'right' ? styles.resizerRight : styles.resizerLeft}`}
        onDoubleClick={onReset}
        onKeyDown={keys}
        onPointerDown={start}
        role="separator"
        tabIndex={0} // NOSONAR
      />
      {/* eslint-enable jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/no-noninteractive-tabindex */}
    </>
  );
}
