# test-tiers note (2026-12-28, agent test-tiers-0415, stopped at the context cap)

## Done (WIP commit, NOT run as a gate)
- tools/test/tiers.py: budgets (240/900 s), MEDIUM_EVERY=6, UP (moved out of merge), core + areas of merge.
- check.py: tiers merge/medium/mega (fast=merge, nightly=mega); merge lines "sim key"/"client key"/"soak lean";
  full suites + soak + replays + coverage in medium/mega; over-budget note with the slowest tests.
- receipt.py: receipt has a tier; push needs mega; 7th merge refused after 6 with no medium (counted since tiers.py exists).
- Only `check.py merge --list` tried after the edit.

## Left, in order
1. test_check.py: update to the new tier names / line names (its old failures are expected). Add: every tests/*.csproj
   runs whole (or complementary filters) in mega; every name in tiers.py (areas, core, UP) exists in the tests;
   budget_note; merges_since_medium + the hook refusal; push needs mega.
2. Write tests/Rts.Sim.Tests/LeanBlueprintSpawnTests.cs (named in tiers.py "blueprints", does NOT exist yet): TestWorld.Flat,
   spawn every tech>=2 land/air/structure blueprint in one world, 20 ticks, all alive; show it fails when spawn breaks.
   Stands for UpgradeTests.EveryTechBlueprintSpawnsComplete... (~50 s).
   "soak lean" (2 games, 8 min, 1 and 4 threads) stands for the 16x2 soak: show it fails (hash split) once.
3. Run merge under `flock -o /run/media/marco/RTSe3D/RTS/.claude/heavy-test.lock`; report wall; check the key filters
   match tests (counts) and move to UP what is slow. Then medium (or take it from test-select's full gate summary,
   .claude/gate.log there, which is medium plus the arch review).
4. docs/test-runs/last.txt: rename nightly rows to mega, drop fast rows.
5. Docs: DEV_GUIDE "Tests" (table, hooks; push = mega), COMMANDS.md line 9, CLAUDE.md tier line, WORKFLOW decisions +
   step "medium every 6 merges, mega at the end of a track", architecture/tools.md "Test tiers" (+ line 213),
   tools/agents/merge-check.sh comment; arch.py check.

## Since (coordinator)
- owner/test-select is merged into main (5c466275): merge main into this branch first.
- Measurements: table in tools/test/tiers.py comments; no merge / medium wall time measured by this agent.
  Earlier sim suite 821 s of test time (4 shards), client alone 508 s, coverage 184 s, sim line 266 s, net 82-113 s.

## Agent test-tiers-2 (2026-12-28)
Done: main merged; items 1-2 (100 tools tests pass; lean spawn test 0.5 s, shown red both ways). The receipt failures were
the test repo not copying tiers.py, not defects. Next: measure merge --all and medium, then docs.
Items 3-5 done: merge --all 2:16 green, soak lean shown red, docs committed (94f6b5c7). Left: medium run (--record), commit last.txt.
