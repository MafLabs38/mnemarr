import { Component, type ReactNode } from 'react';

import Alert from 'Components/Alert/Alert';
import Button from 'Components/Form/Button';
import translate from 'Utilities/String/translate';

const RELOADED = 'mnemarr.chunk-reload';

/** What a browser says when a page of the application cannot be fetched (a hashed file that a new image replaced). */
const CHUNK_FAILURE = /dynamically imported module|Importing a module script failed|Loading chunk|ChunkLoadError/i;

interface State {
  failed: boolean;
}

/**
 * A page that loads on demand can fail to load: a tab that stayed open while a new image was deployed asks for a file name that no longer exists.
 * Without this the whole screen goes blank. It reloads the application once (the new one knows the new names) and, if that does not help, says
 * so with a button instead of looping.
 */
export default class ChunkErrorBoundary extends Component<Readonly<{ children: ReactNode }>, State> {
  state: State = { failed: false };

  static getDerivedStateFromError(): State {
    return { failed: true };
  }

  componentDidCatch(error: Error) {
    if (CHUNK_FAILURE.test(error.message) && sessionStorage.getItem(RELOADED) !== '1') {
      sessionStorage.setItem(RELOADED, '1');
      globalThis.location.reload();
    }
  }

  render() {
    if (!this.state.failed) {
      return this.props.children;
    }
    return (
      <Alert>
        {translate('PageLoadFailed')}{' '}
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
