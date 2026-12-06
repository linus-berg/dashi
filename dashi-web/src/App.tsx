import { Button, NonIdealState, Spinner } from '@blueprintjs/core';
import { useEffect } from 'react';
import { Route, Routes, useLocation } from 'react-router';
import { useCatalog } from './api/queries';
import { Layout } from './components/Layout';
import { DomainsPage } from './pages/DomainsPage';
import { EcosystemPage } from './pages/EcosystemPage';
import { HomePage } from './pages/HomePage';
import { LinksPage } from './pages/LinksPage';
import { NotFoundPage } from './pages/NotFoundPage';
import { SetupPage } from './pages/SetupPage';
import { StatusPage } from './pages/StatusPage';

/** New pages start at the top; links to #anchors scroll to them. */
const ScrollOnNavigate = () => {
  const { pathname, hash } = useLocation();
  useEffect(() => {
    const target = hash ? document.getElementById(hash.slice(1)) : null;
    if (target) {
      target.scrollIntoView();
    } else {
      window.scrollTo({ top: 0 });
    }
  }, [pathname, hash]);
  return null;
};

export const App = () => {
  const catalog = useCatalog();
  if (catalog.isPending) {
    return (
      <div className="dashi-splash" role="status">
        <img src="/logo.svg" alt="" width={72} height={72} />
        <Spinner size={24} />
        <p>Warming up the broth…</p>
      </div>
    );
  }
  if (catalog.isError) {
    return (
      <div className="dashi-splash">
        <NonIdealState
          icon="offline"
          title="Dashi's API isn't answering"
          description={`Loading /api/catalog failed: ${catalog.error.message}`}
          action={
            <Button
              intent="primary"
              icon="refresh"
              text="Try again"
              onClick={() => {
                void catalog.refetch();
              }}
            />
          }
        />
      </div>
    );
  }
  return (
    <>
      <ScrollOnNavigate />
      <Routes>
        <Route element={<Layout />}>
          <Route index element={<HomePage />} />
          <Route path="ecosystems/:id" element={<EcosystemPage />} />
          <Route path="domains" element={<DomainsPage />} />
          <Route path="links" element={<LinksPage />} />
          <Route path="setup" element={<SetupPage />} />
          <Route path="status" element={<StatusPage />} />
          <Route path="*" element={<NotFoundPage />} />
        </Route>
      </Routes>
    </>
  );
};
