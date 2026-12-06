import {
  AnchorButton,
  Button,
  HTMLTable,
  Icon,
  InputGroup,
} from '@blueprintjs/core';
import { useMemo, useState } from 'react';
import { Link } from 'react-router';
import { useLoadedCatalog, useStatus } from '../api/queries';
import type { Domain } from '../api/types';
import { CopyButton } from '../components/CopyButton';
import { MachineCheckResult, ServerCheck } from '../components/DomainChecks';
import { EmptyState } from '../components/EmptyState';
import { useMachineCheck } from '../lib/machineCheck';

type SortKey = 'domain' | 'ecosystem' | 'service' | 'dashi' | 'machine';

interface Row {
  domain: Domain;
  ecosystem: string;
  service: string;
  dashi: number;
  machine: number;
}

const COLUMNS: Array<[SortKey, string]> = [
  ['domain', 'Domain'],
  ['ecosystem', 'Ecosystem'],
  ['service', 'Answered by'],
  ['dashi', 'Dashi sees it'],
  ['machine', 'This machine'],
];

const STATE_ORDER = {
  down: 0,
  unreachable: 0,
  checking: 1,
  unknown: 1,
  up: 2,
  reachable: 2,
};

export const DomainsPage = () => {
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const machine = useMachineCheck();
  const [filter, setFilter] = useState('');
  const [sort, setSort] = useState<{ key: SortKey; ascending: boolean }>({
    key: 'domain',
    ascending: true,
  });

  const rows = useMemo<Row[]>(() => {
    const ecosystems = new Map(catalog.ecosystems.map(e => [e.id, e.title]));
    const services = new Map(catalog.services.map(s => [s.id, s.title]));
    return catalog.domains.map(domain => ({
      domain,
      ecosystem: ecosystems.get(domain.ecosystem) ?? domain.ecosystem,
      service: services.get(domain.service) ?? domain.service,
      dashi: STATE_ORDER[status.data?.domains[domain.id]?.state ?? 'unknown'],
      machine: STATE_ORDER[machine.results[domain.id]?.state ?? 'unknown'],
    }));
  }, [catalog, status.data, machine.results]);

  const words = filter.toLowerCase().split(/\s+/).filter(Boolean);
  const shown = rows
    .filter(row => {
      const text =
        `${row.domain.id} ${row.ecosystem} ${row.service} ${row.domain.note ?? ''}`.toLowerCase();
      return words.every(word => text.includes(word));
    })
    .sort((a, b) => {
      const order =
        sort.key === 'dashi' || sort.key === 'machine'
          ? a[sort.key] - b[sort.key]
          : (sort.key === 'domain' ? a.domain.id : a[sort.key]).localeCompare(
              sort.key === 'domain' ? b.domain.id : b[sort.key],
            );
      return sort.ascending ? order : -order;
    });

  const sortBy = (key: SortKey) => {
    setSort(previous => ({
      key,
      ascending: previous.key === key ? !previous.ascending : true,
    }));
  };

  const probed = catalog.domains.filter(d => d.probe !== null);
  return (
    <div className="dashi-page dashi-domains">
      <header className="dashi-page-head dashi-page-head--plain">
        <div>
          <h1>Domains</h1>
          <p className="dashi-lead">
            The {catalog.domains.length} public names that internal DNS points
            at an internal service. Clients use them with their stock
            configuration.
          </p>
        </div>
      </header>
      <div className="dashi-toolbar">
        <InputGroup
          className="dashi-toolbar__filter"
          leftIcon="filter"
          placeholder="Filter by domain, ecosystem or service"
          aria-label="Filter domains"
          value={filter}
          onChange={event => {
            setFilter(event.target.value);
          }}
          type="search"
        />
        <CopyButton
          text={shown.map(row => row.domain.id).join('\n')}
          what={`${shown.length} domains`}
          label="Copy list"
          size="medium"
          variant="outlined"
        />
        <Button
          icon="desktop"
          intent="primary"
          loading={machine.running}
          text="Check my machine"
          onClick={() => {
            void machine.run(
              probed,
              catalog.probe.timeoutSeconds * 1000 + 3000,
            );
          }}
        />
        <AnchorButton
          href="/api/domains.txt"
          variant="minimal"
          icon="document"
          text="domains.txt"
        />
      </div>
      {shown.length === 0 ? (
        <EmptyState
          title="No domain matches"
          description={
            <>
              Nothing contains <q>{filter}</q>. Paste a full address on the{' '}
              <Link to={`/?q=${encodeURIComponent(filter)}`}>home page</Link> to
              check it.
            </>
          }
        />
      ) : (
        <div className="dashi-table-wrap">
          <HTMLTable className="dashi-table" compact>
            <thead>
              <tr>
                {COLUMNS.map(([key, label]) => (
                  <th
                    key={key}
                    aria-sort={
                      sort.key === key
                        ? sort.ascending
                          ? 'ascending'
                          : 'descending'
                        : 'none'
                    }
                  >
                    <button
                      type="button"
                      className="dashi-sort"
                      onClick={() => {
                        sortBy(key);
                      }}
                    >
                      {label}
                      <Icon
                        icon={
                          sort.key !== key
                            ? 'double-caret-vertical'
                            : sort.ascending
                              ? 'caret-up'
                              : 'caret-down'
                        }
                        size={12}
                      />
                    </button>
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {shown.map(row => (
                <tr key={row.domain.id}>
                  <td>
                    <span className="dashi-cell-domain">
                      <code>{row.domain.id}</code>
                      <CopyButton text={row.domain.id} what={row.domain.id} />
                    </span>
                    {row.domain.note && (
                      <span className="dashi-cell-note">{row.domain.note}</span>
                    )}
                  </td>
                  <td>
                    <Link to={`/ecosystems/${row.domain.ecosystem}`}>
                      {row.ecosystem}
                    </Link>
                  </td>
                  <td>{row.service}</td>
                  <td>
                    <ServerCheck
                      target={status.data?.domains[row.domain.id]}
                      probed={row.domain.probe !== null}
                    />
                  </td>
                  <td>
                    <MachineCheckResult
                      result={machine.results[row.domain.id]}
                      probed={row.domain.probe !== null}
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </HTMLTable>
        </div>
      )}
      <p className="dashi-muted dashi-footnote">
        "This machine" is this browser's own check; see{' '}
        <Link to="/setup#check">what it proves</Link>.
      </p>
    </div>
  );
};
