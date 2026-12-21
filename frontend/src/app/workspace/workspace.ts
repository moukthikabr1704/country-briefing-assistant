import { Injectable, computed, signal } from '@angular/core';
import { Message, Priority, Reference, RunError, RunEvent } from '../run/contract';
import { RunOutcome, startRun } from '../run/run-client';

export type RunStatus = 'running' | 'completed' | 'stopped' | 'failed';

export interface Step {
  id: string;
  label: string;
  summary?: string;
}

export interface Analysis {
  briefing: string;
  status: RunStatus;
  steps: Step[];
  references: Reference[];
  error?: RunError;
}

/** `fromUser` marks items the user wrote or edited, which a new analysis must not overwrite. */
export interface DraftPriority extends Priority {
  fromUser: boolean;
}

export interface Turn {
  id: number;
  question: string;
  status: RunStatus;
  text: string;
  references: Reference[];
  error?: RunError;
}

/** What an answer was based on. Follow-ups reuse it, so the conversation stays about one set of inputs. */
interface Inputs {
  briefing: string;
  priorities: Priority[];
}

export const MAX_PRIORITIES = 10;
const FIRST_REQUEST = 'Write recommendations for the approved priorities.';
const PAINT_INTERVAL_MS = 50;

/** All state and rules of the three-step flow. At most one run is active at a time. */
@Injectable({ providedIn: 'root' })
export class Workspace {
  readonly briefing = signal('');
  readonly analysis = signal<Analysis | null>(null);
  readonly priorities = signal<DraftPriority[]>([]);
  readonly turns = signal<Turn[]>([]);
  private readonly inputs = signal<Inputs | null>(null);

  readonly analyzing = computed(() => this.analysis()?.status === 'running');
  readonly generating = computed(() => this.turns().at(-1)?.status === 'running');
  readonly reviewing = computed(() => this.priorities().length > 0 || this.analysis()?.status === 'completed');

  readonly canAnalyze = computed(() => this.briefing().trim() !== '');
  readonly canGenerate = computed(
    () =>
      !this.analyzing() &&
      this.canAnalyze() &&
      this.priorities().length > 0 &&
      this.priorities().every((p) => p.text.trim() !== ''),
  );
  readonly canFollowUp = computed(() => {
    const last = this.turns().at(-1);
    return !this.analyzing() && !!last && last.status !== 'running' && this.turns().some((t) => t.text !== '');
  });

  /** The briefing was edited after the priorities were suggested. */
  readonly prioritiesOutdated = computed(() => {
    const analysis = this.analysis();
    return analysis?.status === 'completed' && analysis.briefing !== this.briefing().trim();
  });

  /** The briefing or priorities were edited after the recommendations were written. */
  readonly answerOutdated = computed(() => {
    const used = this.inputs();
    return (
      !!used && this.turns().length > 0 &&
      (used.briefing !== this.briefing().trim() || textOf(used.priorities) !== textOf(this.priorities()))
    );
  });

  private active: AbortController | null = null;

  async analyze(): Promise<void> {
    if (!this.canAnalyze()) return;
    const stop = this.beginRun();
    const briefing = this.briefing().trim();
    this.analysis.set({ briefing, status: 'running', steps: [], references: [] });

    let proposed: Priority[] | null = null;
    const update = (change: (a: Analysis) => Partial<Analysis>) => {
      if (this.active === stop) this.analysis.update((a) => a && { ...a, ...change(a) });
    };

    const outcome = await startRun('/api/analyze', { briefing }, stop.signal, (event) => {
      switch (event.type) {
        case 'step.started':
          update((a) => ({ steps: [...a.steps, { id: event.payload.stepId, label: event.payload.label }] }));
          break;
        case 'step.completed':
          update((a) => ({
            steps: a.steps.map((s) => (s.id === event.payload.stepId ? { ...s, summary: event.payload.summary } : s)),
          }));
          break;
        case 'references.selected':
          update(() => ({ references: event.payload.references }));
          break;
        case 'priorities.proposed':
          proposed = event.payload.priorities;
          break;
      }
    });

    if (this.active !== stop) return;
    // Suggestions are applied only once the run completes, so a failed run leaves the list as it was.
    if (outcome.status === 'completed' && proposed) this.suggest(proposed);
    update(() => ended(outcome));
  }

