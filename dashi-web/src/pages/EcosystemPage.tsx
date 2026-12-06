import { AnchorButton, Callout, InputGroup, Tag } from '@blueprintjs/core';
import { Link, useParams } from 'react-router';
import { useLoadedCatalog, useStatus } from '../api/queries';
import type { Catalog, Service, Status } from '../api/types';
import { CodeBlock } from '../components/CodeBlock';
import { ConfigIcon } from '../components/ConfigIcon';
import { CopyButton } from '../components/CopyButton';
import { MachineCheckResult, ServerCheck } from '../components/DomainChecks';
import { EmptyState } from '../components/EmptyState';
import { Markdown } from '../components/Markdown';
import { StatusDot } from '../components/StatusDot';
import { useMachineCheck } from '../lib/machineCheck';
import { domainsOf, summarizeEcosystem, targetLabel } from '../lib/status';
import { relativeTime } from '../lib/time';

const LOOKUP_NAMES: Record<string, string> = {
  npm: 'lodash@4.17.21',
  nuget: 'Newtonsoft.Json 13.0.3',
  jetbrains: 'org.jetbrains.kotlin',
  oci: 'nginx:1.27',
};

const ServicePanel = ({
  service,
  status,
}: {
  service: Service;
  status: Status | undefined;
}) => {
  const health = status?.services[service.id];
  return (
    <section className="dashi-panel" aria-label={service.title}>
      <div className="dashi-panel__head">
        <ConfigIcon icon={service.icon} size={36} />
        <div>
          <h3>{service.title}</h3>
          {service.health ? (
            <span className="dashi-panel__state">
              <StatusDot
                state={health?.state ?? 'unknown'}
                label={health ? targetLabel(health.state) : 'Checking…'}
                title={health?.error ?? undefined}
              />
              {health && (
                <span className="dashi-muted">
                  changed {relativeTime(health.changedAt)}
                  {health.latencyMs !== null &&
                    `, answers in ${Math.round(health.latencyMs)} ms`}
                </span>
              )}
            </span>
          ) : (
            <span className="dashi-muted">Health not checked</span>
          )}
        </div>
      </div>
      {service.description && <p>{service.description}</p>}
      {health?.error && (
        <p className="dashi-error-text">
          <code>{health.error}</code>
        </p>
      )}
      <div className="dashi-actions">
        <AnchorButton
          href={service.url}
          target="_blank"
          rel="noopener noreferrer"
          icon="share"
          text="Open"
        />
        {service.docs && (
          <AnchorButton
            href={service.docs}
            target="_blank"
            rel="noopener noreferrer"
            icon="manual"
            variant="minimal"
            text="Documentation"
          />
        )}
      </div>
    </section>
  );
};

const servicesOf = (catalog: Catalog, ids: Set<string>): Service[] =>
  catalog.services.filter(s => ids.has(s.id));

