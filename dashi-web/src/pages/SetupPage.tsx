import {
  AnchorButton,
  Button,
  Callout,
  HTMLSelect,
  Tab,
  Tabs,
} from '@blueprintjs/core';
import { useMemo, useState } from 'react';
import { Link } from 'react-router';
import { useLoadedCatalog, useStatus } from '../api/queries';
import type { CaFile, Certificate } from '../api/types';
import { CodeBlock } from '../components/CodeBlock';
import { CopyButton } from '../components/CopyButton';
import { MachineCheckResult } from '../components/DomainChecks';
import { Markdown } from '../components/Markdown';
import { StatusDot } from '../components/StatusDot';
import { useMachineCheck } from '../lib/machineCheck';
import { installGuides } from '../setup/installSteps';
import { daysUntil, formatDate } from '../lib/time';

const EXPIRY_WARNING_DAYS = 60;

const commonName = (subject: string) =>
  /CN=([^,]+)/.exec(subject)?.[1]?.trim() ?? subject;

const Expiry = ({ certificate }: { certificate: Certificate }) => {
  const days = daysUntil(certificate.notAfter);
  const date = formatDate(certificate.notAfter);
  if (days < 0) {
    return <StatusDot state="down" label={`Expired on ${date}`} />;
  }
  if (days < EXPIRY_WARNING_DAYS) {
    return (
      <StatusDot
        state="partial"
        label={`Expires on ${date}, in ${days} day${days === 1 ? '' : 's'}`}
      />
    );
  }
  return <span>{date}</span>;
};

const CaCard = ({ ca }: { ca: CaFile }) => (
  <article className="dashi-panel dashi-ca">
    <div className="dashi-ca__head">
      <div>
        <h3>{ca.title}</h3>
        {ca.description && <p>{ca.description}</p>}
      </div>
      <AnchorButton
        href={ca.url}
        download={ca.fileName}
        intent="primary"
        icon="download"
        text={`Download ${ca.fileName}`}
      />
    </div>
    {ca.certificates.map(certificate => (
      <dl key={certificate.sha256} className="dashi-facts">
        <dt>Subject</dt>
        <dd>{certificate.subject}</dd>
        {!certificate.selfSigned && (
          <>
            <dt>Issued by</dt>
            <dd>{certificate.issuer}</dd>
          </>
        )}
        <dt>SHA-256 fingerprint</dt>
        <dd className="dashi-facts__fingerprint">
          <code>{certificate.sha256}</code>
          <CopyButton text={certificate.sha256} what="the fingerprint" />
        </dd>
        <dt>Expires</dt>
        <dd>
          <Expiry certificate={certificate} />
        </dd>
        {!certificate.isCa && (
          <>
            <dt>Note</dt>
            <dd>
              This is not a CA certificate; trusting it trusts only itself.
            </dd>
          </>
        )}
      </dl>
    ))}
  </article>
);