  async generate(): Promise<void> {
    if (!this.canGenerate()) return;
    this.inputs.set({
      briefing: this.briefing().trim(),
      priorities: this.priorities().map(({ id, text }) => ({ id, text: text.trim() })),
    });
    this.turns.set([]);
    await this.runTurn(FIRST_REQUEST);
  }

  async followUp(question: string): Promise<void> {
    if (!this.canFollowUp() || question.trim() === '') return;
    await this.runTurn(question.trim());
  }

  /** Runs the last request again with the same inputs, replacing whatever it produced. */
  async retryLastTurn(): Promise<void> {
    const last = this.turns().at(-1);
    if (!last || last.status === 'running') return;
    this.turns.update((turns) => turns.slice(0, -1));
    await this.runTurn(last.question);
  }

  stop(): void {
    this.active?.abort();
  }

  editPriority(id: string, text: string): void {
    this.priorities.update((all) => all.map((p) => (p.id === id ? { ...p, text, fromUser: true } : p)));
  }

  addPriority(): string {
    const id = `own-${nextId()}`;
    this.priorities.update((all) => [...all, { id, text: '', fromUser: true }]);
    return id;
  }

  removePriority(id: string): void {
    this.priorities.update((all) => all.filter((p) => p.id !== id));
  }

  movePriority(id: string, by: -1 | 1): void {
    this.priorities.update((all) => {
      const from = all.findIndex((p) => p.id === id);
      const to = from + by;
      if (from < 0 || to < 0 || to >= all.length) return all;
      const next = [...all];
      [next[from], next[to]] = [next[to], next[from]];
      return next;
    });
  }

  private suggest(proposed: Priority[]): void {
    const kept = this.priorities().filter((p) => p.fromUser);
    const fresh = proposed
      .filter((p) => !kept.some((k) => k.id === p.id))
      .map((p) => ({ ...p, fromUser: false }));
    this.priorities.set([...kept, ...fresh].slice(0, MAX_PRIORITIES));
  }

  private async runTurn(question: string): Promise<void> {
    const inputs = this.inputs();
    if (!inputs) return;
    const stop = this.beginRun();
    const messages: Message[] = [...this.history(), { role: 'user', content: question }];
    const id = nextId();
    this.turns.update((turns) => [...turns, { id, question, status: 'running', text: '', references: [] }]);

    const update = (change: (t: Turn) => Partial<Turn>) =>
      this.turns.update((turns) => turns.map((t) => (t.id === id ? { ...t, ...change(t) } : t)));

    // Fast models send hundreds of deltas a second. Painting them in batches keeps the page responsive.
    let waiting = '';
    let timer: ReturnType<typeof setTimeout> | undefined;
    const paint = () => {
      timer = undefined;
      const text = waiting;
      waiting = '';
      if (text) update((t) => ({ text: t.text + text }));
    };

    const outcome = await startRun('/api/generate', { ...inputs, messages }, stop.signal, (event: RunEvent) => {
      if (event.type === 'references.selected') update(() => ({ references: event.payload.references }));
      if (event.type === 'response.delta') {
        waiting += event.payload.text;
        timer ??= setTimeout(paint, PAINT_INTERVAL_MS);
      }
    });

    clearTimeout(timer);
    paint();
    update(() => ended(outcome));
  }

  /** Earlier turns that produced text. A turn that failed with nothing to show would only confuse the model. */
  private history(): Message[] {
    return this.turns()
      .filter((t) => t.text !== '')
      .flatMap((t): Message[] => [
        { role: 'user', content: t.question },
        { role: 'assistant', content: t.text },
      ]);
  }

  private beginRun(): AbortController {
    this.active?.abort();
    this.analysis.update((a) => (a?.status === 'running' ? { ...a, status: 'stopped' } : a));
    return (this.active = new AbortController());
  }
}

function ended(outcome: RunOutcome): { status: RunStatus; error?: RunError } {
  return { status: outcome.status, error: outcome.status === 'failed' ? outcome.error : undefined };
}

function textOf(priorities: Priority[]): string {
  return JSON.stringify(priorities.map((p) => p.text.trim()));
}

let lastId = 0;
function nextId(): number {
  return ++lastId;
}
