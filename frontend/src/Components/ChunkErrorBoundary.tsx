import { Component, type ReactNode } from 'react';

import Alert from 'Components/Alert/Alert';
import Button from 'Components/Form/Button';
import translate from 'Utilities/String/translate';

const RELOADED = 'mnemarr.chunk-reload';

/** A second reload is allowed after this long: a tab that stays open across two updates reloads for each, and a page that keeps failing does not loop. */
const RELOAD_AGAIN_AFTER_MS = 60_000;

/** What a browser says when a page of the application cannot be fetched (a hashed file that a new image replaced). */
const CHUNK_FAILURE = /dynamically imported module|Importing a module script failed|Loading chunk|ChunkLoadError/i;

interface State {
  failed: boolean;
  chunk: boolean;
}

/**
 * A page that loads on demand can fail to load: a tab that stayed open while a new image was deployed asks for a file name that no longer exists.
 * Without this the whole screen goes blank. It reloads the application (the new one knows the new names), at most once a minute, and otherwise says
 * so with a button instead of looping. It is keyed on the route by its caller, so that another page is tried again after a failure.
 */
export default class ChunkErrorBoundary extends Component<Readonly<{ children: ReactNode }>, State> {
  state: State = { failed: false, chunk: false };

  static getDerivedStateFromError(error: Error): State {
    return { failed: true, chunk: CHUNK_FAILURE.test(error.message) };
  }

  componentDidCatch(error: Error) {
    const last = Number(sessionStorage.getItem(RELOADED) ?? 0);
    if (CHUNK_FAILURE.test(error.message) && Date.now() - last > RELOAD_AGAIN_AFTER_MS) {
      sessionStorage.setItem(RELOADED, String(Date.now()));
      globalThis.location.reload();
    }
  }

  render() {
    if (!this.state.failed) {
      return this.props.children;
    }
    return (
      <Alert>
        {translate(this.state.chunk ? 'PageLoadFailed' : 'PageFailed')}{' '}
        <Button
          onClick={() => {
            sessionStorage.removeItem(RELOADED);
            globalThis.location.reload();
          }}
        >
          {translate('Reload')}
        </Button>
      </Alert>
    );
  }
}
