import { Component, input, output } from '@angular/core';
import { RunError } from '../run/contract';
import { RunStatus } from '../workspace/workspace';

/** Says how a run ended when it did not complete, and offers the way forward. */
@Component({
  selector: 'app-run-notice',
  template: `
    @if (status() === 'failed' || status() === 'stopped') {
      <div class="notice" [class.failed]="status() === 'failed'">
        <p>
          {{ status() === 'stopped' ? 'You stopped this before it finished.' : error()?.message }}
          @if (partial()) {
            The text above is incomplete.
          }
        </p>
        @if (status() === 'stopped' || error()?.retryable) {
          <button type="button" (click)="retry.emit()">Try again</button>
        }
      </div>
    }
  `,
})
export class RunNotice {
  readonly status = input.required<RunStatus>();
  readonly error = input<RunError>();
  readonly partial = input(false);
  readonly retry = output();
}
