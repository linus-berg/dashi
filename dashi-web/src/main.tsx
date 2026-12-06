import '@blueprintjs/core/lib/css/blueprint.css';
import '@blueprintjs/icons/lib/css/blueprint-icons.css';
import '@blueprintjs/select/lib/css/blueprint-select.css';
// One variable font (bundled, so it works offline): its MONO axis gives the
// monospaced face for hosts and commands.
import '@fontsource-variable/recursive/mono.css';
import './styles/app.css';
import { Icons } from '@blueprintjs/icons';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { AppProviders } from './AppProviders';

// Icon names come from the config, so every icon must be available. They are
// bundled into one chunk served by Dashi (no CDN), loaded on first use.
Icons.setLoaderOptions({ loader: 'all' });

const root = document.getElementById('root');
if (!root) {
  throw new Error('index.html has no #root');
}
createRoot(root).render(
  <StrictMode>
    <AppProviders>
      <App />
    </AppProviders>
  </StrictMode>,
);
