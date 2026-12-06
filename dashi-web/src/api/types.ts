// The shapes of Dashi's HTTP API (Dashi.Api/Json/ApiModels.cs).

export type HealthState = 'up' | 'down' | 'unknown';

export type NoticeLevel = 'info' | 'warning' | 'danger';

export interface Icon {
  blueprint: string | null;
  url: string | null;
}

export interface Service {
  id: string;
  title: string;
  url: string;
  health: string | null;
  docs: string | null;
  icon: Icon | null;
  description: string | null;
  protocol: string | null;
}

export interface SetupSnippet {
  label: string;
  code: string;
  note: string | null;
}

export interface Ecosystem {
  id: string;
  title: string;
  category: string;
  icon: Icon | null;
  service: string | null;
  description: string | null;
  clients: string[];
  setup: SetupSnippet[];
  notes: string | null;
  limitations: string[];
  request: string | null;
  docs: string | null;
}

export interface Domain {
  id: string;
  host: string;
  path: string;
  wildcard: boolean;
  ecosystem: string;
  service: string;
  note: string | null;
  probe: string | null;
}

export interface Link {
  id: string;
  title: string;
  url: string;
  category: string;
  description: string | null;
  icon: Icon | null;
  health: boolean;
  featured: boolean;
  keywords: string[];
}

export interface Certificate {
  subject: string;
  issuer: string;
  sha256: string;
  serialNumber: string;
  notBefore: string;
  notAfter: string;
  isCa: boolean;
  selfSigned: boolean;
}

export interface CaFile {
  name: string;
  title: string;
  description: string | null;
  url: string;
  fileName: string;
  certificates: Certificate[];
}

export interface Catalog {
  title: string;
  version: string;
  revision: string;
  loadedAt: string;
  notice: { level: NoticeLevel; text: string } | null;
  categories: string[];
  request: string | null;
  probe: { intervalSeconds: number; timeoutSeconds: number };
  services: Service[];
  ecosystems: Ecosystem[];
  domains: Domain[];
  links: Link[];
  ca: CaFile[];
}

export interface TargetStatus {
  state: HealthState;
  url: string;
  latencyMs: number | null;
  error: string | null;
  statusCode: number | null;
  checkedAt: string;
  changedAt: string;
}

export interface ConfigProblem {
  path: string;
  line: number;
  column: number;
  message: string;
}

export interface Status {
  generatedAt: string;
  intervalSeconds: number;
  lastRound: string | null;
  config: {
    path: string;
    valid: boolean;
    attemptedAt: string;
    revision: string;
    loadedAt: string;
    problems: ConfigProblem[];
  };
  services: Record<string, TargetStatus | undefined>;
  links: Record<string, TargetStatus | undefined>;
  domains: Record<string, TargetStatus | undefined>;
}

export interface Resolution {
  query: string;
  kind: 'url' | 'host' | 'image';
  host: string;
  port: number | null;
  path: string;
  normalized: string;
  mirrored: boolean;
  message: string;
  domain: string | null;
  wildcard: boolean | null;
  ecosystem: string | null;
  service: string | null;
  note: string | null;
  request: string | null;
}