export const SetupPage = () => {
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const machine = useMachineCheck();
  const [caName, setCaName] = useState(catalog.ca[0]?.name ?? '');
  const [tab, setTab] = useState('fedora');
  const ca = catalog.ca.find(c => c.name === caName) ?? catalog.ca[0];
  const guides = useMemo(
    () =>
      installGuides({
        fileName: ca?.fileName ?? 'internal-ca.crt',
        url: `${window.location.origin}${ca?.url ?? '/ca/internal-ca.crt'}`,
        commonName: ca?.certificates[0]
          ? commonName(ca.certificates[0].subject)
          : undefined,
      }),
    [ca],
  );

  const probed = catalog.domains.filter(d => d.probe !== null);
  const results = probed.map(d => machine.results[d.id]);
  const done = results.filter(r => r && r.state !== 'checking');
  const reachable = done.filter(r => r?.state === 'reachable').length;
  const dashiDown = probed.filter(
    d => status.data?.domains[d.id]?.state === 'down',
  ).length;
  const example = probed.find(d => !d.wildcard);

  return (
    <div className="dashi-page dashi-setup">
      <header className="dashi-page-head dashi-page-head--plain">
        <div>
          <h1>Set up this machine</h1>
          <p className="dashi-lead">
            The public names here are answered by internal services with
            certificates from the internal CA. Trust it once and clients work
            with their stock configuration.
          </p>
        </div>
      </header>

      <ol className="dashi-steps">
        <li className="dashi-step">
          <h2>Download the CA certificate</h2>
          {catalog.ca.length === 0 ? (
            <Callout intent="warning" icon="warning-sign">
              No CA certificate is configured. Ask the people who run this
              portal to add one under <code>ca:</code>.
            </Callout>
          ) : (
            catalog.ca.map(file => <CaCard key={file.name} ca={file} />)
          )}
          <p className="dashi-muted">
            Compare the fingerprint with the one your administrators publish
            before trusting a certificate.
          </p>
        </li>

        <li className="dashi-step">
          <div className="dashi-section-head">
            <h2>Install it</h2>
            {catalog.ca.length > 1 && (
              <HTMLSelect
                aria-label="Certificate"
                value={ca?.name}
                onChange={event => {
                  setCaName(event.target.value);
                }}
                options={catalog.ca.map(c => ({
                  value: c.name,
                  label: c.title,
                }))}
              />
            )}
          </div>
          <p>
            Install it in your operating system first; then check the tools that
            keep their own list.
            {ca && ca.certificates[0] && (
              <>
                {' '}
                It shows up as <q>{commonName(ca.certificates[0].subject)}</q>.
              </>
            )}
          </p>
          <Tabs
            id="install"
            className="dashi-install"
            selectedTabId={tab}
            onChange={id => {
              setTab(String(id));
            }}
            renderActiveTabPanelOnly
          >
            {guides.map(guide => (
              <Tab
                key={guide.id}
                id={guide.id}
                title={guide.title}
                panel={
                  <div className="dashi-install__panel">
                    {guide.intro && (
                      <div className="dashi-prose">
                        <Markdown text={guide.intro} />
                      </div>
                    )}
                    <ol className="dashi-snippets">
                      {guide.steps.map(step => (
                        <li key={step.label}>
                          <h3>{step.label}</h3>
                          {step.code && (
                            <CodeBlock code={step.code} what="the command" />
                          )}
                          {step.note && (
                            <div className="dashi-snippets__note">
                              <Markdown text={step.note} />
                            </div>
                          )}
                        </li>
                      ))}
                    </ol>
                  </div>
                }
              />
            ))}
          </Tabs>
        </li>

        <li className="dashi-step" id="check">
          <h2>Check my machine</h2>
          <p>
            This browser requests every mirrored domain directly. On a network
            without internet access, an answer means that DNS on this machine
            points the name at an internal service <em>and</em> the browser
            trusts its certificate.
          </p>
          <Callout icon="info-sign" className="dashi-check-limits">
            <p>
              It can't tell which of the two failed: a browser hides DNS and
              certificate errors from pages. And it checks only this browser:
              Node.js, Java, Python and Firefox can keep their own trust stores,
              so <q>reachable here</q> doesn't yet mean <q>works for npm</q>.
            </p>
            {example?.probe && (
              <>
                <p>The same from a terminal (any HTTP status is fine):</p>
                <CodeBlock
                  code={`curl -sS -o /dev/null -w '%{http_code}\\n' ${example.probe}`}
                />
              </>
            )}
          </Callout>
          <div className="dashi-actions">
            <Button
              intent="primary"
              size="large"
              icon="desktop"
              loading={machine.running}
              disabled={probed.length === 0}
              text={done.length > 0 ? 'Check again' : 'Check my machine'}
              onClick={() => {
                void machine.run(
                  probed,
                  catalog.probe.timeoutSeconds * 1000 + 3000,
                );
              }}
            />
            {done.length > 0 && (
              <StatusDot
                state={
                  reachable === probed.length
                    ? 'up'
                    : reachable === 0
                      ? 'down'
                      : 'partial'
                }
                label={`${reachable} of ${probed.length} domains reachable`}
              />
            )}
          </div>
          {done.length > 0 && (
            <ul className="dashi-machine-results">
              {probed.map(domain => (
                <li key={domain.id}>
                  <code>{domain.id}</code>
                  <MachineCheckResult
                    result={machine.results[domain.id]}
                    probed
                  />
                </li>
              ))}
            </ul>
          )}
          {done.length > 0 && reachable < probed.length && (
            <p className="dashi-muted">
              {dashiDown > 0
                ? `Dashi can't reach ${dashiDown} of them either; see the `
                : 'Dashi itself reaches them, so look at this machine first: DNS settings, VPN, and whether the CA is installed. See the '}
              <Link to="/status">status page</Link>.
            </p>
          )}
        </li>
      </ol>
    </div>
  );
};
