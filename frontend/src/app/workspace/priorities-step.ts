import { Component, ElementRef, Injector, afterNextRender, inject } from '@angular/core';
import { ReferenceList } from '../ui/reference-list';
import { MAX_PRIORITIES, Workspace } from './workspace';

@Component({
  selector: 'app-priorities-step',
  imports: [ReferenceList],
  template: `
    <section aria-labelledby="priorities-heading" class="with-margin">
      <div>
        <h2 id="priorities-heading" tabindex="-1">2. Priorities</h2>
        @if (workspace.priorities().length) {
          <p>Edit, reorder, add or remove these. Only what you leave here goes into the recommendations.</p>
        } @else {
          <p>No priorities yet. Add the ones you want recommendations for.</p>
        }

        @if (workspace.prioritiesOutdated()) {
          <div class="notice">
            <p>The briefing has changed since these were suggested. Analyzing again keeps the ones you wrote or edited.</p>
            <button type="button" (click)="workspace.analyze()">Analyze again</button>
          </div>
        }

        <ol class="priorities">
          @for (priority of workspace.priorities(); track priority.id; let i = $index) {
            <li>
              <textarea
                rows="2" maxlength="300" [id]="'priority-' + priority.id" [attr.aria-label]="'Priority ' + (i + 1)"
                [value]="priority.text" (input)="workspace.editPriority(priority.id, box.value)" #box
              ></textarea>
              <div class="row-actions">
                <button
                  type="button" class="quiet" [disabled]="$first" [attr.aria-label]="'Move priority ' + (i + 1) + ' up'"
                  (click)="workspace.movePriority(priority.id, -1)"
                >Up</button>
                <button
                  type="button" class="quiet" [disabled]="$last" [attr.aria-label]="'Move priority ' + (i + 1) + ' down'"
                  (click)="workspace.movePriority(priority.id, 1)"
                >Down</button>
                <button
                  type="button" class="quiet" [attr.aria-label]="'Remove priority ' + (i + 1)"
                  (click)="remove(priority.id)"
                >Remove</button>
              </div>
            </li>
          }
        </ol>

        <div class="actions">
          <button
            type="button" class="primary" [disabled]="!workspace.canGenerate() || workspace.generating()"
            (click)="workspace.generate()"
          >{{ workspace.turns().length ? 'Write new recommendations' : 'Approve and write recommendations' }}</button>
          <button type="button" [disabled]="workspace.priorities().length >= max" (click)="add()">Add a priority</button>
        </div>
      </div>

      @if (workspace.analysis()?.references; as references) {
        @if (references.length) {
          <aside aria-labelledby="found-heading">
            <h3 id="found-heading">Reference material for this briefing</h3>
            <app-reference-list [references]="references" />
          </aside>
        }
      }
    </section>
  `,
})
export class PrioritiesStep {
  protected readonly workspace = inject(Workspace);
  protected readonly max = MAX_PRIORITIES;
  private readonly element: HTMLElement = inject(ElementRef).nativeElement;
  private readonly injector = inject(Injector);

  protected add(): void {
    const id = this.workspace.addPriority();
    this.focusAfterRender(`#priority-${id}`);
  }

  /** Focus would be lost with the removed row, so it moves to the heading. */
  protected remove(id: string): void {
    this.workspace.removePriority(id);
    this.focusAfterRender('#priorities-heading');
  }

  private focusAfterRender(selector: string): void {
    afterNextRender(() => this.element.querySelector<HTMLElement>(selector)?.focus(), { injector: this.injector });
  }
}
