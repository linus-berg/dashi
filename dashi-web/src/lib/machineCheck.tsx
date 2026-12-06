import {
  createContext,
  useCallback,
  useContext,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import type { Domain } from '../api/types';

/**
 * "Check my machine": the browser requests every domain's probe URL itself.
 *
 * The request is `no-cors`, so the response is opaque: Dashi can't read its
 * status, and a DNS failure looks exactly like a TLS failure. In an air-gapped
 * network, though, *any* response means that this machine resolves the name
 * to an internal service and trusts its certificate. That is all it proves.
 */
export type MachineState = 'checking' | 'reachable' | 'unreachable';

export interface MachineResult {
  state: MachineState;
  ms: number | null;
}

const CONCURRENCY = 6;

export async function probeFromBrowser(
  url: string,
  timeoutMs: number,
): Promise<MachineResult> {
  const start = performance.now();
  try {
    await fetch(url, {
      mode: 'no-cors',
      cache: 'no-store',
      credentials: 'omit',
      referrerPolicy: 'no-referrer',
      signal: AbortSignal.timeout(timeoutMs),
    });
    return { state: 'reachable', ms: Math.round(performance.now() - start) };
  } catch {
    return { state: 'unreachable', ms: null };
  }
}

interface MachineCheckValue {
  results: Record<string, MachineResult | undefined>;
  running: boolean;
  finishedAt: number | null;
  run: (domains: Domain[], timeoutMs: number) => Promise<void>;
}

const MachineCheckContext = createContext<MachineCheckValue>({
  results: {},
  running: false,
  finishedAt: null,
  run: () => Promise.resolve(),
});

/** Keeps the results while the user moves between Setup and Domains. */
export const MachineCheckProvider = ({ children }: { children: ReactNode }) => {
  const [results, setResults] = useState<
    Record<string, MachineResult | undefined>
  >({});
  const [running, setRunning] = useState(false);
  const [finishedAt, setFinishedAt] = useState<number | null>(null);
  const busy = useRef(false);

  const run = useCallback(async (domains: Domain[], timeoutMs: number) => {
    if (busy.current) {
      return;
    }
    busy.current = true;
    setRunning(true);
    const targets = domains.filter(d => d.probe !== null);
    setResults(
      Object.fromEntries(
        targets.map(d => [d.id, { state: 'checking', ms: null }]),
      ),
    );
    const queue = [...targets];
    const worker = async () => {
      for (let domain = queue.shift(); domain; domain = queue.shift()) {
        const result = await probeFromBrowser(domain.probe ?? '', timeoutMs);
        const id = domain.id;
        setResults(previous => ({ ...previous, [id]: result }));
      }
    };
    await Promise.all(Array.from({ length: CONCURRENCY }, worker));
    busy.current = false;
    setRunning(false);
    setFinishedAt(Date.now());
  }, []);

  const value = useMemo(
    () => ({ results, running, finishedAt, run }),
    [results, running, finishedAt, run],
  );
  return (
    <MachineCheckContext.Provider value={value}>
      {children}
    </MachineCheckContext.Provider>
  );
};

export const useMachineCheck = () => useContext(MachineCheckContext);
