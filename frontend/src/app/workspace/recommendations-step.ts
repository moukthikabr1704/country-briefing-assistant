import { Component, inject } from '@angular/core';
import { Answer } from './answer';
import { Workspace } from './workspace';

@Component({
  selector: 'app-recommendations-step',
  imports: [Answer],
  template: `
    <section aria-labelledby="recommendations-heading">
      <h2 id="recommendations-heading" tabindex="-1">3. Recommendations</h2>
      @if (workspace.answerOutdated()) {
        <div class="notice">
          <p>You have changed the briefing or priorities since this was written. Follow-up questions still use the earlier version.</p>
          <button type="button" [disabled]="!workspace.canGenerate() || workspace.generating()" (click)="workspace.generate()">
            Write new recommendations
          </button>
        </div>
      }

      @for (turn of workspace.turns(); track turn.id) {
        <app-answer
          [turn]="turn" [first]="$first" (stop)="workspace.stop()"
          (retry)="$last && workspace.retryLastTurn()"
        />
      }

      @if (workspace.canFollowUp()) {
        <form (submit)="ask($event, question)">
          <label for="question">Ask a follow-up question</label>
          <div class="ask">
            <input id="question" type="text" maxlength="1000" autocomplete="off" #question />
            <button type="submit" class="primary">Ask</button>
          </div>
        </form>
      }
    </section>
  `,
})
export class RecommendationsStep {
  protected readonly workspace = inject(Workspace);

  protected ask(event: Event, box: HTMLInputElement): void {
    event.preventDefault();
    if (box.value.trim() === '') return;
    void this.workspace.followUp(box.value);
  }
}
