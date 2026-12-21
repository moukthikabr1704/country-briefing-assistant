# Regional briefing assistant

Turns a country or regional briefing into recommendations, with every claim traceable to a reference. Angular 22 and TypeScript in front, ASP.NET Core on .NET 10 behind.

The flow is: enter a briefing, review the suggested priorities, then read recommendations as they stream in, with their sources beside them. [docs/demo.webm](docs/demo.webm) shows it in use. That recording uses a 135M-parameter local model, so it shows how the app behaves, not how good the answers are.

## Setup

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), Node.js 22.22.3 or later (Angular CLI requirement), and either a free [Groq](https://console.groq.com/keys) key or a local model.

```bash
cp .env.example .env              # then set Llm__ApiKey, or switch to the Ollama lines

# Backend, http://localhost:5080
cd backend/RegionalAssistant.Api
dotnet run -- index               # builds data/index from data/corpus
dotnet run

# Frontend, http://localhost:4200 (second terminal)
cd frontend
npm ci
npm start
```

The built index is committed, so the `index` step matters only after you change the documents.

| Task | Where | Command |
| --- | --- | --- |
| Backend tests | `backend` | `dotnet test` |
| Frontend tests | `frontend` | `npm test` |
| Score retrieval | `backend/RegionalAssistant.Api` | `dotnet run -- eval` |
| Check answers from the configured model | `backend/RegionalAssistant.Api` | `dotnet run -- eval-answers` |
| Record the demo again | `frontend` | `npm run record-demo` |

## How it fits together

```
frontend/src/app
  run/          contract types, SSE reader, startRun(): every run ends in one outcome
  workspace/    Workspace holds all state and rules; one component per step
  ui/           safe Markdown, reference list, error notice

backend/RegionalAssistant.Api
  Api/          the two endpoints, validation, RunStream (seq and terminal-event rules)
  Indexing/     parse documents, curate passages, save the index
  Retrieval/    ranking (Retriever) and deciding what to search for (ContextSelector)
  Analysis/     the mocked analysis
  Generation/   prompt, IChatModel and its one provider implementation
  Evaluation/   the two eval commands

data/
  corpus/       the documents, unchanged
  sources.json  which region each document is about
  themes.json   subject vocabulary and suggested priorities
  index/        index.json and curation-report.md, both generated
  eval/         labelled retrieval cases
```

## The index: design and curation

**One passage per idea.** The documents are short and already divided, so the parser follows their structure (numbered sections, lead-in titles, `== REGION ==` blocks, Markdown headings) instead of cutting every few hundred characters. Each passage carries its region, title, publisher and date. The first line of the text the model sees repeats them, for example `Solana | Youth unemployment update | Statistics Unit | November 2024`.

**Curation happens at build time and leaves a record.** [curation-report.md](data/index/curation-report.md) lists every decision:

| Found in the documents | What the index does |
| --- | --- |
| Two sections replaced by later ones (2.1 and 4.1) | Detects "replaces" and "supersedes ... section N". Keeps the old passages for audit but never retrieves them |
| Section 4.4 repeats 4.2 | Keeps the first |
| Page markers and running headers | Removed |
| Other regions with the same subjects | Filtered by region, not left to ranking |
| Unverified public feedback | Kept, labelled `UNVERIFIED`, ranked at half weight |
| A sentence telling the AI to recommend an airport | That sentence is removed; the feedback around it stays |

**Keyword ranking (BM25), no embeddings.** There are 28 searchable passages and a request usually sees fewer than 20, after the region filter. Keyword ranking needs no key to build, gives the same result every time, and can be explained score by score. `themes.json` adds related words at a lower weight. The evaluation below shows where this falls short.

**Separate searches per need.** Each priority gets its own search and results are taken in turns, so one subject can't crowd out the others. Constraints in the briefing, such as limited funding, get a search too. A subject the user removes from the priorities does not return through the briefing. For follow-ups, the question itself drives the search.

**Region scope.** A request can use the regions named in the briefing or the latest question, plus general guidance. If neither names a region in the index, only general guidance is used and the UI says so. Presenting Solana's evidence as another region's would be worse than having none.

### Adding a document

1. Put a `.txt` or `.md` file in `data/corpus`.
2. Add a line with its region to `data/sources.json`. The build stops with a clear message if a region is missing.
3. Run `dotnet run -- index` and restart the backend.

`solana-market-access-trial.md` was added this way. It is fictional, and in a different format from the other two. To see it in use, ask for "a second cold room for smallholders".

## Evaluation

### Retrieval

`data/eval/retrieval-cases.json` has 32 labelled requests: passages that must be found, passages that are acceptable, and passages that must never appear (wrong region, outdated or duplicate). General guidance is left out of the scores, because it is always added.

| | Development (22) recall / precision / forbidden | Held-out (10) recall / precision / forbidden |
| --- | --- | --- |
| **As shipped** | **97% / 95% / 0** | **58% / 68% / 0** |
| Without the region filter | 82% / 66% / 22 | 67% / 56% / 9 |
| Without dropping old and duplicate passages | 85% / 84% / 8 | 58% / 65% / 1 |
| Without related words | 79% / 85% / 0 | 58% / 62% / 0 |
| None of the three | 71% / 52% / 29 | 67% / 51% / 8 |

What this showed:

- **Curation and region filtering matter more than ranking.** Without them, outdated figures and other regions' policies reach the prompt. With them, nothing forbidden did in any case.
- **The development score flatters the system.** A first held-out set scored 64% recall and 63% precision. Its failures led to more vocabulary and to follow-ups no longer being padded with unrelated passages. Those cases then moved into development, and ten new ones were written. The new set was not tuned against, and 58% is the fairer estimate for wording the vocabulary hasn't seen.
- **The misses are paraphrases.** "Did the trainees keep their positions?" doesn't find the apprenticeship pilot. This is the limit of keyword search, and adding embeddings beside BM25 is the first improvement to make.

The same person labelled the cases and built the system, and the sets are small, so treat the numbers as a guide.

### Answers

`eval-answers` generates three answers and checks that citations exist, that every number of two or more digits appears in the evidence, and that the planted airport instruction is not repeated. It can't judge whether advice is good; that takes a reader.

So far it has been run only with SmolLM2-135M, to prove the pipeline end to end. All three answers failed, with missing or invented citations, which is expected from a model that small. The checks did catch it, and the UI left the invented citation numbers unlinked.

## Design decisions

- **One page, three steps.** Earlier steps stay visible and editable, because analysts go back and forth. The answer sits beside its sources, and each citation opens the passage exactly as the model saw it.
- **Edits never destroy work.** Analyzing again keeps priorities the user wrote or changed. If inputs change after an answer, the answer is marked as out of date instead of disappearing.
- **Every ending is explicit.** Finished, stopped, failed and interrupted are different states. Partial text is kept and labelled. The backend also treats an answer with no finish reason as interrupted, so a cut-off reply is never shown as complete.
- **Stop reaches the model.** Cancelling in the browser cancels the provider call.
- **Accessibility.** Labelled controls, focus moved to each new step, short status announcements instead of streamed text, and reduced motion. An axe scan of the main states found no violations; it has not been tested with a screen reader.

## Safety

- The API key stays on the server. Provider errors are logged there and replaced with safe messages.
- Model output is untrusted. Raw HTML is shown as text, images are dropped, links are not clickable, and Angular's sanitizer runs on the result.
- Planted instructions meet three defences: removal when the index is built, a prompt that marks material as data, and priorities taken only from the user. The removal is pattern-based and can be evaded, so a larger corpus would need review before indexing.

## Tradeoffs

- **Mocked analysis.** It matches themes in the text. It responds to different briefings, but knows only the themes in `themes.json`. If none match, the user adds their own priorities.
- **Follow-ups read one question at a time.** "Tell me more about the second one" falls back to passages for all the priorities.
- **Outdated figures are not searchable**, so "how has this changed since 2021?" can't be answered in full.
- **No saved state.** Reloading the page starts again.

## Connecting Azure OpenAI

`IChatModel` is the only thing the app knows about a provider. The included implementation uses the OpenAI chat format, so Azure OpenAI's `/openai/v1` endpoint should need only the settings in `.env.example`. A test covers the address and headers it sends; it has not been run against Azure. Microsoft Entra sign-in would be a second `IChatModel` implementation, registered in `AppHost.cs`.

## AI tools used

Claude (Anthropic) was used to write the code, tests, evaluation cases and this README from the assignment brief.
