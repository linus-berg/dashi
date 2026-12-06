import type { TargetStatus } from '../api/types';
import type { MachineResult } from '../lib/machineCheck';
import { StatusDot } from './StatusDot';

/** What Dashi itself sees for a domain. */
export const ServerCheck = ({
  target,
  probed,
}: {
  target: TargetStatus | undefined;
  probed: boolean;
}) => {
  if (!probed) {
    return <span className="dashi-muted">Not checked</span>;
  }
  if (!target) {
    return <StatusDot state="unknown" label="Checking…" quiet />;
  }
  return (
    <StatusDot
      state={target.state}
      label={
        target.state === 'up'
          ? `Reachable${target.latencyMs !== null ? `, ${Math.round(target.latencyMs)} ms` : ''}`
          : 'Unreachable'
      }
      title={target.error ?? undefined}
      quiet
    />
  );
};

/** What this browser saw in "check my machine". */
export const MachineCheckResult = ({
  result,
  probed,
}: {
  result: MachineResult | undefined;
  probed: boolean;
}) => {
  if (!probed) {
    return <span className="dashi-muted">Not checked</span>;
  }
  if (!result) {
    return <span className="dashi-muted">Not run yet</span>;
  }
  switch (result.state) {
    case 'checking':
      return <StatusDot state="unknown" label="Checking…" quiet />;
    case 'reachable':
      return (
        <StatusDot
          state="up"
          label={`Reachable${result.ms !== null ? `, ${result.ms} ms` : ''}`}
          quiet
        />
      );
    case 'unreachable':
      return (
        <StatusDot
          state="down"
          label="Unreachable"
          title="DNS doesn't point here, or this browser doesn't trust the certificate"
          quiet
        />
      );
  }
};
