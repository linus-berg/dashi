import type { OverallState } from '../lib/status';
import { STATE_LABELS } from '../lib/status';

interface Props {
  state: OverallState;
  /** Shown next to the dot; defaults to the state's name. */
  label?: string;
  title?: string;
  quiet?: boolean;
}

/** A coloured dot that is never alone: the state is always written next to it. */
export const StatusDot = ({ state, label, title, quiet }: Props) => (
  <span
    className={`dashi-status dashi-status--${state}${quiet ? ' dashi-status--quiet' : ''}`}
    title={title}
  >
    <span className="dashi-status__dot" aria-hidden="true" />
    <span className="dashi-status__label">{label ?? STATE_LABELS[state]}</span>
  </span>
);
