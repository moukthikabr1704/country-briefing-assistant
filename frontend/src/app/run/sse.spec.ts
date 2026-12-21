import { describe, expect, it } from 'vitest';
import { readSse } from './sse';

async function read(chunks: Uint8Array[]): Promise<string[]> {
  const stream = new ReadableStream<Uint8Array>({
    start(controller) {
      chunks.forEach((c) => controller.enqueue(c));
      controller.close();
    },
  });
  const events: string[] = [];
  for await (const data of readSse(stream)) events.push(data);
  return events;
}

const bytes = (text: string) => new TextEncoder().encode(text);

describe('readSse', () => {
  it('reads the same events however the bytes are split, even inside a character', async () => {
    const whole = bytes('data: {"text":"Café – 27%"}\r\n\r\ndata: second\n\n');
    for (let size = 1; size <= whole.length; size++) {
      const chunks = [];
      for (let i = 0; i < whole.length; i += size) chunks.push(whole.slice(i, i + size));
      expect(await read(chunks)).toEqual(['{"text":"Café – 27%"}', 'second']);
    }
  });

  it('ignores comments and drops an event the connection cut off', async () => {
    expect(await read([bytes(': ping\n\ndata: whole\n\ndata: {"cut')])).toEqual(['whole']);
  });
});
