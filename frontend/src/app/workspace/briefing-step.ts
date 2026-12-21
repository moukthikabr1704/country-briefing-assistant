import { Component, inject } from '@angular/core';
import { RunNotice } from '../ui/run-notice';
import { SAMPLE_BRIEFING } from './sample-briefing';
import { Workspace } from './workspace';

@Component({
  selector: 'app-briefing-step',
  imports: [RunNotice],
  template: `
    <section aria-labelledby="briefing-heading">
      <h2 id="briefing-heading">1. Briefing</h2>
      <label for="briefing">Describe the region, its problems and any limits such as time or money.</label>
      <textarea
        id="briefing" rows="6" maxlength="6000"
        [value]="workspace.briefing()" (input)="workspace.briefing.set(box.value)" #box
      ></textarea>

      <div class="actions">
        @if (workspace.analyzing()) {
          <button type="button" class="primary" (click)="workspace.stop()">Stop</button>
        } @else {
          <button
            type="button" [class.primary]="!workspace.reviewing() || workspace.prioritiesOutdated()"
            [disabled]="!workspace.canAnalyze()" (click)="workspace.analyze()"
          >
            {{ workspace.analysis() ? 'Analyze again' : 'Analyze briefing' }}
          </button>
        }
        @if (workspace.briefing().trim() === '') {
          <button type="button" (click)="workspace.briefing.set(sample)">Use the sample briefing</button>
        }
      </div>

      @if (workspace.analysis(); as analysis) {
        <ul class="steps">
          @for (step of analysis.steps; track step.id) {
            <li [class.done]="step.summary" [class.active]="!step.summary && analysis.status === 'running'">
              {{ step.summary ?? step.label }}
            </li>
          }
        </ul>
        <app-run-notice [status]="analysis.status" [error]="analysis.error" (retry)="workspace.analyze()" />
      }
    </section>
  `,
})
export class BriefingStep {
  protected readonly workspace = inject(Workspace);
  protected readonly sample = SAMPLE_BRIEFING;
}
