import type {
  Catalog,
  Domain,
  Ecosystem,
  HealthState,
  Status,
} from '../api/types';

/** An ecosystem's overall state: its service and its domains together. */
export type OverallState = HealthState | 'partial';

export interface Summary {
  state: OverallState;
  label: string;
  detail: string;
}

export const STATE_LABELS: Record<OverallState, string> = {
  up: 'Up',
  down: 'Down',
  partial: 'Partly down',
  unknown: 'Not checked',
};

export const domainsOf = (catalog: Catalog, ecosystem: Ecosystem): Domain[] =>
  catalog.domains.filter(d => d.ecosystem === ecosystem.id);

/**
 * Down when the service is down or no domain answers; partly down when
 * some domains don't answer; up when everything that is checked answers.
 */
export function summarizeEcosystem(
  catalog: Catalog,
  ecosystem: Ecosystem,
  status: Status | undefined,
): Summary {
  const domains = domainsOf(catalog, ecosystem);
  const serviceIds = new Set(domains.map(d => d.service));
  if (ecosystem.service) {
    serviceIds.add(ecosystem.service);
  }
  const services = [...serviceIds]
    .map(id => status?.services[id]?.state)
    .filter((s): s is HealthState => s !== undefined && s !== 'unknown');
  const checked = domains
    .map(d => status?.domains[d.id]?.state)
    .filter((s): s is HealthState => s !== undefined && s !== 'unknown');
  const downDomains = checked.filter(s => s === 'down').length;
  const downServices = services.filter(s => s === 'down').length;

  if (services.length === 0 && checked.length === 0) {
    return {
      state: 'unknown',
      label: status ? STATE_LABELS.unknown : 'Checking…',
      detail: status ? 'Nothing here is checked.' : 'Checking…',
    };
  }
  if (
    (services.length > 0 && downServices === services.length) ||
    (checked.length > 0 && downDomains === checked.length)
  ) {
    return {
      state: 'down',
      label: STATE_LABELS.down,
      detail:
        downServices > 0
          ? 'The service is not answering.'
          : 'None of its domains answer.',
    };
  }
  if (downServices > 0 || downDomains > 0) {
    return {
      state: 'partial',
      label: STATE_LABELS.partial,
      detail:
        downDomains > 0
          ? `${downDomains} of ${checked.length} domains don't answer.`
          : `${downServices} of ${services.length} services don't answer.`,
    };
  }
  return {
    state: 'up',
    label: STATE_LABELS.up,
    detail:
      checked.length > 0
        ? `All ${checked.length} checked domain${checked.length === 1 ? '' : 's'} answer.`
        : 'The service answers.',
  };
}

/** Text for a single target's state. */
export const targetLabel = (state: HealthState | undefined): string =>
  STATE_LABELS[state ?? 'unknown'];
