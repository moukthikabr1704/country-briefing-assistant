import { Component, ElementRef, computed, inject, input } from '@angular/core';
import { Reference } from '../run/contract';

/** The passages a run was given, numbered the way the answer cites them. */
@Component({
  selector: 'app-reference-list',
  template: `
    <ol>
      @for (item of items(); track item.id) {
        <li>
          <details>
            <summary>
              <span class="number" [class.cited]="cited()?.has($index + 1)">{{ $index + 1 }}</span>
              <span class="heading">
                <span class="title">{{ item.title }}</span>
                <span class="origin">{{ item.origin }}</span>
                @if (item.unverified) {
                  <span class="unverified">Unverified</span>
                }
              </span>
            </summary>
            <p>{{ item.body }}</p>
            <p class="file">From {{ item.source }}</p>
          </details>
        </li>
      }
    </ol>
  `,
  styleUrl: './reference-list.css',
})
export class ReferenceList {
  readonly references = input.required<Reference[]>();
  /** Numbers the answer cites. Leave out where nothing cites the list. */
  readonly cited = input<Set<number>>();

  private readonly element: HTMLElement = inject(ElementRef).nativeElement;

  protected readonly items = computed(() => this.references().map(describe));

  /** Opens a reference and moves focus to it. */
  show(number: number): void {
    const details = this.element.querySelectorAll('details')[number - 1];
    if (!details) return;
    details.open = true;
    const summary = details.querySelector('summary');
    summary?.focus({ preventScroll: true });
    details.scrollIntoView({ block: 'nearest' });
  }
}

/** The backend puts provenance on the first line, as "Region | Title | Publisher | Date". */
function describe(reference: Reference) {
  const [first, ...rest] = reference.text.split('\n');
  const [region, title, ...origin] = first.split(' | ');
  const known = rest.length > 0 && !!title;
  return {
    id: reference.id,
    source: reference.source,
    title: known ? title : reference.id,
    origin: known ? [region, ...origin.filter((o) => o !== 'UNVERIFIED')].join(', ') : '',
    unverified: origin.includes('UNVERIFIED'),
    body: known ? rest.join('\n') : reference.text,
  };
}
