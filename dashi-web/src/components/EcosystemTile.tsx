import { Link } from 'react-router';
import type { Catalog, Ecosystem, Status } from '../api/types';
import { domainsOf, summarizeEcosystem } from '../lib/status';
import { ConfigIcon } from './ConfigIcon';
import { StatusDot } from './StatusDot';

const SHOWN_DOMAINS = 3;

interface Props {
  catalog: Catalog;
  ecosystem: Ecosystem;
  status: Status | undefined;
}

/** One compartment of a category's bento box. */
export const EcosystemTile = ({ catalog, ecosystem, status }: Props) => {
  const domains = domainsOf(catalog, ecosystem);
  const summary = summarizeEcosystem(catalog, ecosystem, status);
  const hidden = domains.length - SHOWN_DOMAINS;
  return (
    <Link
      className="dashi-tile"
      to={`/ecosystems/${ecosystem.id}`}
      aria-label={`${ecosystem.title}, ${summary.label.toLowerCase()}`}
    >
      <span className="dashi-tile__head">
        <ConfigIcon
          icon={ecosystem.icon}
          size={20}
          className="dashi-tile__icon"
        />
        <span className="dashi-tile__title">{ecosystem.title}</span>
        <StatusDot
          state={summary.state}
          label={summary.label}
          title={summary.detail}
          quiet
        />
      </span>
      {domains.length > 0 && (
        <span className="dashi-tile__domains">
          {domains.slice(0, SHOWN_DOMAINS).map(domain => (
            <code key={domain.id}>{domain.id}</code>
          ))}
          {hidden > 0 && (
            <span className="dashi-tile__more">and {hidden} more</span>
          )}
        </span>
      )}
      {ecosystem.description && (
        <span className="dashi-tile__description">{ecosystem.description}</span>
      )}
    </Link>
  );
};
