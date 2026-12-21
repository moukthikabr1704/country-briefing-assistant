/** The assignment's API contract, as types. */

export interface Priority {
  id: string;
  text: string;
}

export interface Reference {
  id: string;
  source: string;
  text: string;
}

export interface Message {
  role: 'user' | 'assistant';
  content: string;
}

export interface RunError {
  code: string;
  message: string;
  retryable: boolean;
}

interface Payloads {
  'step.started': { stepId: string; label: string };
  'step.completed': { stepId: string; summary: string };
  'references.selected': { references: Reference[] };
  'priorities.proposed': { priorities: Priority[] };
  'response.delta': { text: string };
  'run.completed': Record<string, never>;
  'run.failed': RunError;
}

export type RunEvent = {
  [T in keyof Payloads]: { runId: string; seq: number; type: T; payload: Payloads[T] };
}[keyof Payloads];
