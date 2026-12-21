import { Component, ElementRef, afterRenderEffect, computed, inject } from '@angular/core';
import { BriefingStep } from './workspace/briefing-step';
import { PrioritiesStep } from './workspace/priorities-step';
import { RecommendationsStep } from './workspace/recommendations-step';
import { Workspace } from './workspace/workspace';

@Component({
  selector: 'app-root',
  imports: [BriefingStep, PrioritiesStep, RecommendationsStep],
  template: `
    <header>
      <h1>Regional briefing assistant</h1>
      <p>Turn a briefing into recommendations you can trace back to their sources.</p>
    </header>
    <main>
      <app-briefing-step />
      @if (workspace.reviewing()) {
        <app-priorities-step />
      }
      @if (workspace.turns().length) {
        <app-recommendations-step />
      }
    </main>
    <p class="visually-hidden" role="status">{{ announcement() }}</p>
  `,
})
export class App {
  protected readonly workspace = inject(Workspace);
  private readonly element: HTMLElement = inject(ElementRef).nativeElement;

  /** One short message per change of state. Reading out streamed text as it arrives would be unusable. */
  protected readonly announcement = computed(() => {
    const turn = this.workspace.turns().at(-1);
    switch (turn?.status) {
      case 'running': return 'Writing the answer.';
      case 'completed': return 'The answer is finished.';
      case 'stopped': return 'Stopped.';
      case 'failed': return `The answer failed. ${turn.error?.message}`;
    }
    const analysis = this.workspace.analysis();
    switch (analysis?.status) {
      case 'running': return analysis.steps.at(-1)?.label ?? 'Analyzing the briefing.';
      case 'completed': return `Analysis finished. ${this.workspace.priorities().length} priorities to review.`;
      case 'stopped': return 'Stopped.';
      case 'failed': return `The analysis failed. ${analysis.error?.message}`;
    }
    return '';
  });

  /** The step or answer that should have the user's attention. */
  private readonly focusTarget = computed(() => {
    const turns = this.workspace.turns();
    if (turns.length) return turns.length === 1 ? '#recommendations-heading' : 'app-answer:last-of-type .question';
    return this.workspace.analysis()?.status === 'completed' ? '#priorities-heading' : null;
  });

  /** Changes when a turn starts or ends, but not with each streamed word. */
  private readonly runningTurn = computed(() => {
    const last = this.workspace.turns().at(-1);
    return last?.status === 'running' ? last.id : null;
  });

  constructor() {
    // Moves once when a step or answer begins, so it never fights the user's scrolling afterwards.
    afterRenderEffect(() => {
      const startsAnswer = this.runningTurn() !== null;
      const target = this.focusTarget();
      if (!target || (!startsAnswer && target !== '#priorities-heading')) return;
      const heading = this.element.querySelector<HTMLElement>(target);
      heading?.setAttribute('tabindex', '-1');
      heading?.focus({ preventScroll: true });
      heading?.scrollIntoView({ block: 'start' });
    });
  }
}
