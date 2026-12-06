import { AnchorButton, Icon } from '@blueprintjs/core';
import { Link } from 'react-router';
import type { Catalog, Resolution, Status } from '../api/types';
import { targetLabel } from '../lib/status';
import { ConfigIcon } from './ConfigIcon';
import { StatusDot } from './StatusDot';

const KIND_LABELS: Record<Resolution['kind'], string> = {
  url: 'Address',
  host: 'Host',
  image: 'Container image',
};

interface Props {
  resolution: Resolution;
  catalog: Catalog;
  status: Status | undefined;
  /** Compact layout for the omnibar. */
  compact?: boolean;
}

/**
 * The answer to "does this work here?": the public name on the left, the
 * internal service that answers it on the right, joined by a line, or a
 * line that stops short when nothing answers.
 */
export const RouteSlip = ({ resolution, catalog, status, compact }: Props) => {
  const service = catalog.services.find(s => s.id === resolution.service);
  const ecosystem = catalog.ecosystems.find(e => e.id === resolution.ecosystem);
  const state = service ? status?.services[service.id]?.state : undefined;
  const mirrored = resolution.mirrored && service !== undefined;
  return (
    <div
      className={`dashi-route${mirrored ? '' : ' dashi-route--missing'}${compact ? ' dashi-route--compact' : ''}`}
      aria-live="polite"
    >
      <div className="dashi-route__from">
        <span className="dashi-route__kind">
          {KIND_LABELS[resolution.kind]}
        </span>
        <code className="dashi-route__host">{resolution.host}</code>
        {resolution.normalized !== resolution.query && (
          <code className="dashi-route__normalized">
            {resolution.normalized}
          </code>
        )}
      </div>
      <span className="dashi-route__line" aria-hidden="true">
        <span className="dashi-route__pipe" />
      </span>
      <div className="dashi-route__to">
        {mirrored ? (
          <>
            <span className="dashi-route__service">
              <ConfigIcon icon={service.icon} size={compact ? 20 : 28} />
              <span>{service.title}</span>
            </span>
            <span className="dashi-route__meta">
              <StatusDot
                state={state ?? 'unknown'}
                label={service.health ? targetLabel(state) : 'Not checked'}
              />
              {ecosystem && !compact && (
                <Link to={`/ecosystems/${ecosystem.id}`}>
                  {ecosystem.title} setup and limits
                </Link>
              )}
            </span>
          </>
        ) : (
          <>
            <span className="dashi-route__service">
              <Icon icon="disable" size={compact ? 18 : 24} />
              <span>Not mirrored here</span>
            </span>
            <span className="dashi-route__meta">{resolution.message}</span>
          </>
        )}
      </div>
      {!compact && (resolution.note ?? (!mirrored && resolution.request)) && (
        <div className="dashi-route__footer">
          {resolution.note && <p>{resolution.note}</p>}
          {!mirrored && resolution.request && (
            <AnchorButton
              href={resolution.request}
              target="_blank"
              rel="noopener noreferrer"
              icon="import"
              intent="primary"
              text="Ask for it to be mirrored"
            />
          )}
        </div>
      )}
    </div>
  );
};
