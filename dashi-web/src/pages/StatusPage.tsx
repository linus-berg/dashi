import { Callout, HTMLTable, Spinner } from '@blueprintjs/core';
import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { useLoadedCatalog, useStatus } from '../api/queries';
import type { TargetStatus } from '../api/types';
import { StatusDot } from '../components/StatusDot';
import { targetLabel } from '../lib/status';
import { formatDateTime, relativeTime } from '../lib/time';

interface Row {
  key: string;
  name: ReactNode;
  target: TargetStatus | undefined;
}

const TargetTable = ({ title, rows }: { title: string; rows: Row[] }) => {
  if (rows.length === 0) {
    return null;
  }
  return (
    <section className="dashi-section">
      <h2>{title}</h2>
      <div className="dashi-table-wrap">
        <HTMLTable className="dashi-table" compact>
          <thead>
            <tr>
              <th>Name</th>
              <th>State</th>
              <th>Answer time</th>
              <th>Last change</th>
              <th>Details</th>
            </tr>
          </thead>
          <tbody>
            {rows.map(({ key, name, target }) => (
              <tr key={key}>
                <td>{name}</td>
                <td>
                  <StatusDot
                    state={target?.state ?? 'unknown'}
                    label={target ? targetLabel(target.state) : 'Checking…'}
                    quiet
                  />
                </td>
                <td className="dashi-number">
                  {target?.latencyMs != null && target.state === 'up'
                    ? `${Math.round(target.latencyMs)} ms`
                    : ''}
                </td>
                <td
                  title={target ? formatDateTime(target.changedAt) : undefined}
                >
                  {target ? relativeTime(target.changedAt) : ''}
                </td>
                <td className="dashi-cell-detail">
                  {target?.error ? (
                    <code className="dashi-error-text">{target.error}</code>
                  ) : (
                    <code className="dashi-muted">{target?.url}</code>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </HTMLTable>
      </div>
    </section>
  );
};

export const StatusPage = () => {
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const data = status.data;
  if (!data) {
    return (
      <div className="dashi-page">
        <Spinner />
      </div>
    );
  }
  const services: Row[] = catalog.services
    .filter(s => s.health)
    .map(s => ({ key: s.id, name: s.title, target: data.services[s.id] }));
  const links: Row[] = catalog.links
    .filter(l => l.health)
    .map(l => ({ key: l.id, name: l.title, target: data.links[l.id] }));
  const domains: Row[] = catalog.domains
    .filter(d => d.probe)
    .map(d => ({
      key: d.id,
      name: (
        <Link to={`/ecosystems/${d.ecosystem}`}>
          <code>{d.id}</code>
        </Link>
      ),
      target: data.domains[d.id],
    }));
  const all = [...services, ...links, ...domains];
  const down = all.filter(r => r.target?.state === 'down').length;
  const config = data.config;

  return (
    <div className="dashi-page dashi-status-page">
      <header className="dashi-page-head dashi-page-head--plain">
        <div>
          <h1>Status</h1>
          <p className="dashi-lead">
            {down === 0
              ? `Everything is simmering: all ${all.length} checks answer.`
              : `${down} of ${all.length} checks don't answer.`}{' '}
            Dashi checks every {data.intervalSeconds} seconds from its own
            network position
            {data.lastRound ? `, last ${relativeTime(data.lastRound)}` : ''}.
          </p>
        </div>
      </header>

      <section className="dashi-section">
        <h2>Configuration</h2>
        {config.valid ? (
          <Callout intent="success" icon="tick-circle" title="Config loaded">
            <p>
              <code>{config.path}</code>, revision{' '}
              <code>{config.revision}</code>, loaded{' '}
              {relativeTime(config.loadedAt)} ({formatDateTime(config.loadedAt)}
              ).
            </p>
          </Callout>
        ) : (
          <Callout
            intent="danger"
            icon="error"
            title={`The last edit has ${config.problems.length} problem${config.problems.length === 1 ? '' : 's'}`}
          >
            <p>
              <code>{config.path}</code> was read{' '}
              {relativeTime(config.attemptedAt)} and rejected. Dashi still
              serves revision <code>{config.revision}</code> from{' '}
              {formatDateTime(config.loadedAt)}.
            </p>
            <ul className="dashi-problems">
              {config.problems.map(problem => (
                <li
                  key={`${problem.line}:${problem.column}:${problem.path}:${problem.message}`}
                >
                  <code>
                    {problem.line > 0 ? `line ${problem.line}` : 'file'}
                    {problem.path ? `, ${problem.path}` : ''}
                  </code>{' '}
                  {problem.message}
                </li>
              ))}
            </ul>
          </Callout>
        )}
      </section>

      <TargetTable title="Services" rows={services} />
      <TargetTable title="Links" rows={links} />
      <TargetTable title="Domains" rows={domains} />
    </div>
  );
};
