import { vi } from 'vitest';

/** Stands in for fetch. Each call waits until the test writes events to it. */
export class FakeServer {
  readonly calls: FakeRun[] = [];

  constructor() {
    vi.stubGlobal('fetch', (url: string, init: RequestInit) => {
      const run = new FakeRun(url, init);
      this.calls.push(run);
      return Promise.resolve(
        new Response(run.stream, { headers: { 'Content-Type': 'text/event-stream; charset=utf-8' } }),
      );
    });
  }

  get last(): FakeRun {
    return this.calls[this.calls.length - 1];
  }
}

class FakeRun {
  readonly body: any;
  readonly stream: ReadableStream<Uint8Array>;
  private controller!: ReadableStreamDefaultController<Uint8Array>;
  private seq = 0;

  constructor(readonly url: string, init: RequestInit) {
    this.body = JSON.parse(init.body as string);
    this.stream = new ReadableStream({ start: (c) => void (this.controller = c) });
    init.signal?.addEventListener('abort', () => this.controller.error(new DOMException('Aborted', 'AbortError')));
  }

  async send(type: string, payload: object = {}, override: object = {}): Promise<void> {
    const event = { runId: this.body.runId, seq: ++this.seq, type, payload, ...override };
    this.controller.enqueue(new TextEncoder().encode(`data: ${JSON.stringify(event)}\n\n`));
    await settle();
  }

  async drop(): Promise<void> {
    this.controller.close();
    await settle();
  }
}

export const settle = () => new Promise((resolve) => setTimeout(resolve, 70));
