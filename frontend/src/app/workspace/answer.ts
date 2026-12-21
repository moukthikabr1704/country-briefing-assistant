import { Component, computed, input, output, signal, viewChild } from '@angular/core';
import { citedNumbers, renderAnswer } from '../ui/markdown';
import { ReferenceList } from '../ui/reference-list';
import { RunNotice } from '../ui/run-notice';
import { Turn } from './workspace';

/** One request and its answer, with the references it was given in the margin. */
@Component({
  selector: 'app-answer',
  imports: [ReferenceList, RunNotice],
  template: `
    <article class="with-margin">
      <div>
        @if (!first()) {
          <h3 class="question">{{ turn().question }}</h3>
        }
        @if (turn().status === 'running' && !turn().text) {
          <p class="waiting">Waiting for the model</p>
        }
        <div
          class="answer" [class.streaming]="turn().status === 'running'" [attr.aria-busy]="turn().status === 'running'"
          [innerHTML]="html()" (click)="openCitation($event)"
        ></div>

        <app-run-notice
          [status]="turn().status" [error]="turn().error" [partial]="turn().text !== ''" (retry)="retry.emit()"
        />
        <div class="actions" [class.in-reach]="turn().status === 'running'">
          @if (turn().status === 'running') {
            <button type="button" (click)="stop.emit()">Stop</button>
          } @else if (turn().text) {
            <button type="button" (click)="copy()">Copy answer</button>
            <span role="status">{{ copyStatus() }}</span>
          }
        </div>
      </div>

      @if (turn().references.length) {
        <aside>
          <h3>References used</h3>
          @if (turn().status === 'completed') {
            <p class="hint">{{ citedSummary() }}</p>
          }
          <app-reference-list [references]="turn().references" [cited]="cited()" />
        </aside>
      } @else if (turn().text) {
        <aside>
          <h3>References used</h3>
          <p class="hint">No reference matched this request, so the answer has no sources behind it.</p>
        </aside>
      }
    </article>
  `,
})
export class Answer {
  readonly turn = input.required<Turn>();
  readonly first = input(false);
  readonly stop = output();
  readonly retry = output();

  private readonly list = viewChild(ReferenceList);
  protected readonly copyStatus = signal('');
  protected readonly html = computed(() => renderAnswer(this.turn().text, this.turn().references.length));
  protected readonly cited = computed(() => citedNumbers(this.turn().text));
  protected readonly citedSummary = computed(() => {
    const total = this.turn().references.length;
    const cited = [...this.cited()].filter((n) => n >= 1 && n <= total).length;
    return `The model was given ${total} and cites ${cited || 'none'}${cited ? ', marked in colour' : ''}.`;
  });

  protected openCitation(event: Event): void {
    const link = (event.target as HTMLElement).closest<HTMLAnchorElement>('a.citation');
    if (!link) return;
    event.preventDefault();
    this.list()?.show(Number(link.hash.split('-')[1]));
  }

  /** Copies the Markdown with a source list, so the citation numbers still mean something elsewhere. */
  protected async copy(): Promise<void> {
    const { text, references } = this.turn();
    const sources = references
      .map((r, i) => ({ number: i + 1, line: `[${i + 1}] ${r.text.split('\n')[0]} (${r.source})` }))
      .filter((r) => this.cited().has(r.number))
      .map((r) => r.line);
    try {
      await navigator.clipboard.writeText([text.trim(), ...(sources.length ? ['', 'References', ...sources] : [])].join('\n'));
      this.copyStatus.set('Copied');
    } catch {
      this.copyStatus.set('The browser blocked copying. Select the text and copy it instead.');
    }
    setTimeout(() => this.copyStatus.set(''), 4000);
  }
}
