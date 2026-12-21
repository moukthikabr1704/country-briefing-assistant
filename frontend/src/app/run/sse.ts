/**
 * Yields the data of each server-sent event in a byte stream.
 * Network chunks can end anywhere, even inside a character or between \r and \n,
 * so nothing is yielded until the blank line that closes its event has arrived.
 */
export async function* readSse(body: ReadableStream<Uint8Array>): AsyncGenerator<string> {
  const reader = body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';
  let data: string[] = [];

  try {
    while (true) {
      const { done, value } = await reader.read();
      if (done) return; // an unfinished event is dropped, as the SSE standard requires
      buffer += decoder.decode(value, { stream: true });

      let end: number;
      while ((end = buffer.indexOf('\n')) >= 0) {
        const line = buffer.slice(0, end).replace(/\r$/, '');
        buffer = buffer.slice(end + 1);

        if (line === '') {
          if (data.length) yield data.join('\n');
          data = [];
        } else if (line.startsWith('data:')) {
          data.push(line.slice(5).replace(/^ /, ''));
        }
      }
    }
  } finally {
    // Also runs when the consumer stops early, which closes the connection.
    await reader.cancel().catch(() => undefined);
  }
}