export const EcosystemPage = () => {
  const { id } = useParams();
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const machine = useMachineCheck();
  const ecosystem = catalog.ecosystems.find(e => e.id === id);
  if (!ecosystem) {
    return (
      <div className="dashi-page">
        <EmptyState
          icon="clean"
          title="This bowl is empty"
          description={
            <>
              There is no ecosystem called <code>{id}</code>.
            </>
          }
          action={<Link to="/">Back to all ecosystems</Link>}
        />
      </div>
    );
  }

  const domains = domainsOf(catalog, ecosystem);
  const summary = summarizeEcosystem(catalog, ecosystem, status.data);
  const serviceIds = new Set(domains.map(d => d.service));
  if (ecosystem.service) {
    serviceIds.add(ecosystem.service);
  }
  const services = servicesOf(catalog, serviceIds);
  const lookup = services.find(s => s.protocol);
  const machineRan = domains.some(d => machine.results[d.id]);

  return (
    <div className="dashi-page dashi-ecosystem">
      <nav className="dashi-crumbs" aria-label="Breadcrumb">
        <Link to="/">Home</Link>
        <span aria-hidden="true">/</span>
        <span>{ecosystem.category}</span>
      </nav>
      <header className="dashi-page-head">
        <ConfigIcon
          icon={ecosystem.icon}
          size={40}
          className="dashi-page-head__icon"
        />
        <div>
          <h1>{ecosystem.title}</h1>
          <p className="dashi-page-head__status">
            <StatusDot state={summary.state} /> <span>{summary.detail}</span>
          </p>
        </div>
      </header>
      {ecosystem.description && (
        <p className="dashi-lead">{ecosystem.description}</p>
      )}

      <div className="dashi-columns">
        <div className="dashi-columns__main">
          <section className="dashi-section">
            <div className="dashi-section-head">
              <h2>Domains</h2>
              {domains.length > 1 && (
                <CopyButton
                  text={domains.map(d => d.id).join('\n')}
                  what="the domains"
                  label="Copy all"
                />
              )}
            </div>
            {domains.length === 0 ? (
              <p className="dashi-muted">
                No public names point here; use the service's own address.
              </p>
            ) : (
              <ul className="dashi-domain-list">
                {domains.map(domain => (
                  <li key={domain.id}>
                    <div className="dashi-domain-list__name">
                      <code>{domain.id}</code>
                      <CopyButton text={domain.id} what={domain.id} />
                      {domain.wildcard && (
                        <Tag minimal round>
                          wildcard
                        </Tag>
                      )}
                    </div>
                    {domain.note && (
                      <p className="dashi-domain-list__note">{domain.note}</p>
                    )}
                    <div className="dashi-domain-list__checks">
                      <span>
                        Dashi:{' '}
                        <ServerCheck
                          target={status.data?.domains[domain.id]}
                          probed={domain.probe !== null}
                        />
                      </span>
                      {machineRan && (
                        <span>
                          This machine:{' '}
                          <MachineCheckResult
                            result={machine.results[domain.id]}
                            probed={domain.probe !== null}
                          />
                        </span>
                      )}
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>

          {ecosystem.clients.length > 0 && (
            <section className="dashi-section">
              <h2>Works with stock configuration</h2>
              <div className="dashi-tags">
                {ecosystem.clients.map(client => (
                  <Tag key={client} size="large" minimal>
                    {client}
                  </Tag>
                ))}
              </div>
            </section>
          )}

          {ecosystem.setup.length > 0 && (
            <section className="dashi-section">
              <h2>Setup</h2>
              <ul className="dashi-snippets">
                {ecosystem.setup.map(snippet => (
                  <li key={snippet.label}>
                    <h3>{snippet.label}</h3>
                    <CodeBlock code={snippet.code} what="the snippet" />
                    {snippet.note && (
                      <div className="dashi-snippets__note">
                        <Markdown text={snippet.note} />
                      </div>
                    )}
                  </li>
                ))}
              </ul>
              <p className="dashi-muted">
                The machine itself must trust the internal CA:{' '}
                <Link to="/setup">install it</Link>.
              </p>
            </section>
          )}

          {(ecosystem.notes !== null || ecosystem.limitations.length > 0) && (
            <section className="dashi-section dashi-prose">
              <h2>Notes and limitations</h2>
              {ecosystem.notes && <Markdown text={ecosystem.notes} />}
              {ecosystem.limitations.length > 0 && (
                <ul className="dashi-limitations">
                  {ecosystem.limitations.map(limitation => (
                    <li key={limitation}>
                      <Markdown text={limitation} inline />
                    </li>
                  ))}
                </ul>
              )}
            </section>
          )}
        </div>

        <aside className="dashi-columns__side" aria-label="Service">
          {services.map(service => (
            <ServicePanel
              key={service.id}
              service={service}
              status={status.data}
            />
          ))}
          {ecosystem.request && (
            <section className="dashi-panel">
              <h3>Something missing?</h3>
              <p>
                Only what has been brought in is available. Ask for packages,
                versions or files that aren't here yet.
              </p>
              <AnchorButton
                href={ecosystem.request}
                target="_blank"
                rel="noopener noreferrer"
                intent="primary"
                icon="import"
                text="Request missing artifacts"
              />
            </section>
          )}
          {lookup && (
            <section className="dashi-panel dashi-panel--quiet">
              <h3>Package lookup</h3>
              <InputGroup
                disabled
                leftIcon="search"
                placeholder={LOOKUP_NAMES[lookup.protocol ?? ''] ?? 'name'}
                aria-label="Package lookup (not available yet)"
              />
              <p className="dashi-muted">
                Checking whether a particular version is here isn't available
                yet. Until then, try it with your usual client.
              </p>
            </section>
          )}
          {services.length === 0 && (
            <Callout intent="warning" icon="warning-sign">
              No service is configured for this ecosystem.
            </Callout>
          )}
        </aside>
      </div>
    </div>
  );
};
