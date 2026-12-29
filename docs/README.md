# Project documentation — start here

All durable knowledge about this project lives in this folder: how the game works, what has been done, what comes
next, how the AI team works, what was learned on the way. Nothing important may live only in an agent's private
memory, in a scratch folder or in a chat. If it would help the next person (the owner, a new agent, the next
orchestrator session), it belongs here.

## The documents

| File | Answers | Read it when |
|---|---|---|
| [ROADMAP.md](ROADMAP.md) | The current state only: next steps, waves at a glance, open "later" items. The plan and the state of each module: [ROADMAP2.md](ROADMAP2.md). | Always first. |
| [COMMANDS.md](COMMANDS.md) | Every command and command-line flag, by section. | Grep the flag or read one section; the daily commands are in CLAUDE.md. |
| [ROADMAP2.md](ROADMAP2.md) + [roadmap2/](roadmap2/) | The plan after wave 12 (owner, 2026-11-16): toward Supreme Commander in technique, beauty and completeness. The map: goal, the AI decision (since 2026-12-24: no AI development), 75 modules ordered in waves 13-22, what the model library and tracks C and R do in their place, who owns what where tracks meet, targets, decisions taken, questions for the owner. One file per track (visuals, mechanics, units, interface and audio, engine, AI and tests): the audit of `main` and the specification of each module. Track C (the owner's CAD models in the game, owner session 2026-12-16) and track R (render core, the drawing part of the custom engine, owner session 2026-12-22) run outside the waves. | Before planning or briefing a module of waves 13-22 or of tracks C and R; when the owner asks what comes next and why in that order. |
| [ARCHITECTURE.md](ARCHITECTURE.md) + [architecture/](architecture/) | How the code works, on levels. The map (one page): projects, threads, tick pipeline, contracts between areas, which area file covers which code. One file per area: its contracts first, then each system. Generated indexes: every source file, its types, enum values and summary. Kept true by checks and a commit hook (ARCHITECTURE "Keeping these docs true"). | Read the map whole before changing code, then the area files of the code you touch. |
| [HISTORY.md](HISTORY.md) | Each development wave: what each agent was asked to build (the briefs of the current wave) and what it delivered: features, how to try them, tests, measured numbers, known issues at merge time. | To see what is being built now, where a feature came from, or what was already tried. |
| [WORKFLOW.md](WORKFLOW.md) | How the project is built by AI agents: owner decisions, orchestrator, waves, worktrees, merges, context limits, usage limits, how to resume. | If you orchestrate agents, or want to know how the work is organized. |
| [AGENT_RULES.md](AGENT_RULES.md) | The rules block that goes into every agent prompt. | When writing an agent prompt. |
| [CAD_MOTION.md](CAD_MOTION.md) | How a CAD model goes from its shape to its motion: what is declared, what is inferred, the motion checks and what to do when one fails (track C). | Before bringing in or correcting a CAD model. |
| [DEV_GUIDE.md](DEV_GUIDE.md) | Practical know-how: building/testing when agents share a worktree, shell quirks, sim pitfalls learned the hard way, perf checks and reference numbers, the tools in `tools/`. | Before your first build in a worktree; when something behaves strangely. |
| [AI_TUNING.md](AI_TUNING.md) | How the skirmish AI is measured (hundreds of headless games), the standard test matrices, and every tuning result so far. | Before touching the AI or game balance. |
| [research/](research/README.md) | The technical documentation: papers, talks and web references (35 PDFs: pathing, crowds, lockstep determinism, skirmish AI, terrain LOD) with a "why it matters here" line each, plus [EXTERNAL.md](research/EXTERNAL.md): reference source code (BAR, FAF, OpenRA), tools and Claude Code skills reviewed, with verdicts. Agents go in through [research/INDEX.md](research/INDEX.md): topic → paper pages and BAR / Recoil files ([PAPERS_INDEX.md](research/PAPERS_INDEX.md), [BAR_INDEX.md](research/BAR_INDEX.md)). | Before designing something new (WORKFLOW "Lifecycle of a wave" step 1); when asked "how does another RTS do this". |
| [LESSONS_INDEX.md](LESSONS_INDEX.md) | (In Italian) The lessons of LESSONS.org grouped by situation ("stai per..." → section), one line each. | Before writing code: the sections of your situation. The full story of one lesson: grep its title in LESSONS.org. |
| [LESSONS.org](LESSONS.org) | (Org mode, in Italian) The design and architecture errors made so far, in order, each with the solution that held and its commit. | One lesson at a time, from the index. |

The repo root has [CLAUDE.md](../CLAUDE.md): commands and the hard rules every agent must follow. It is loaded
automatically into every agent session, so it stays short and points here.

## Reading order

- **Owner**: this page → ROADMAP "NEXT STEPS" → HISTORY (latest wave) → WORKFLOW "Owner decisions".
- **New agent working on one area**: CLAUDE.md → ROADMAP → ARCHITECTURE (the map) → the architecture/ files of the
  areas you change →
  DEV_GUIDE. AI agents also read AI_TUNING.
- **Orchestrator (a new session)**: CLAUDE.md → ROADMAP "NEXT STEPS" → WORKFLOW (especially "Resuming") →
  AGENT_RULES; from wave 13 also ROADMAP2 (the wave in progress) and the track file of each module to brief; when planning something new, research/INDEX.md.

## Where new knowledge goes

Put each thing in exactly one place and link to it from elsewhere. Don't copy the same text into several files.

| Kind of knowledge | Goes in |
|---|---|
| Current state, next steps, todo items, "later" follow-ups | ROADMAP.md |
| The plan of waves 13-22: a module moved, cut or added, a change of scope, an answer of the owner to its questions | ROADMAP2.md ("Changes to the plan", the wave tables) and the module's section in `roadmap2/track-*.md` |
| How a system works, its data, its contract with other modules | `architecture/<area>.md`: the section of that system, its contracts in the list at the top. The map ARCHITECTURE.md only for projects, threads, pipeline, contracts between areas and the areas table. Never a new section per wave. |
| An agent's brief, what it delivered, numbers measured at merge time, known issues at merge time | HISTORY.md (one section per agent) |
| A decision by the owner, a change to how agents work | WORKFLOW.md |
| Rules every agent prompt must contain | AGENT_RULES.md |
| A pitfall, a tool, a build trick, a reference benchmark number | DEV_GUIDE.md |
| AI/balance experiments and their results | AI_TUNING.md |
| A paper, talk, article, reference game/engine, tool or skill found outside the project (and the verdict on it) | `research/` (README.md for documents, EXTERNAL.md for code, tools, skills; its pages and files also into INDEX.md, PAPERS_INDEX.md or BAR_INDEX.md) |
| The last recorded run of each test tier (result, wall time, value per line) | `test-runs/last.txt` (written by `tools/test/check.py --record`, DEV_GUIDE "Tests") |
| A command or a hard rule every agent needs at all times | CLAUDE.md (keep it short) |

What stays out of `docs/`: transient working notes, such as an agent's handoff note
(`<worktree>/.claude/handoff.md`), agent ids, raw logs and screenshots. When a piece of work ends, the lasting parts
of those notes move here.
