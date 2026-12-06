import { AnchorButton, Button, Callout } from '@blueprintjs/core';
import { useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { useLoadedCatalog, useStatus } from '../api/queries';
import { EcosystemTile } from '../components/EcosystemTile';
import { LinkTile } from '../components/LinkTile';
import { NoticeBanner } from '../components/NoticeBanner';
import { Resolver } from '../components/Resolver';

const HINT_KEY = 'dashi.setup-hint';
const MAX_LINKS = 8;

const hintDismissed = () => {
  try {
    return localStorage.getItem(HINT_KEY) === 'dismissed';
  } catch {
    return false;
  }
};

/** For first-time visitors: nothing works until the CA is trusted. */
const SetupHint = () => {
  const navigate = useNavigate();
  const [hidden, setHidden] = useState(hintDismissed);
  if (hidden) {
    return null;
  }
  const dismiss = () => {
    try {
      localStorage.setItem(HINT_KEY, 'dismissed');
    } catch {
      // Storage disabled: hide it for this visit only.
    }
    setHidden(true);
  };
  return (
    <Callout
      className="dashi-setup-hint"
      icon="key"
      title="New on this network?"
    >
      <p>
        Install the internal CA certificate first: until your machine trusts it,
        every mirrored address fails with a certificate error.
      </p>
      <div className="dashi-actions">
        <Button
          intent="primary"
          icon="key"
          text="Set up this machine"
          onClick={() => {
            void navigate('/setup');
          }}
        />
        <Button variant="minimal" text="Dismiss" onClick={dismiss} />
      </div>
    </Callout>
  );
};

export const HomePage = () => {
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const featured = catalog.links.filter(l => l.featured);
  const links = (featured.length > 0 ? featured : catalog.links).slice(
    0,
    MAX_LINKS,
  );
  const categories = catalog.categories.filter(c =>
    catalog.ecosystems.some(e => e.category === c),
  );
  return (
    <div className="dashi-page dashi-home">
      <NoticeBanner notice={catalog.notice} />
      <div className="dashi-hero">
        <Resolver />
        <SetupHint />
      </div>
      {categories.map(category => (
        <section key={category} className="dashi-category">
          <h2>{category}</h2>
          <div className="dashi-bento">
            {catalog.ecosystems
              .filter(e => e.category === category)
              .map(ecosystem => (
                <EcosystemTile
                  key={ecosystem.id}
                  catalog={catalog}
                  ecosystem={ecosystem}
                  status={status.data}
                />
              ))}
          </div>
        </section>
      ))}
      {catalog.ecosystems.length === 0 && (
        <Callout icon="clean" title="Nothing on the stove yet">
          The config lists no ecosystems. Add some under{' '}
          <code>ecosystems:</code> and they appear here.
        </Callout>
      )}
      {links.length > 0 && (
        <section className="dashi-category">
          <div className="dashi-section-head">
            <h2>Most-used links</h2>
            <Link to="/links">All tools and links</Link>
          </div>
          <div className="dashi-bento dashi-bento--links">
            {links.map(link => (
              <LinkTile key={link.id} link={link} status={status.data} />
            ))}
          </div>
        </section>
      )}
      {catalog.request && (
        <p className="dashi-request-line">
          Missing something?{' '}
          <AnchorButton
            href={catalog.request}
            target="_blank"
            rel="noopener noreferrer"
            variant="minimal"
            icon="import"
            text="Ask for it to be mirrored"
          />
        </p>
      )}
    </div>
  );
};
