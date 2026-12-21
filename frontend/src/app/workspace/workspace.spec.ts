import { beforeEach, describe, expect, it } from 'vitest';
import { FakeServer, settle } from '../testing/fake-server';
import { Workspace } from './workspace';

describe('Workspace', () => {
  let server: FakeServer;
  let workspace: Workspace;
  const lastTurn = () => workspace.turns().at(-1)!;

  beforeEach(() => {
    server = new FakeServer();
    workspace = new Workspace();
    workspace.briefing.set('Solana floods.');
  });

  async function analyzed(...texts: string[]) {
    void workspace.analyze();
    await settle();
    await server.last.send('priorities.proposed', { priorities: texts.map((text) => ({ id: text.toLowerCase(), text })) });
    await server.last.send('run.completed');
  }

  async function answered(text: string) {
    await server.last.send('response.delta', { text });
    await server.last.send('run.completed');
  }

  it('keeps priorities the user edited or added when the briefing is analyzed again', async () => {
    await analyzed('Roads', 'Floods');
    workspace.editPriority('roads', 'Fix R7 first');
    const own = workspace.addPriority();
    workspace.editPriority(own, 'Clinics');

    await analyzed('Roads', 'Jobs');

    expect(workspace.priorities().map((p) => p.text)).toEqual(['Fix R7 first', 'Clinics', 'Jobs']);
  });

  it('leaves priorities alone when a new analysis fails partway', async () => {
    await analyzed('Roads');
    void workspace.analyze();
    await settle();
    await server.last.send('priorities.proposed', { priorities: [] });
    await server.last.drop();

    expect(workspace.analysis()?.error?.code).toBe('interrupted');
    expect(workspace.priorities().map((p) => p.text)).toEqual(['Roads']);
  });

  it('sends the approved text and ignores events after the end, out of order, or from another run', async () => {
    await analyzed('Roads');
    workspace.editPriority('roads', '  Fix R7 first ');
    void workspace.generate();
    await settle();
    expect(server.last.body.priorities).toEqual([{ id: 'roads', text: 'Fix R7 first' }]);

    await server.last.send('response.delta', { text: 'Good' });
    await server.last.send('response.delta', { text: ' stale' }, { seq: 1 });
    await server.last.send('response.delta', { text: ' other' }, { runId: 'someone-else' });
    await server.last.send('run.completed');
    await server.last.send('response.delta', { text: ' late' }).catch(() => undefined);

    expect(lastTurn()).toMatchObject({ status: 'completed', text: 'Good' });
  });

  it('keeps partial text when stopped, then retries the same request from scratch with a new run id', async () => {
    await analyzed('Roads');
    void workspace.generate();
    await settle();
    await server.last.send('response.delta', { text: 'Half' });
    workspace.stop();
    await settle();
    expect(lastTurn()).toMatchObject({ status: 'stopped', text: 'Half', error: undefined });

    const first = server.last.body;
    void workspace.retryLastTurn();
    await settle();
    expect(server.last.body.runId).not.toBe(first.runId);
    expect(server.last.body.messages).toEqual(first.messages);
    await answered('Whole');
    expect(workspace.turns().map((t) => t.text)).toEqual(['Whole']);
  });

  it('reports a connection that closes early as interrupted, not finished', async () => {
    await analyzed('Roads');
    void workspace.generate();
    await settle();
    await server.last.send('response.delta', { text: 'Half' });
    await server.last.drop();
    expect(lastTurn()).toMatchObject({ status: 'failed', text: 'Half', error: { code: 'interrupted', retryable: true } });
  });

  it('marks an answer outdated after an edit, while follow-ups keep its original inputs', async () => {
    await analyzed('Roads');
    void workspace.generate();
    await settle();
    await answered('Fix culverts [1].');
    expect(workspace.answerOutdated()).toBe(false);

    workspace.editPriority('roads', 'Something else');
    expect(workspace.answerOutdated()).toBe(true);

    void workspace.followUp('Why?');
    await settle();
    expect(server.last.body.priorities[0].text).toBe('Roads');
    expect(server.last.body.messages.map((m: { role: string }) => m.role)).toEqual(['user', 'assistant', 'user']);
  });

  it('stops the running request when another starts', async () => {
    await analyzed('Roads');
    void workspace.generate();
    await settle();
    void workspace.analyze();
    await settle();
    expect(lastTurn().status).toBe('stopped');
    expect(workspace.analyzing()).toBe(true);
  });
});
