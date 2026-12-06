import { type CSSProperties, type ReactNode, useEffect } from 'react';

import { icons } from 'Helpers/Props/icons';
import type { TranslationKey } from 'Utilities/String/en';
import translate from 'Utilities/String/translate';

import { type Pane, useCourseLayout } from './courseLayout';
import styles from './Notes.module.css';
import PanelResizer from './PanelResizer';

const PANES: ReadonlyArray<{ pane: Pane; label: TranslationKey; controls: string; icon: typeof icons.PANEL_LEFT }> = [
  { pane: 'files', label: 'Files', controls: 'course-files', icon: icons.PANEL_LEFT },
  { pane: 'outline', label: 'Outline', controls: 'course-outline', icon: icons.PANEL_RIGHT },
];

/**
 * The courses' reader laid out as an editor is: a bar that is always in view with a button for each side panel, the files at the left, the note, the outline at
 * the right. The panels open and close from the bar and are resized by their edge. On a narrow screen (a tablet held upright) they are drawers over the note, which a tap
 * on the rest of the page, or Escape, shuts.
 */
export default function CoursePanes({
  noteKey,
  explorer,
  main,
  renderSide,
}: Readonly<{
  /** The note being read: a drawer is open for one note, and shuts when another is chosen. */
  noteKey: string;
  explorer: ReactNode;
  main: ReactNode;
  /** The outline panel, given what it does when a person follows a link in it (on a narrow screen, shut the drawer). */
  renderSide: (onNavigate: () => void) => ReactNode;
}>) {
  const layout = useCourseLayout(noteKey);
  const { drawers, open, close } = layout;
  const drawerShown = drawers && (open.files || open.outline);

  useEffect(() => {
    if (!drawerShown) {
      return;
    }
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        close();
      }
    };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [drawerShown, close]);

  const placed = (pane: Pane) => {
    if (!drawers) {
      return styles.pane;
    }
    return `${styles.pane} ${pane === 'files' ? styles.drawerLeft : styles.drawerRight}`;
  };
  const widthOf = (pane: Pane) => ({ '--paneWidth': `${layout.width[pane]}px` }) as CSSProperties;

  return (
    <div className={styles.workspace}>
      <div aria-label={translate('PanelsOfTheNote')} className={styles.toolbar} role="toolbar">
        {PANES.map(({ pane, label, controls, icon: Icon }) => (
          <button
            aria-controls={open[pane] ? controls : undefined}
            aria-pressed={open[pane]}
            className={`${styles.toolbarButton} ${pane === 'outline' ? styles.toolbarEnd : ''}`}
            key={pane}
            onClick={() => layout.toggle(pane)}
            type="button"
          >
            <Icon aria-hidden="true" size={18} strokeWidth={2.25} />
            <span>{translate(label)}</span>
          </button>
        ))}
      </div>
      <div className={styles.panes}>
        {drawerShown && (
          <button aria-label={translate('ClosePanel')} className={styles.backdrop} onClick={close} type="button" />
        )}
        {open.files && (
          <div className={placed('files')} id="course-files" style={widthOf('files')}>
            {explorer}
            {!drawers && (
              <PanelResizer
                edge="right"
                label="ResizeFiles"
                onReset={() => layout.resetWidth('files')}
                onResize={(width) => layout.resize('files', width)}
                pane="files"
                width={layout.width.files}
              />
            )}
          </div>
        )}
        <div className={styles.paneMain}>{main}</div>
        {open.outline && (
          <aside
            aria-label={translate('AboutTheNote')}
            className={placed('outline')}
            id="course-outline"
            style={widthOf('outline')}
          >
            {!drawers && (
              <PanelResizer
                edge="left"
                label="ResizeOutline"
                onReset={() => layout.resetWidth('outline')}
                onResize={(width) => layout.resize('outline', width)}
                pane="outline"
                width={layout.width.outline}
              />
            )}
            <div className={styles.paneScroll}>{renderSide(drawers ? close : () => undefined)}</div>
          </aside>
        )}
      </div>
    </div>
  );
}
