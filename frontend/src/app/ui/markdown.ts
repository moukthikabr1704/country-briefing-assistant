import { Marked } from 'marked';

/**
 * Renders model output as HTML. The output is untrusted: reference text can influence it.
 * - Raw HTML is shown as text.
 * - Images are dropped and links become plain text, because loading or following a URL the model
 *   chose could leak the conversation.
 * Angular's own sanitizer then runs on the result through [innerHTML], as a second layer.
 *
 * [1] becomes a link to that reference. Numbers with no matching reference stay as plain text.
 */
export function renderAnswer(text: string, referenceCount: number): string {
  const marked = new Marked({
    gfm: true,
    async: false,
    renderer: {
      html: ({ text }) => escapeHtml(text),
      image: ({ text }) => escapeHtml(text),
      link({ href, tokens }) {
        const label = this.parser.parseInline(tokens);
        return label === escapeHtml(href) ? label : `${label} (${escapeHtml(href)})`;
      },
      // The page already uses h1 to h3.
      heading({ tokens, depth }) {
        const tag = depth <= 2 ? 'h4' : 'h5';
        return `<${tag}>${this.parser.parseInline(tokens)}</${tag}>\n`;
      },
    },
    extensions: [
      {
        name: 'citation',
        level: 'inline',
        start: (src) => src.search(/\[\d+\]/),
        tokenizer(src) {
          const match = /^\[(\d+)\](?!\()/.exec(src);
          return match ? { type: 'citation', raw: match[0], number: Number(match[1]) } : undefined;
        },
        renderer: ({ raw, number }) =>
          number >= 1 && number <= referenceCount
            ? `<a class="citation" href="#reference-${number}" aria-label="Reference ${number}">${number}</a>`
            : raw,
      },
    ],
  });
  return marked.parse(text) as string;
}

export function citedNumbers(text: string): Set<number> {
  return new Set(Array.from(text.matchAll(/\[(\d+)\]/g), (m) => Number(m[1])));
}

function escapeHtml(text: string): string {
  return text.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);
}
