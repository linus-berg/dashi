import type { Link as LinkEntry, Status } from '../api/types';
import { targetLabel } from '../lib/status';
import { ConfigIcon } from './ConfigIcon';
import { StatusDot } from './StatusDot';

const hostOf = (url: string) => {
  try {
    return new URL(url).host;
  } catch {
    return url;
  }
};

export const LinkTile = ({
  link,
  status,
}: {
  link: LinkEntry;
  status: Status | undefined;
}) => {
  const health = link.health ? status?.links[link.id] : undefined;
  return (
    <a
      className="dashi-tile dashi-tile--link"
      href={link.url}
      target="_blank"
      rel="noopener noreferrer"
      aria-label={
        link.health
          ? `${link.title}, ${targetLabel(health?.state).toLowerCase()}`
          : link.title
      }
    >
      <span className="dashi-tile__head">
        <ConfigIcon
          icon={link.icon}
          fallback="link"
          size={20}
          className="dashi-tile__icon"
        />
        <span className="dashi-tile__title">{link.title}</span>
        {link.health && (
          <StatusDot
            state={health?.state ?? 'unknown'}
            label={targetLabel(health?.state)}
            title={health?.error ?? undefined}
            quiet
          />
        )}
      </span>
      {link.description && (
        <span className="dashi-tile__description">{link.description}</span>
      )}
      <code className="dashi-tile__url">{hostOf(link.url)}</code>
    </a>
  );
};
