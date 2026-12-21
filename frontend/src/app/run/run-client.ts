import { RunError, RunEvent } from './contract';
import { readSse } from './sse';

export type RunOutcome =
  { status: 'completed' } | { status: 'stopped' } | { status: 'failed'; error: RunError };

const INTERRUPTED: RunError = {
  code: 'interrupted',
  message: 'The connection closed before the server finished. Try again.',
  retryable: true,
};
const UNREACHABLE: RunError = {
  code: 'unreachable',
  message: 'The server did not respond. Check that the backend is running, then try again.',
  retryable: true,
};

/** Longer than the server's own model timeouts, so it only fires when the connection itself is dead. */
const SILENCE_LIMIT_MS = 120_000;

/**
 * Starts one run and reports its events until it ends. Never throws: every way a run can end
 * becomes an outcome. Terminal events are reported only through that outcome.
 */
export async function startRun(
  url: string,
  body: object,
  stop: AbortSignal,
  onEvent: (event: RunEvent) => void,
): Promise<RunOutcome> {
  const runId = newRunId();
  const silence = new AbortController();
  let timer = setTimeout(() => silence.abort(), SILENCE_LIMIT_MS);
  let connected = false;

  try {
    const response = await fetch(url, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ runId, ...body }),
      signal: AbortSignal.any([stop, silence.signal]),
    });
    const isStream = response.headers.get('Content-Type')?.startsWith('text/event-stream');
    if (!isStream || !response.body) return { status: 'failed', error: UNREACHABLE };
    connected = true;

    let lastSeq = 0;
    for await (const data of readSse(response.body)) {
      clearTimeout(timer);
      timer = setTimeout(() => silence.abort(), SILENCE_LIMIT_MS);

      if (stop.aborted) return { status: 'stopped' };
      const event = JSON.parse(data) as RunEvent;
      if (event.runId !== runId || event.seq <= lastSeq) continue;
      lastSeq = event.seq;

      if (event.type === 'run.completed') return { status: 'completed' };
      if (event.type === 'run.failed') return { status: 'failed', error: event.payload };
      onEvent(event);
    }
    return stop.aborted ? { status: 'stopped' } : { status: 'failed', error: INTERRUPTED };
  } catch {
    if (stop.aborted) return { status: 'stopped' };
    return { status: 'failed', error: connected ? INTERRUPTED : UNREACHABLE };
  } finally {
    clearTimeout(timer);
  }
}

/** crypto.randomUUID exists only on HTTPS and localhost, which rules out testing from a phone on the LAN. */
function newRunId(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}
