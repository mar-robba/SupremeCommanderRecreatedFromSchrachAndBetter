# How the project is built (owner + orchestrator + agents)

The owner does not write code. Everything is written by Claude agents. One Claude session, the **orchestrator**,
plans the work, writes the agent prompts, starts the agents, merges their branches and checks the result. Each
**agent** owns one module (e.g. "naval", "save/load"), cut to the size of one agent, and works in its own git
worktree. It starts **sub-agents** only for separable content with a written contract ("Sub-agents").

This file is the process. The state of the work is in [ROADMAP.md](ROADMAP.md), what was delivered is in
[HISTORY.md](HISTORY.md), and the rules every agent gets are in [AGENT_RULES.md](AGENT_RULES.md).

## Owner decisions

These are the owner's instructions so far. They are binding. Add new ones here, with the date.

| Date | Decision |
|---|---|
| 2026-10-10 | Build a large-scale, multithreaded RTS like Supreme Commander 1. The owner doesn't code: AI agents build everything. The orchestrator may start as many agents as it needs (since 2026-11-10: at most 2 at a time; since 2026-12-22: 2 for each orchestrator). When the orchestrator's context gets full, continue in a new session. |
| 2026-10-10 | **Lifted on 2026-11-18 (the row of that date).** It was: No new system toolchains (the owner refused a rustup install). The project uses the installed .NET 10 SDK. NuGet packages are fine. If a system package is really needed, ask first (the owner can run `! sudo apt install ...`). Also CLAUDE.md hard rule 8. |
| 2026-10-12 | Hard limit: **300k tokens of context per agent** (quality drops with very large contexts). See "Context limits and handoffs". |
| 2026-10-12 | Agents may start their own sub-agents (rules in AGENT_RULES.md). Since 2026-11-10: only for separable content. |
| 2026-10-12 | "Giudica contando che tutto deve essere fatto": everything must be done. The orchestrator chooses the next waves itself, aiming at the full SupCom feature set. |
| 2026-10-14 | The owner restarts the orchestrator at about 200k context, so the orchestrator keeps its own context lean and prepares its handoff (ROADMAP "NEXT STEPS") early. |
| 2026-10-14 | All durable documentation goes in `docs/`, organized (see [README.md](README.md)), never only in the agents' private memory. Only small transient working notes stay private. |
| 2026-10-15 | The owner clarified that they *can* install and uninstall software on this machine (the earlier "not technical" was not accurate). System packages and toolchains still need the owner's OK first: the orchestrator asks, and the owner installs (lifted on 2026-11-18). The owner asked whether Rust would have been a better choice than .NET for efficiency; the orchestrator's answer (stay on .NET: the sim uses ~4 % of its tick budget, the bottleneck is the GPU, a rewrite of ~53k lines would add no features; cross-machine float determinism is a risk in both languages and is handled in C#, see agent (o)). The owner read it and agreed to remove the question note from ARCHITECTURE.md. |
| 2026-10-15 | Track how many tokens go to each purpose, for this project only: (**removed 2026-12-22**) the token ledger in `docs/tokens/` is filled by project hooks; agents get a `[purpose]` tag in their description; sessions are tagged with `ledger.py tag`. |
| 2026-10-16 | Context cap lowered: **150k tokens per agent and sub-agent** (CHECKPOINT at ~130k). Every agent and sub-agent, when it finishes or stops, saves only the essentials of its work (done + commits, what is left, decisions/pitfalls) in a short note in its worktree (`.claude/handoff.md`, sub-agents `.claude/notes/<piece>.md`), so the work continues after a restart of the orchestrator. |
| 2026-10-16 | The 150k cap is the **default, not a fixed size**: before starting an agent or sub-agent, judge from the task's requirements how much splitting it across fresh agents would hurt the *result* (not the token cost); when it would hurt a lot, give that agent a proportionally higher cap (up to 300k). Keep evaluating how much the small-context approach harms the success of the work. See "Sizing an agent's context cap" and "Fragmentation: does a small cap hurt the result?". |
| 2026-10-23 | **Two factions are enough** (UEF + Cybran): don't create further factions (no Aeon/Seraphim). "Everything must be done" means the full feature set for these two. |
| 2026-11-10 | The owner asked for a judgment of these rules and approved its four changes ("effettua le modifiche consigliate"; "Review of the process rules (2026-11-10)"): (1) (**replaced on 2026-12-24: Sonnet at medium effort for all**) agents and sub-agents run on **Opus 5.5** (`model: "opus"` in every Agent call); Fable 5.2 only for the orchestrator and for pieces of class high or critical. (2) **One agent per module, no coordinator**: modules of about 1,500 lines, cap 200k; sub-agents only for separable content with a written contract (blueprints, models, tests). (3) **At most 2 agents at a time, sub-agents counted**, and no start when other sessions of the owner have already used part of the usage window (**changed on 2026-12-22: 2 for each orchestrator**, the row of that date). (4) LESSONS "Costi" is brought up to date **every 2-3 waves** or when the owner asks, not after every wave. |
| 2026-11-11 | **Lifted on 2026-11-16 (the row of that date).** It was: **Improving the AI is no longer a goal of the project** ("l'ai non deve essere più un obbiettivo del progetto, terremo quella già fatta"; then "mantieni la doc sulla ai soltanto togli dal programma l'obbiettivo di migliorarla"). The skirmish AI stays as merged in wave 5. Removed from ROADMAP: wave 9a, gap rows G30-G33, the "later: AI ..." lines. The AI docs (ARCHITECTURE "Skirmish AI", AI_TUNING) stay unchanged. Agents plan no AI work and write no "later: AI uses X" lines; the AI only has to keep working (AI tests, the reference match at every merge). |
| 2026-11-12 | **Replaced on 2026-12-24 (the row of that date).** It was: **Cheaper models for trivial tasks** ("i sotto se il compito è molto banale non c'è bisogno di usare opus 5.5 xhigh quando potresti usare modelli meno costosi come sonnet 5.5 etc"): an agent or sub-agent whose task is very simple runs on Sonnet 5.5 (`model: "sonnet"`) or another cheaper model, not on Opus 5.5 at xhigh effort. What counts as trivial is the orchestrator's reading: "Lifecycle of a wave" step 3. **Effort follows the task too** ("sforzo medio o alto è sempre a discrezione della complessità del compito"): the orchestrator (or the parent agent) picks the effort of each agent from the complexity of its task and passes it in the Agent call. |
| 2026-11-14 | **Owner decisions on the parked items**: interactive tutorial (G42), mod support (G44) and split screen (G21) cut. FA units (G13) and reconnect (G37) explained to the owner, then yes: planned, not started. |
| 2026-11-13 | **Answers to the "Questions for the owner" (Wave 6+ plan)**: campaign/story cut (G43), map editor cut (G29), Italian localization cut (G28, G25), online outside the LAN / relay server cut (G38, LAN only), release step: no further work. Voice announcer yes (G24, Wave 11), with pathing G12 + save migration G41 as the pair. Parked until asked: tutorial (G42), mod support (G44, estimate S-M), FA units (G13, after G1-G45), split screen / second monitor (G21, the owner asked what it means), reconnect (G37). |
| 2026-11-13 | **Voice announcer (G24, module 11b-1): the `espeak` voice, in Italian** ("usa espeak", then "e la lingua italiano", answers to the orchestrator's two questions: language, and `espeak` (already installed, robotic) or a neural voice that needs a download). The spoken lines are Italian; the on-screen texts stay English (localization was cut the same day). The voice files are generated once and committed, so the game needs no speech tool at run time. |
| 2026-11-15 | **Architecture docs on levels, kept true by tools** ("giudica se forse non è meglio aggiornare l'architettura attuale tenedo, in qualche maniera, una versione astratta del progetto ache su vari livelli così da distaccarsi da dover dedurre da ciò che è maggiormente particolare: il codice"; after the orchestrator's judgment: "procedi, inoltre considera che mantenere la documentazione aggiornata e che non si discosti da ciò che viene fatto nel codice è importante fai di modo che nessun agente possa fare modifiche al codice che richiederebbero una modifica all'architettura e che non modifichi questultima"). ARCHITECTURE.md is now a one-page map (projects, threads, tick pipeline, cross-area contracts, the table of areas) and `docs/architecture/` has one file per area (its contracts first) plus indexes generated from the code. A git commit hook, a Claude Code hook and a test in every suite enforce the match (ARCHITECTURE "Keeping these docs true", DEV_GUIDE "Architecture docs gate"); the orchestrator reads `arch.py review` before every merge ("Lifecycle of a wave" step 6). |
| 2026-11-15 | **Technical documentation for new work** ("crea un indice per l'ai di tutta la documentazione tecnica di modo che sia facilmente usabile dall'ai e anche del codice di BAR e aggiungi una regola dell'orchestratore che dice che se vuole fare qualcosa di nuovo se vuole esiste la documentazione tecnica(o qualcosa del genere )"; then "documentazione tecnica vuole dire appunto le ricerche e i paper scarcati(quello che sta dentro docs/reserch ) quindi non la documentazione del codice scritto"). The technical documentation is the papers in `docs/research/papers/` and the BAR / Recoil source on the owner's disk. Its index for agents is [research/INDEX.md](research/INDEX.md) (topic → paper pages, BAR / Recoil files, our area doc), with [PAPERS_INDEX.md](research/PAPERS_INDEX.md) (every PDF section by section, with pages) and [BAR_INDEX.md](research/BAR_INDEX.md) (map of the BAR and Recoil code). The orchestrator may consult it when it plans something new ("Lifecycle of a wave" step 1); it is optional. |
| 2026-11-16 | **A second roadmap, toward Supreme Commander; the AI rule of 2026-11-11 is lifted** ("siccome l'attuale roadmap è giunta al termine ora devi fare una [roadmap] di un lavoro mastodontico, deve portare il progetto ad avvicinarsi quanto più possibile alla tecnica e bellezza e compiutezza di supreme commander, seguendo sempre le regole di sistema cioè niente altre fazione, valuta se l'ai ti possa servire per i test se si allora aggiungila al programma e togli la regola precedente che la vietava. [...] se trovi che tu sia capace di realizzare caratteristiche migliori di quelle che furono dentro supreme commander devi fare quelle e non seguire quello che sarebbe peggio se fosse come in supreme commander"). (1) The plan is [ROADMAP2.md](ROADMAP2.md) with one file per track in `roadmap2/`: 75 modules in waves 13-22 (74 before the owner's answers of the same day, next row); the yardsticks are technique, beauty and completeness; still two factions. (2) **Better than SupCom where we can**: a feature SupCom did worse is built the better way (ROADMAP2 section 11); questions the audits raised that this rule answers are recorded as decided in ROADMAP2 section 13, for the owner to overrule. (3) (**replaced on 2026-12-24: no AI development**) **The AI is back in the program**, after the judgment the owner asked for (ROADMAP2 section 3): AI matches stay a soak and integration check, coverage / scenario / fuzz instruments (A1-A3) test what the AI does not use, and the AI as an opponent returns (A8-A13) under this rule: **each AI module has an acceptance number fixed before it starts, one agent, at most 3 measuring rounds that read only the matrix summary; a module that misses its number is reverted or merged switched off, never handed to a successor.** The wave-5 AI stays as preset `Classic`. Modules outside A8-A13 still do not tune the AI; they only keep AI matches running. (4) For drafting the plan the owner allowed sub-agents up to Fable 5.2 at xhigh effort ("se per la stesura ti serve l'aiuto di sotto agenti anche di tipo fable 5.2 xhigt fai pure"); the six audits ran on Opus 5.5 at xhigh, inside the 200k cap. The models for building the modules stay as decided on 2026-11-10 and 2026-11-12. |
| 2026-11-16 | **Answers to the questions of Roadmap 2** ("le scelte vanno bene quelle di default, solo una cosa le mappe anche 80*80 devono essere"). (1) **81 km maps (4096 cells, SupCom's largest) are a full size of the game**, like 40 km; the draft left them to a decision at the end of the plan from measured numbers. Module E16 (81 km maps in the sim) was added and V14 widened to a streamed terrain for both sizes (ROADMAP2 "Changes to the plan"). (2) **The defaults of ROADMAP2 section 14 are now decisions**: the 60 FPS rule holds on the default preset, which may render at a lower internal resolution and sharpen (render scale 0.75 on the Radeon 780M); a contact sheet is made at every wave closing; no nightly timer on the machine, the orchestrator runs the nightly test tier at each wave closing; no Windows machine is planned, so mixed Linux / Windows LAN play stays marked "unverified"; the numbers-only table of FAF unit numbers is kept in `docs/balance/`; generated maps and the map pack may change with erosion and the new layouts (old saves keep loading); one free font file ships with the game. (3) The decisions of ROADMAP2 section 13 stand: FAF 3810 numbers, veterancy by mass, SupCom area damage, locked teams and Full Share, HQ and support factories, labelled AIx multipliers without map vision, realistic materials with a slightly stylised palette, SupCom-like default keys. |
| 2026-11-18 | **Agents may install software themselves** ("togli la regola dell'installazione, anche tu puoi decidere se installare roba"): the rows of 2026-10-10 and 2026-10-15 on toolchains are lifted; CLAUDE.md hard rule 8 now says agents decide, and write what they installed and why in DEV_GUIDE "Tools". |
| 2026-11-18 | **Partly lifted on 2026-12-16 (the row of that date).** **The goal is the game system, not perfect 3D models** ("l'obbiettivo del gioco non è avere modelli 3d perfetti ma il sistema di gioco in se"): models stay procedural in code (`UnitModels` / `MeshBuilder`); no Blender or CAD model pipeline. The 3D modelling skills the owner found were judged and not adopted (research/EXTERNAL.md "3c"). |
| 2026-11-25 | **No Windows run for now** ("per ora ingnoreremo l'esecuzione su windows", after the E12 merge): the run of the win-x64 package on a real Windows PC (DEV_GUIDE "Multiplayer checks", `--verify-golden` / `--verify-replay`) is parked; the Wine proxy of E12 stands as the cross-OS evidence. Do not plan it, ask for it or count it as open work until the owner brings it back. |
| 2026-11-28 | **Model graphics: a standard way, then done** ("per migliorare la grafica dei modelli 3d non ti chiedo di metterci troppo tempo, mettici tanto sforzo quanto ci metti per gli altri moduli, non ho bisogno che siano perfetti, cerca un modo un po standard poi fine non stare a farli uno per uno"): every module that improves the look of the 3D models (V5 parts and animation, V13 art direction, any later one) uses one generic rule per family of shapes (tanks, walkers, aircraft, factories, ...), never model-by-model tuning, and gets the effort of any other module: one screenshot per family, a part of a family that does not fit the generic rule is a follow-up, not extra work. Told to V5 agent 5 while it ran. |
| 2026-12-01 | **Camera zoom like BAR, as a setting** ("lo zoom ancora non mi convince guarda come è fatto quello di BAR e prendi spunto", then the choice "Scelta nelle Impostazioni"): V11 adds a BAR-style zoom (Recoil `SpringController`: the camera flies along the cursor ray, the point stays under the cursor, zoom out from the screen centre, 0.25 s tween per step, tilt independent of zoom on Ctrl + wheel down to near ground level) as the **default**, and keeps the recentre zoom (merged b38b04c) as a choice in Settings. |
| 2026-12-16 | **The owner's CAD models may enter the game, as data** (owner session: "devi fare il porting di questo tipo di modello nel gioco in particolare realizzalo per il carro armato come nuova entità giocabile. per ora concentrati solo sul porting, quindi non importa se fa laggare un botto"): the models of the owner's CAD library (`/run/media/marco/RTSe3D/modelli3dRTS`: a glTF of rigid pieces + a kinematic sheet of joints and clips) are read by the client at run time and animated on their joints; the hover tank comes first, as a playable unit. Plan: ROADMAP2 track C ([roadmap2/track-C-cad-models.md](roadmap2/track-C-cad-models.md)), outside the waves. Every other unit stays procedural (the 2026-11-18 row holds for them); performance is not a gate of track C until its module C7; the model repository is not edited without the owner's OK. |
| 2026-12-16 | **Agents must not run far past their context** (owner, track C: "si aggiorna di modo che non eccedano di troppo il contesto", after the first C2 brief carried the generic cap-20k numbers): every brief carries the Roadmap 2 practice of waves 13+ in the AGENT_RULES block itself: a 200k module agent CHECKPOINTs at **165k** (a 150k one at 130k), measures itself with `agent_ctx.py --self` **every 8 tool calls** and after every screenshot or big read, commits WIP after each step, reads files by line ranges; the orchestrator starts the context watcher at the CHECKPOINT (`agent_ctx.py --watch 165000 <id>=165000`) as soon as the agent starts and sends CHECKPOINT at once when it fires. |
| always | Talk to the owner in Italian. Code, comments and docs are in English. |
| 2026-12-22 | **A lighter process** (the owner approved the orchestrator's proposal; "tranne che per la documentazione astratta", which was analysed first and then, with a second yes, thinned: "What the architecture docs are worth" below): the token ledger is removed (hooks, tool, `docs/tokens/`, chapter "Costi", purpose tags in agent descriptions and commits); ROADMAP holds the current state only and resume notes live only in the handoff; each fact in one place; the merge diff is read by a review agent that answers in 20 lines; CLAUDE.md keeps the daily commands, the flags are in COMMANDS.md; claude.ai connectors off in this project; the lessons have an index by situation (LESSONS_INDEX). |
| 2026-12-22 | **2 agents for each orchestrator** ("cambia la regola 2 per ogni orchestratore"): every orchestrator session runs at most 2 agents at a time, its sub-agents and review agents counted; the agents of the owner's other sessions no longer count and no longer hold back a start. It was 2 in all, parallel sessions counted. What stays shared, the usage window and the machine: "Usage limits". |
| 2026-12-22 | **Track C is a method, not a unit** ("il fine di questa traccia e costruire codice generalizzato e il più automatico possibile o comunque anche protocolli teorici per portare un modello dalla propria forma in 3d artistica alla propria natura nel gioco ma sempre da un punto di vista di motion graphic e non iserirlo già dentro il gioco vero e proprio"; then "solo anche con caratteristiche tipo danno vita etc per poterne vedere una simulazione"): replaces "as a playable unit" in the row of 2026-12-16. Modules G1-G5 instead of C5-C8 (track C plan, section 0a); test values only on the stage and in the sandbox. |
| 2026-12-22 | **The engine stays our own and takes its ideas from Unreal and Unity; a large roadmap for its drawing part** ("dobbiamo fare un motore custom che si debba avvicinare il più possibile ai tecnicismi e ottimizzazioni di unreal engine o unity ma che sia fatto su misura per realizzare l'RTS su larghissima scala [...] fortemente orientata a prendere spunto dalle idee [di Unreal] o anche unity o quello più adatta (non reinventare la ruota [...])"; then "allora dobbiamo fare la roadmap molto grande e ragionata per la realizzazione di questo miglioramento al motore custo"): the plan is track R ([roadmap2/track-R-render-core.md](roadmap2/track-R-render-core.md)), outside the waves. Only the plan was asked for: no module of it starts without the owner's yes. |
| 2026-12-22 | **Merges without asking** ("ma non chiedere i permessi per unire le cose fallo e basta", said in track C's session): the orchestrator merges a finished module into local `main` by itself once it is reviewed and the full gate is green, then tells the owner what changed and how to try it. A red gate is never merged. Not covered, still asked: a push, changes in the model library (L1), removing worktrees that hold unsaved files. |
| 2026-12-22 | **The engine moves to Vulkan; OpenGL and raylib leave the project** ("no no impongo un mega refactoring verso vulcan il progetto deve essere robusto dalle proprie radici impostalo nella roadmap del motore", after the orchestrator had advised to stay on OpenGL 4.6): whether to do it is closed; how, in which order and what "robust" means as checks is track R ([roadmap2/track-R-render-core.md](roadmap2/track-R-render-core.md)). Only the plan was asked for: no module starts without the owner's yes. |
| 2026-12-22 | **The engine first; everything else waits at the restart point** ("ora fai un segnaposto nella roadmap dove gli altri compiti del progetto possono rincominciare a correre, fino ad allora deve essere prima fatto il motore"): the restart point is VK8's switch (Vulkan becomes the game's normal engine), chosen by the orchestrator; what waits, what happens to the open branches and the restart list are in [ROADMAP2.md](ROADMAP2.md) section 5b. |
| 2026-12-22 | **Roadmap 2 adapted to the model library and to tracks C and R** ("secondo il nuovi moduli per la genrazione grafico artistica [modelli3dRTS] e al porting cad e alla traccia per il miglioramento del motore di gioco riscrivi la roadmap 2 adattandola alle novità togliendo quello che sarebbe fatto dagli altro moduli"): what those three do is no longer built in the waves. V4 is out; U6-U8 give each new unit one simple model; U10, V10 and V14 are reduced. The split is ROADMAP2 section 5a, the questions it opens are 8 and 9 of its section 14. |
| 2026-12-22 | **Up to 5 agents at a time for the engine, until the restart point** ("in via eccezionale per quanto riguarda il motore fino al segnaposto gli orchestratore in questo caso tu, avrai la possibilità di spounare fino a 5 sottoagenti contemporaneamete"): an exception for track R's orchestrator only, sub-agents and review agents counted; it ends with VK8's switch, then 2 again. The other orchestrators stay at 2. How the five are used: track R, section 7, "Who runs it". |
| 2026-12-23 | **The light on the ground stays as it is** ("la luce va bene così continua", after two pictures and the orchestrator's advice to halve it): since R1 shots and explosions light the ground; strength, colour and light grid (32 x 8) are not changed. VK5 need not copy it to the pixel (the row "not a copy" of the same day). |
| 2026-12-23 | **After a review, only what blocks is repaired at once** ("si", to the proposal made after a look at the first seven reviews: two of them stopped serious faults the tests did not see, but the repairs often cost more than the review, about a quarter of VK2's tokens, by estimate, for defects none of which was urgent): review agents stay, one for each module; the other defects go to a list and are repaired when a later module touches those files. The rule: "Lifecycle of a wave" step 6. |
| 2026-12-23 | **Performance tests look at the state of the machine** ("quando fai i test di performanc controlla anche la condizione della macchina : se è un risparmio energetico, se è in bilanciato o se è in prestazioni"): power profile and mains / battery are read before and after, and written beside the numbers; then "cioè in differenti giornate il profilo delle prestazioni del pc potrebbe cambiare". So: numbers are compared only with numbers taken in the same state. How: DEV_GUIDE, "Perf check". The first look found the laptop on battery since 07:51: VK1's frame times and VK3's DV1 are taken again. |
| 2026-12-23 | **The Vulkan engine is not a copy of today's picture: as good or better, only real errors are repaired** ("il gioco non deve essere uguale al precedente, se l'interfaccia grafica [è] un po diversa o la grafica è un po diversa [o] anche di molto non importa, non sforzarti a fare una copia perfetta basta che assolva l'idea di essere un RTS non sprecare credit[i] a fare una copia pari pari, risolvi solo quelli che sono gli errori effettivi, se il gioco avrà un aspetto molto diverso basta che non lo abbia in peggio ma in pari o in meglio"): the look of interface and graphics may change, even much, if it is not worse. The orchestrator's reading: a difference from OpenGL is repaired when it is a fault or looks worse, not because it is a difference; what the player can do and read on screen stays whole; no restyling is added on purpose. Then, told this reading: "assolutamente importantissima questa cosa, stiamo riscrivendo il motore non il gioco. mettila anche come regola generale se serve": CLAUDE.md hard rule 12. And: "soprattutto se qualcosa si può fare meglio con vulkan la si faccia": a better way on Vulkan, in look or speed, is preferred, not only allowed; one that would make its module clearly larger is placed by the orchestrator (its reading, to keep the modules in size). For the modules: track R, section 4.1, rule 5. |
| 2026-12-24 | **On Vulkan the units' bodies and turrets show their faction's palette** ("vanno bene i colori", after a before / after sheet): UEF bodies are steel blue and not today's warm grey, Cybran ones hardly change. A fault keeps the palette off them on OpenGL; Vulkan keeps the corrected colours (rendering.md "Art direction"). |
| 2026-12-24 | **Vulkan takes OpenGL's place at once, without the long tests; the engine is noted as not tested to the end, and the project goes on with other work** ("finisci le parti mobili poi segnati l'intenzione è quella per ora di evitare tale parte di testing massiccio e ripiazzare direttamente openGL (il motore tienilo non buttarlo ) quindi segnati che il motore non ha finito di essere testato e passiamo ad altro"; then "B: Vulkan prende subito il posto di OpenGL, senza le prove lunghe. OpenGL resta come riserva con --gfx gl"; then, on the review and the gate of the switch: "non farli quei testi, segna che devono essere fatti in futuro e basta"). So R5 (b) went in with its gate, the switch (94c9eaa4) **without a review and without the merge gate**, by the owner's word: an exception for this merge, the rule stays. What has to be tested in future: track file, VK8 "Not tested yet". Deleting OpenGL still needs their yes. The R modules (R7 to R13) and D1 are paused since the same evening ("per ora mettiamo in pausa lo sviluppo dei moduli R, completa solo il VK8"). |
| 2026-12-24 | **Orchestrator and agents on Sonnet at medium effort** ("sia l'orchestratore che i sottoagenti ora dovranno essere sonnet a medio sforzo quindi sotituisci la regola precedente"): it replaces the models and efforts of 2026-11-10 and 2026-11-12, for every orchestrator of the project and for every agent, sub-agent and review agent. How: "Lifecycle of a wave" step 3. |
| 2026-12-24 | **No AI development; another, simple testing system in its place** ("lo sviluppo dell'ai verrà ignorato: non cancellarla dal piano semplicemente segna che non deve essere fatta. in più devi compensare con un altro sistema di testing (non deve essere troppo complicato )"): A9-A13 stay in the plan marked ⛔ and nobody starts them; the AI of today and its matches in the gate stay as they are. The testing system, chosen by the orchestrator, is module A14, the roster check: every unit built, moving, shooting and dying without AI, then one battle with all of them (ROADMAP2 section 3, [track A](roadmap2/track-A-ai-tests.md)). |
| 2026-12-27 | **No full second review** ("Se la revisione trova difetti seri: si verificano solo quelle correzioni, senza rileggere tutto. impostala come regola"): one review for each module; when it finds serious defects, only their repairs are verified, the branch is not reviewed again as a whole. The rule: "Lifecycle of a wave" step 6. |
| 2026-12-28 | **Up to 4 agents at a time for track C's orchestrator** ("spowna fino a quattro agenti contemporaneamente se ti servono"): one a worktree, sub-agents and review agents counted. The other orchestrators stay at 2. Heavy test runs share one lock and only one gate runs at a time: the machine has 14 GB. |
| 2026-12-28 | **A faster merge gate**: `merge` runs only the lines the changed files can affect; the full set (`--all`) at wave close and before a push; a green run leaves a receipt of its tree that the git hooks ask for on a merge into main and a push (DEV_GUIDE "Tests"). |
| 2026-12-28 | **Three test tiers** (owner: "la fase del merge non deve durare più di 4 minuti e deve avere i test più importanti del modulo o della traccia, se supera la soglia allora alcuni test devono essere spostati nella fascia superiore; testing medio massimo 15 minuti ogni 6 moduli mergiati; il megatest, limite nessuno, alla fine della traccia"; "per il merge test custom più snelli che testano solo le cose principali"). Replaces the full set at wave close of the row above: `merge` / `medium` / `mega` (DEV_GUIDE "Tests", tables `tools/test/tiers.py`). |
| 2026-12-29 | **A time sheet for merges and gate runs** ("fai un ceck sulla durata dei vari livelli dei merge per allinearli ai tempi prestabiliti (metti una regola che ogni volta che si fa un merge ne si salva il tempo e data su un foglio )"; then "così le prossime volte che rifacciamo il riallineamento ci basiamo sull'ultimo tempo preso e non su una ulteriore riesecuzione"). The rule: "Lifecycle of a wave" step 6, "Time sheet". |

## Waves

The work goes in **waves**: the orchestrator starts several agents in parallel, each on a separate area, then
merges them all before the next wave.

| Wave | When | Areas |
|---|---|---|
| Foundation | 2026-10-10 | Solution, deterministic sim core, threaded runner, blueprints, map generator, orders, movement, basic client (orchestrator). |
| 1 | 2026-10-10 | Combat, economy & construction, pathfinding & movement, client visuals, UI. |
| Phase 2 work | 2026-10-11 | Fog of war & radar, first skirmish AI, map presets, menus/setup/end screens, audio. |
| 3 | 2026-10-11 → 12 | (a) T2/T3 tech + upgrades, (b) shields & strategic weapons, (c) naval, (d) skirmish AI (continued in wave 4), (e) sandbox. |
| 4 | 2026-10-12 → 14 | (d) AI finish, (f) SupCom polish, (g) experimentals + commander enhancements + SCUs, (h) transports & cargo, (i) save/load + replays. |
| pre-5 | 2026-10-13 → | (j) faction infrastructure (factions + roles, so a second faction can be added). |
| 5 | 2026-10-14 → | (m) scale/perf, (n) UX polish, (o) lockstep multiplayer; after (j): (k) AI uses everything, (l) Cybran faction. |

Waves 6 and later, and the state of every wave: the table in ROADMAP "Waves at a glance" (kept current at every
merge; this table stopped at wave 5, and until 2026-11-12 ROADMAP had no list of the waves either: the owner asked
where the waves after 4 were). Details per agent, including the briefs: [HISTORY.md](HISTORY.md). The current
state: ROADMAP "NEXT STEPS".

## Lifecycle of a wave

1. **Plan.** Size the briefs ("What a module costs" below) to
   finish within one usage window. Cut the work into modules of about 1,500 lines (the size of 7a), each for one
   agent with a 200k cap and no coordinator (owner, 2026-11-10); what needs more becomes two modules, one after the
   other. Choose areas whose files barely overlap. Write the contracts they share (they
   go into the "Contracts of this area" list of the area files, or the map's "Contracts between areas"): enums are append-only; `BuiltBy` / `UpgradesTo` in blueprints; faction roles
   instead of hard-coded `uef_*` ids; all sim state saveable.
   **Something new** (a system, a mechanic or a technique the project has not built yet): if it helps, look first at the
   technical documentation, the papers and the BAR / Recoil code, through [research/INDEX.md](research/INDEX.md): per
   topic it names the paper pages and the BAR files to read (owner, 2026-11-15). It is optional, not a required step. When
   it is used, the brief names the rows or pages, so the agent reads only those and says in its report what it took.
2. **Prompt.** Each agent gets its area brief (goal, must-haves, files it owns, what to leave to others) plus the
   rules block from [AGENT_RULES.md](AGENT_RULES.md), with the wave's agent list filled in. Write the briefs
   in [HISTORY.md](HISTORY.md), in the wave's section, so the owner can read what is being built.
3. **Start.** Every Agent call carries `model: "sonnet"` and `effort: "medium"` (owner, 2026-12-24), whatever the job: module, finishing, review, merge, sub-agent. Both are
   written in the call: an agent otherwise takes them from the session. **The orchestrator runs on the same**: the owner types `/model sonnet` in a session that is on
   another model; a new session in this folder starts on Sonnet by itself (`.claude/settings.json`: `"model": "sonnet"` and `CLAUDE_CODE_SUBAGENT_MODEL` = `sonnet`; a
   local file, not in git). A stronger model only by the owner's word. What follows from it (the orchestrator's reading):
   - the brief decides more, because the agent should have to decide less: steps in order, files with line ranges, for each step the command that proves it; nothing about
     determinism, saves or threads is left open;
   - an agent whose check fails for a cause that is not obvious stops and reports; a fresh agent takes over with the diagnosis so far in its prompt. When the second one
     stops at the same point, the orchestrator tells the owner what is stuck and asks, for that piece only, whether a stronger model may try.
   At most 2 agents run at a time for each orchestrator (5 for track R until the restart point, 4 for track C since 2026-12-28), sub-agents counted; other sessions' agents do not count (owner,
   2026-12-22; what they share: "Usage limits"). One agent per module with `isolation: "worktree"`: it gets its own
   branch and folder under `.claude/worktrees/`. The worktree may be created from `origin/main`, which is stale,
   so the agent's first step is `git merge main` (the local branch).
4. **While they run.** Watch their context size (below) and handle usage limits (below). Answer questions; don't
   do their work in the orchestrator's context.
5. **Finish.** The agent merges main again, builds, runs both test projects, benchmarks, takes screenshots, updates
   the architecture area files of its systems and its ROADMAP lines, commits (clean tree) and writes `<worktree>/.claude/agent-report.md`.
6. **Merge**, one branch at a time, in main. **The orchestrator does not read the diff: a review agent does** (owner, 2026-12-22; reading E4's
   diff was 37 % of an orchestrator session). One fresh agent, `model: "sonnet"`, `effort: "medium"` like every other, counted in the limit of 2, read-only, with the
   branch, the path of the brief and these tasks: `git diff main...<branch>` against the brief and the hard rules; the sections of
   LESSONS_INDEX of the module's situation; `python3 -I tools/arch/arch.py review main <branch>` with the doc diffs, saying where a doc no
   longer says what the code does or an `Arch:` reason hides a change the docs describe. It answers in **at most 20 lines**: merge / send back,
   each defect with `file:line` and why, what it did not check. The orchestrator opens only the lines it names.
   **What is repaired before the merge** (owner, 2026-12-23): a defect that **blocks** (wrong behaviour in normal use, lost or overwritten data, a crash,
   a broken hard rule) and one that makes a **check unreliable** (a test, comparison or gate that can pass without having checked). For these the
   branch goes back. Every other defect that holds (rare error paths, misuse, stale words) gets one line in ROADMAP "Later", "Review findings
   left open", and no repair agent of its own: **the brief of the next module that touches the file carries it**, and that module deletes the line.
   **No full second review** (owner, 2026-12-27): when a branch goes back, what follows is a check of those repairs only, not a new review of the whole diff.
   The review agent sorts its defects in these two groups. The merge commit runs the same check through the git hook, plus `arch.py check`, and asks
   for the green receipt of exactly the merge's tree (DEV_GUIDE "Tests"). So the gate comes first: in the branch's
   worktree (merge main into it if main moved) or in main after `git merge --no-ff --no-commit <branch>`; then the merge
   commit. The gate is `python3 -I tools/test/check.py merge` (or `bash tools/agents/merge-check.sh
   <log> [screenshot args]`, its wrapper: at most 4 minutes, the main tests of the areas the change touches and two short
   AI games; DEV_GUIDE "Tests") and take a screenshot of the feature. **Every 6 merges** run `check.py medium` on main
   (at most 15 minutes, everything but the longest; the hook refuses the 7th merge without it). **At the end of a track**
   and before any push run `check.py mega --record` (no limit; the pre-push hook asks for it): a command, never a timer
   on the machine (owner decision 2026-11-16); its `shot thumbs` line (A6) runs the V13 shot list against the stored
   thumbnails: on a fail, Read its `sheet.png` (failing tiles framed in red) and, for an intended look change, re-bless
   with `--shotlist --bless`. If the merge has many conflicts, don't resolve them in the orchestrator: start a **merge agent** in the
   branch's worktree. It merges main into the branch there and resolves the conflicts. Then main merges the
   branch with no conflicts.
   **Time sheet** (owner, 2026-12-29): every merge into main, and every `medium` / `mega` run on main, is saved with date,
   time, duration, limit, load and slowest lines on `docs/test-runs/merges.txt`, written and committed by the tools only,
   never by hand (DEV_GUIDE "Tests"). **Realigning the tiers to their limits uses the times on that sheet** (the latest of
   each tier, at its head, read with their load), never a new run made just to measure; a time taken on a loaded machine
   stays, and its load says how much to trust it.
7. **After the merge.** Copy the agent's report into [HISTORY.md](HISTORY.md) (its own section), mark the module in its ROADMAP2 wave table and
   bring ROADMAP "NEXT STEPS" (a few lines, the current state only) up to date. **Each fact is written in ONE place** (owner, 2026-12-22):
   reference values only in `tools/test/reference.txt`, module state only in ROADMAP2, what was delivered only in HISTORY, commands only in
   [COMMANDS.md](COMMANDS.md), resume notes only in the session's `.claude/handoff-<topic>.md`; elsewhere a pointer, never a copy. **At every
   merge**, turn the report's "Design errors found" section (AGENT_RULES "Final report", mandatory since
   2026-11-12; every prompt's "Final report" line must name it) and any design error the merge checks show into
   dated entries of [LESSONS.org](LESSONS.org) (in Italian: Errore, Soluzione, commit), each with its line in
   [LESSONS_INDEX.md](LESSONS_INDEX.md) (a test checks it); "none" = nothing to add.
   Then remove the worktree and the branch: `git worktree remove <path>` + `git branch -d <branch>`.
   A locked worktree needs `git worktree unlock <path>` first.
8. **Cross-module bugs** often appear only after a merge (example: anti-air vs orbiting aircraft). Send them to the
   agent that owns the area. That agent runs `git merge main` first.

### Where merges conflict

These files conflicted in almost every wave:
- `GameApp.cs` and `GameSession.cs`: CLI options and scene wiring. Keep both sides.
- `OrderSystem.cs`, `Army.cs`, the HUD help lines.
- `docs/architecture/*.md`: two agents edit the same area file. Keep both sides. The generated
  `docs/architecture/index/*.txt` are not merged by hand: run `python3 -I tools/arch/arch.py sync`. (Until
  2026-11-15 every agent appended its own section to a single ARCHITECTURE.md.)
- Hotkeys: two agents pick the same free key. In wave 4, (f) used D = dive and E = capture, while (h) used
  D = dock and E = transport-to. The merge made them context-dependent (`Input/SharedHotkeys.cs`). Agents should
  list their new hotkeys in their report.
- Enum values: two agents add the same idea. Example: `EffectKind.Nuke` from both the sandbox and the strategic
  agent. Keep one value.

To keep conflicts small:
- shared files get only small, additive edits;
- new code goes in new files (partial classes);
- new models go in new partial files, with one `case` line in `UnitModels.cs`.

## Context limits and handoffs

- **Cap: 150k tokens of context per agent and sub-agent by default** (owner, 2026-10-16; it was 300k), raised per task
  when splitting would hurt the result (next section); a module agent, which since 2026-11-10 does its module alone,
  is class medium (200k). Every prompt states the agent's cap. About 20k below it the agent commits, updates its
  handoff note and ends its turn with the word `CHECKPOINT`. The orchestrator then starts a **fresh agent in the
  same worktree**: absolute path in the prompt, no isolation flag, the original task plus "continue from the
  handoff note".
- **Handoff note**: `<worktree>/.claude/handoff.md`. It has: what is done, the TODO in order, known bugs, key
  commands and benchmark numbers; short (under ~60 lines), only what the next agent needs. The agent updates it at
  every milestone. A sub-agent writes the essentials of its piece to `<worktree>/.claude/notes/<piece>.md` when it
  finishes or stops, and its parent links it from the handoff note. It is a transient working note (the
  `.claude/` folder is gitignored). Its lasting parts end up in ARCHITECTURE, HISTORY or DEV_GUIDE.
- **Reading costs context**: all of `docs/` is ~190 kB, about 50k tokens; with the system prompt a fresh agent that
  reads everything starts near 70k. On 2026-10-16 a coordinator reached 126k and a client sub-agent 144k within
  10 minutes of starting. So prompts give a targeted reading list (AGENT_RULES first bullet): handoff and notes
  first, then only the needed sections; sub-agent prompts carry the contract lines they need instead of "read the docs".
- **Never resume a big agent** with SendMessage after it was cut off: it keeps its whole old transcript and grows
  without limit. Resume only agents well under 100k. Replace the others with a fresh agent and the handoff note.
- **Self-measure** (2026-10-24): every prompt carries a unique `CTX-TAG: <tag>` line and the agent runs
  `agent_ctx.py --self <tag>` itself (AGENT_RULES), because agents can't feel their own context: on 2026-10-24 all five
  wave 6 sub-agents ran 10-45k past their CHECKPOINT until the orchestrator messaged them.
  `--self` searches the agent's **first message** for the tag, so the tag must be in the Agent call's prompt text: on
  2026-11-29 the orchestrator started M2 and E2 with "read the file `15-X-sent.md` and follow it", `--self` found
  neither, and E2 reached 190k unaware of it (the watcher caught it). Paste the whole prompt into the call, never a
  pointer to the file.
- **How fast a module agent fills its cap** (2026-11-12, 8b-1 and 9b-1 on Opus 5.5): 37k at its first call, 124k
  after 6 minutes of reading, 180-200k after 19 minutes; neither stopped by itself at its 180k checkpoint. A message
  is read only at the agent's next tool round, and the watcher polls once a minute, so for a 200k cap start the
  watcher at the 165k CHECKPOINT (`<id>=165000`; 170k until 2026-12-16), and send the CHECKPOINT message at once. A module of about 1,500 lines
  took two agents (36 and 43 minutes in all), with nothing lost at the hand-over.
- **Measuring context**: `python3 -I tools/agents/agent_ctx.py <agentId>...` prints each agent's exact context,
  taken from the API usage fields of its transcript. It never reads the transcript text. File size is useless,
  because screenshots inflate it. Background alert:
  `python3 -I tools/agents/agent_ctx.py --watch 135000 [id=tokens ...] [ignored ids]` (`id=tokens`: own threshold of an agent with a raised cap). It covers every agent and sub-agent active
  in the last 5 minutes, and exits with a message when one passes the threshold.
- The orchestrator's own context: the owner restarts it at about 200k. Keep it lean:
  - delegate conflict-heavy merges;
  - don't read big files or many screenshots;
  - pipe long outputs through `tail`/`grep`;
  - keep your `.claude/handoff-<topic>.md` current, so a restart costs nothing; leave the merge diff to the review agent.

## Sizing an agent's context cap

Owner rule (2026-10-16): the cap follows the task. Before writing an agent or sub-agent prompt, the parent judges
its **fragmentation sensitivity**: how much the task's success depends on reasoning that a short handoff note
cannot carry to a fresh agent.

| Class | Cap (CHECKPOINT) | Typical tasks |
|---|---|---|
| low | 150k (130k) | Separable pieces with a written contract: data files, one model/test/doc file per piece, a well-specified feature in 1-3 files. The note carries everything. |
| medium | 200k (180k) | A module agent working alone (the default since 2026-11-10). One feature across several files or modules whose design choices must stay consistent; integrating other agents' pieces; a merge with a few conflicts. |
| high | 250k (230k) | The result rests on a chain of evidence built during the work: diagnosing a non-obvious bug, AI/balance tuning that compares many runs, a performance investigation, a cross-cutting refactor, a conflict-heavy merge. |
| critical | 300k (280k), the maximum | Searches where a restart means starting the search again: desync/determinism hunts. Above 300k quality drops (owner, 2026-10-12). |

Proportional check: estimate **S**, the start-up reading (system prompt ≈ 35k + the files and sections the agent
must read, bytes / 4), and **W**, what it must hold at once (the code it edits, the logs or run outputs it
compares). If S + W + 40k exceeds the class cap, take the next class. If S alone is over ~60k, first trim the
reading list: that is a prompt problem, not a cap problem (both "dead" attempts of 2026-10-16 below).
- The parent writes in the prompt: `Fragmentation sensitivity: <class>, because <reason>. Your cap: <cap>k,
  CHECKPOINT at <cap-20>k.` and the same line in its handoff note.
- A raised cap belongs to the piece that needs it: when the diagnosis is done and the rest is routine, the next
  agent gets its own class again.
- The orchestrator gives the context watcher the raised threshold: `agent_ctx.py --watch 135000 <id>=<cap-15k>`.
- Bigger contexts cost more per call (see "Usage limits"); the owner accepts that when the result needs it.

## Fragmentation: does a small cap hurt the result?

Owner request (2026-10-16): keep evaluating how much many small contexts harm the *success* of the work.
- **Countable symptoms**: `python3 -I tools/agents/handoffs.py [--since DATE] [--agents]` gives per purpose the
  attempts, the CHECKPOINT hand-overs and the **dead** attempts (stopped at the cap having worked only in its last
  15 %: read until the cap, handed over nearly nothing).
- **The result itself**: every agent that continued from a handoff adds a "Handoff review" to its report: what
  the note lacked, what it had to rediscover, what it redid or re-tried that its predecessor had already done or
  ruled out, what it found broken at the seam. At each merge the orchestrator copies it into HISTORY and adds a row
  below.
- About every two waves the orchestrator reads the table: classes whose pieces show major harm get a bigger cap
  (or that kind of task moves up a class); classes that never show harm stay at 150k.

| Date | Piece | Class (cap used) | Attempts / dead | Harm to the result |
|---|---|---|---|---|
| 2026-10-16 | (k) AI stall diagnosis | high (150k at the time) | k3 202k (old cap), k4 135k, k5 / navy sub-agent dead at 164k | medium: k4 found the cause (T2/T3 play itself: half the land army, 42 pgens vs 15, unspent mass) but stopped at the cap before any fix, so a third agent re-reads the evidence. Navy: read until the cap, no code. k5 raised to 250k. |
| 2026-10-16 | (l) client models | low (150k) | C dead at 152k, C1 started at 70k | none on the result so far; the dead attempt came from a too-wide reading list (fixed in AGENT_RULES), not from the cap. |
| 2026-10-23 | (k-navy) navy + transports | medium (200k) | agent 1 reached 193k in 11.5 min (read whole AI and transport files), stopped with the navy written but untested | low so far: its note lists the verified APIs; agent 2 started with a "grep, read ranges, never whole big files" rule. (k) coordinator 8 reached 240k in 38 min (matrix outputs). |
| 2026-10-23 | (l) Cybran C1b–C3b + integration | coordinators medium (200k), pieces low (150k) | coordinator 10-22 cut by usage limit at 107k, fresh one finished at 110k; C1b reached 151k before writing code (big model files), C3a cut by usage limit; C3b 135k | low: every piece finished from its note; the only rediscovery was cosmetic (parked planes looked missing at the default camera). Model pieces read ~110k of code first: give them the helper signatures in the prompt. |
| 2026-10-24 | (k) AI uses everything, end | high (250k) | k9 CHECKPOINT at 240k; k10 cut by a usage limit at 41k (only merged main); k11 finished at 191k | low: k11 continued from the note without redoing work (only gaps: data is read live, matrices take 8-12 min). Over the whole of (k) (11 coordinators) the harm was medium: the stall diagnosis was re-read twice (2026-10-16 row) and the goals stayed unmet; the remaining stall problem is an AI decision change, not a context problem. |
| 2026-10-24 | (6a) Commander & engineers | coordinators medium (200k), pieces low (150k; one client piece 180k) | coordinator 2 cut by a usage limit at 33k; coordinator 3 CHECKPOINT at 163k, coordinator 4 finished at 132k; 5 sub-agents ran 10-45k past their CHECKPOINT (stopped by the orchestrator) | low: every piece finished from its note; one seam bug (fog hid the own teleport fx), a broken build at a handoff (WIP needed 4 shared lines). Agents can't feel their context: `agent_ctx.py --self` + CTX-TAG added. |
| 2026-10-24 | (6b) Game options & team play | coordinator medium (200k), pieces low (150k), finish piece medium (200k) | one coordinator to the end (171k), resumed once after a usage limit; client-2 cut by the limit at 123k (note written on resume); the sim piece ran past its CHECKPOINT before `--self` existed | none: no rediscovered work beyond two API facts, no seam bugs. |
| 2026-10-24 | (7a) Release, settings, autosave | coordinator medium (200k), pieces low (150k) | one coordinator (132k), resumed once after a usage limit (its packaging sub-agent cut at 61k with nothing committed, resumed) | none reported. |
| 2026-11-11 | (7b) Orders & selection UX | coordinators medium (200k), pieces low (150k); last attempt: one module agent medium (200k), no coordinator, on Opus 5.5 | coordinator 1 cut by a usage limit (2026-10-24); coordinator 2 on Fable 5.2 cut twice (71k, 109k) and its ping sub-agent cut at 78k with no commit and no note (dead); the module agent finished at 176k in 19 minutes (80 calls) | medium: the ping piece was rebuilt from zero; the module agent was at about 100k after 30 calls of reading the notes and the existing code, so it dropped the in-game try of the keys and G20 (left in the plan). No wrong or redone work at the seams; it also skipped the interleaved perf check (done at the merge, no regression). |
| 2026-11-11 | (8a) Missing units & walls | coordinators medium (200k), pieces low (150k); from 2026-11-11 module agents medium (200k), no coordinator, on Opus 5.5, client sub-agents low (150k) | coordinators 1-3 cut by usage limits (2026-10-24, 2026-11-10); module agent 1 CHECKPOINT at 173k after 23 minutes (data, Salem, subs, carrier, walls in the sim); module agent 2 cut by a usage limit after 6 minutes, resumed in a later window, finished at 142k; its first client sub-agent read to 116k before working and stopped at 131k after the models, the second finished at 123k | low: nothing was redone. The note named three files for the replay bug, the cause was a fourth (PropStore saved a lazy alive-list cache): comparing the two states field by field found it in one run, bisecting by file would not have. Gaps in the older notes: "Atlantis dive already done" and "line placement already exists" were missing, the naval sub-agent left no note (its WIP was read from the diff). One seam bug, found by the second client sub-agent: the carrier deck spots were never used. |
| 2026-11-12 | (8b-1) Map props | module agent medium (200k), no coordinator, Opus 5.5 | 2 attempts, 0 dead: agent 1 CHECKPOINT at 186k after 19 minutes (sim part written, building, 19 tests; it stopped when the orchestrator messaged it at 178k), agent 2 finished at 172k in 17 minutes | low: the note was accurate; the full sim suite had not been run before the hand-over, so the one failing test (not the one the note named) was diagnosed from scratch; nothing broken at the seam. |
| 2026-11-12 | (8b-2) Map files, map pack, map picker | module agent medium (200k), no coordinator, Opus 5.5 | 3 attempts, 1 dead: the first start died on its first call (network error, ECONNRESET, nothing written); agent 1 CHECKPOINT at 166k after 15 minutes (sim, pack, picker done; stopped by the orchestrator's message at 166k, sent when the other agent passed 170k); agent 2 finished at 112k in 10 minutes | none: the note was complete; agent 2 found two more screens with the same gap the note named and fixed them. |
| 2026-11-12 | (9b-2) Terrain self-shadows, unit LOD, minimap options | module agent medium (200k), no coordinator, Opus 5.5 | 4 attempts, 1 dead: the first start died on its first call (network error); agent 1 CHECKPOINT at 185k after 15 minutes, before its first build (the watcher fired at 172k, the message landed one round later); agent 2 CHECKPOINT at 170k after 20 minutes; agent 3 finished at 145k in 23 minutes | low: the notes were accurate and their hook points matched the code; each successor found 2-4 facts the note lacked (shader edge cases, a test that breaks on a new settings field, a perf baseline from a non-interleaved batch, a stale main copy for perf runs). The perf problem left by agent 2 was named with its numbers, so agent 3 measured it first and fixed it inside its time box. |
| 2026-11-12 | (9b-1) Death animations + ACU warp-in | module agent medium (200k), no coordinator, Opus 5.5 | 2 attempts, 0 dead: agent 1 reached 213k in 20 minutes (30k past its checkpoint, stopped by the orchestrator's message) with most code written, never built, and its last patch saved to a file instead of applied; agent 2 finished at 164k in 23 minutes | low: the note was accurate and the pending patch applied almost verbatim (one compile error); the scene class was written from scratch; one fact was missing from the note (`wait N` in `--exec` counts frames). |
| 2026-11-12 | (8b-3) Maps in multiplayer + biomes | module agents medium (200k), no coordinator, Opus 5.5; biome-visuals sub-agents low (150k, then 120k) | 5 agents, 0 dead: agent 1 cut by a usage limit at 162k after ~28 minutes (its last edits committed unbuilt by the orchestrator); agent 2 CHECKPOINT at 171k after 14 minutes (watcher at 170k); agent 3 finished at 137k in 15 minutes (one network drop at its start, resumed); sub-agent 1 stopped at its 130k checkpoint, sub-agent 2 finished at 97k (one network drop, resumed) | low: no redone work. One seam bug: the unbuilt WIP broke a sim test that agent 2 did not run (it ran only net and its own tests); agent 3 found it in the full suite. The separable visuals piece split cleanly into "build" and "check and tune" sub-agents. |
| 2026-11-12 | (10b-1) Keybinding editor | module agent medium (200k), no coordinator, Opus 5.5 | 2 agents, 0 dead: agent 1 CHECKPOINT at 172k after 15 minutes (watcher at 170k) with the feature, tests and docs done and the sim tests unrun; agent 2 (low, 150k) ran the checks and wrote the report, 92k in 6 minutes | none: the note was enough; it lacked one command and the normal allocation numbers, so agent 2 built main to compare. |
| 2026-11-12 | (10a-1) Deterministic math across the sim | module agent medium (200k), no coordinator, Opus 5.5 | 2 agents, 0 dead: agent 1 CHECKPOINT at 175k after 21 minutes (watcher at 170k) with the math, the call sites and the protocol bump committed and the full suites unrun; agent 2 finished at 137k in 17 minutes | low: no redone work; agent 2 found one seam the note lacked (replay writes kept the old header after loading an old save) and a screenshot pitfall. |
| 2026-11-12 | (10b-2) Selection overlays and client leftovers | module agent medium (200k), no coordinator, Opus 5.5 | 3 agents, 1 dead: agent 1 CHECKPOINT at 170k after 14 minutes (rings, fog memory, 7 tests); agent 2 cut by the weekly-limit message after a minute or two, nothing changed (dead); agent 3 finished at 147k in 14 minutes (81 calls) | low: the note was accurate and its plan for the enhancement swap worked as written; it had no way to find which frame stage allocates, so agent 3 added per-stage allocations to `--perf-log`. Nothing redone, no seam bug. |
| 2026-11-12 | (10a-2) Observers, vote to drop, lobby pings, chat sounds | module agent medium (200k), no coordinator, Opus 5.5 | 3 agents, 0 dead: agent 1 CHECKPOINT at 170k after 11 minutes (the whole `Rts.Net` part, 5 tests); agent 2 cut by the weekly-limit message after a minute or two (one test edit, sound); agent 3 finished at 154k in 18 minutes (91 calls: every client screen, docs, checks) | none: the note was precise; agent 3 only had to find again how UI sounds are played and that `MenuGameOptions` copies options field by field. No seam bug. |
| 2026-11-13 | (11b-1) Voice announcer | module agent medium (200k), no coordinator, Opus 5.5 | 1 agent, 0 dead: finished at 172k in 16 minutes (101 calls). At 164k its tree was clean with the docs done, so the orchestrator did not send CHECKPOINT but "run only the final checks, stop before 185k" | none: no hand-over. A small module (992 lines, a third of them tests) with a brief that named the files, the tools on the machine and the checks by numbers fits one agent. |
| 2026-11-13 | (10a-3) Multiplayer save/load | module agent medium (200k), no coordinator, Opus 5.5 | 4 agents, 1 dead: agent 1 CHECKPOINT at 167k after 10 minutes (save header, protocol 6, load-lobby codec, save ticks; not building); agent 2 cut by the 5-hour limit after 2 minutes of reading (108k, nothing changed, not resumed); agent 3 CHECKPOINT at 166k after 11 minutes (the whole net layer, 5 tests); agent 4 finished at 172k in 16 minutes (bench step, client screens, docs, checks; at 166k told to run only the final checks) | small: both notes were accurate and nothing was redone, but agent 4 lost 3 screenshot runs to two things the note did not say (`MenuGameOptions` drops `--save-at`; a stale `Rts.Sim.dll` makes the client refuse new saves). The module came to 2,141 lines, 40 % above the 1,500 target: three working agents instead of two. |
| 2026-11-13 | (11a-1) Pathing | module agent medium (200k), no coordinator, Opus 5.5 | 2 agents, 0 dead: agent 1 CHECKPOINT by itself at 170k after 14 minutes (clearance field, slope classes, `Fits` in movement; sim tests 613/615, no new test); agent 2 finished at 159k in 19 minutes (92 calls) | low: the note was precise and nothing was redone; it lacked one fact (nav grids are built on the first tick, so `Fits` is false on a world never stepped: one test run lost). The failing AI test was handed over as a hypothesis ("builders stuck next to structures"); agent 2 measured before changing code (a builder trace, 45k of context) and found it wrong: no unit stuck, the games diverge. |
| 2026-11-14 | (11a-2) Save migration | module agents medium (200k), no coordinator, Opus 5.5; finishing agent low (150k) on Sonnet 5.5, effort high | 4 agents, 0 dead: agent 1 CHECKPOINT by itself at 164k after 12 minutes (design, layout parser, read plans); agent 2 CHECKPOINT by itself at 161k after 14 minutes (state format 2, blueprint id table and index remap, stable names of shared objects, migration report); agent 3 cut by the 5-hour limit at 169k after about 23 minutes (17 synthetic tests, the fixture save, the measurements, the fix for pre-11a-1 saves; docs half written, committed as WIP by the orchestrator); agent 4 finished at 66k in 5 minutes (18 calls: merge of main, final checks, docs review, report) | low: nothing was redone and nothing was broken at a seam. Agent 2 had to work out three things the first note lacked (data computed from blueprints, arrays with one entry per blueprint, index fields that the name check misses) and spent 110k reading the three files its predecessor had written, although told not to; agent 3, told which files it may not read whole and to work from `grep "public "`, reached the tests in a few minutes. The module came to 1,946 lines against a 1,500 target, because the brief saw the field layouts and not the blueprint side (index remap, derived data, shared objects): three working agents instead of two. The finishing task (a prompt file with the expected value of every check) fitted Sonnet 5.5: 1.0M input tokens against 3.4-11.4M of the module agents. |
| 2026-11-14 | LESSONS "Costi" brought up to date (docs, one file) | low (150k) at the start, raised to 200k while it ran; Opus 5.5, effort high | 1 agent, 0 dead: at 135k after about 8 minutes it had read the chapter (25k), the ledger and the reports and written nothing; the orchestrator raised the cap by message ("write now, section by section, stop before 190k") and it finished at 170k in 11.5 minutes (36 calls) | none, because the cap was raised: the result of an analysis sits in the agent's context until it is written, so a hand-over at 130k would have been a dead attempt. A task that reads a long text and the data behind it before rewriting that text is class medium (200k) from the start, and its prompt says "write the tables as soon as you have their numbers". |
| 2026-11-15 | (12b-1) FA combat units | module agents medium (200k), no coordinator, Opus 5.5; finishing agent low (150k) on Sonnet 5.5, effort high | 4 agents + 1 reading-only start, 0 dead: start 1 read for 5 minutes (116k) and wrote a note before the owner stopped the wave; agent 2 cut by the 5-hour limit at 127k (blueprints, roles, roster test written, uncommitted, note never updated), then told by message to commit WIP and rewrite its note (4 calls, 1 minute); agent 3 CHECKPOINT at 166k after 14 minutes (110 calls: the whole rest of the module); agent 4 finished at 69k in 6 minutes | low: nothing was redone; agent 3 lacked two lookups (the Cybran T1 tank's id, where army resources live). The one seam bug was in the client suite that no agent before the finishing one had run. An agent cut by a limit with an unwritten note and a usable context (≤ 130k) is worth one resume message ("commit WIP, rewrite the note, CHECKPOINT"): it cost a 127-156k cache rewrite and saved the next agent's re-reading. |
| 2026-11-15 | (12a-1) Reconnect | module agents medium (200k), no coordinator, Opus 5.5 | 2 agents + 2 reading-only starts, 0 dead: start 1 read for 5 minutes (142k) and wrote a note before the owner stopped the wave; start 2 (14:22) read again and was cut by the 5-hour limit at 156k with no code, then told by message to write a note with the code map; agent 3 (18:35) wrote the whole net layer untested (16 files, about 1,000 lines) and stopped at 172k; agent 4 finished at 174k in 23 minutes (103 calls: build, 6 tests, bench step, client screens, docs, final checks; told at 166k to run only the final checks) | low for the result: the untested code of agent 3 passed every new test the first time and agent 4 found the note enough. High for the cost: about 300k of reading produced only notes, because two reading phases were stopped (owner, limit) before any code. A net module whose reading phase alone takes 140-160k should be cut so that its first agent writes code: give it the code map of the previous note and the files it may not read whole. |
| 2026-11-16 | (12c-1) Sandbox catalog + groups | module agents medium (200k, CHECKPOINT 160-165k), no coordinator, Opus 5.5 xhigh; finishing agent Opus 5.5, effort high | 3 agents + 1 dead start (the first launch, on Fable 5.2, died at its first call on the 5-hour limit): agent 1 stopped by itself at 154k after 9 minutes (the pure parts and the parser, 755 lines with tests); agent 2 at 156k after 15 minutes (controller, the three tabs, the Group tool, mirror, 4 screenshots); agent 3 was cut by the limit at 102k after the docs, resumed by message six hours later and finished at 110k | low: nothing was redone; each note named files, line ranges and APIs and the next agent read only those. The cut "pure parts and tests, then the UI, then fixes + docs + checks" gave three clean hand-overs. The orchestrator looked at two screenshots between agents 2 and 3 and put two fixes (panel height, the faction of a cell) into the finish prompt: a UI module needs that look before its finish agent. |
| 2026-11-17 | (12b-2) FA stations + Novax | module agents medium (200k, CHECKPOINT 165k), no coordinator; agents 2-4 on Fable 5.2 xhigh (owner's one-time exception), the rest Opus 5.5 xhigh, finish agent Opus 5.5 high (150k) | 9 agents over three windows (2026-11-15 → 11-17), 0 dead: agent 1 read to 147k without a note, wrote it when told and stopped at about 160k (blueprints, roles, unbuilt); agent 2 the sim code; agent 3 cut by the 01:33 limit; agent 4 the sim tests; agent 5 the satellite's hover and the sim docs; agent 6 the client models and scenes; agent 7 the altitude change and the design of the beams, cut by the limit at 114k; agent 8 the beams, drones and client docs, cut by the limit at 109k, resumed by message, finished at 152k; agent 9 the finish, 61k in 6 minutes | low: every handoff review says nothing was redone; the one gap was the client test count (main had gained 12c-1). The module came to 2,742 lines against a 1,500 target (LESSONS "Un modulo di 2.700 righe"). Cutting it by milestone with ready piece prompts worked: two agents cut by the limit at about 110k were resumed by one message and lost nothing. |
| 2026-11-17 | (U2) Reference sheet, fidelity tool | module agent medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh; finish agent Opus 5.5 high (150k, CHECKPOINT 130k) | 2 agents, 0 dead: agent 1 CHECKPOINT at 155k (64 calls) with about 80 % done (sheet, SupComId, fidelity.py, the test); agent 2 finished at 68k in 7 minutes (30 calls) | none: the note was accurate, only the area docs and the checks were left and every check passed on the first run. A small S module with a data-heavy first half fits one 200k agent plus a short finish. |
| 2026-11-17 | (E14) Docs and shared-file health | four pieces by milestone (split / INDEX / DOCS 1 / finish), one fresh agent each, Opus 5.5 high, cap 200k (CHECKPOINT 165k), no coordinator | 4 agents, 0 dead, 0 CHECKPOINT: 128k, 125k, 112k, 143k; 5-14 minutes each | none: each note was accurate and enough; only the sim test count was stale (U2 merged meanwhile). Cutting a docs-heavy module into milestone pieces with a ready prompt per piece (as 12b-2) kept every agent under its cap with no rediscovery. |
| 2026-11-17 | (V1) HDR frame pipeline | module agent medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh; agent 2 the same | 2 agents, 0 dead: agent 1 CHECKPOINT at 158k after 14 minutes (shader split, the HDR target and its passes); agent 2 cut by the 08:10 usage limit, resumed by one message at 12:19, finished at 162k (12 minutes of work: cost, look, docs, finish) | none: the note was accurate and enough, its suspects for the resolve cost were right; agent 2 found two things it missed (FXAA overrode the upscale without MSAA, the settings round-trip test needed the new fields). A resume by message after a 4-hour cut lost nothing. |
| 2026-11-17 | (A1) Mechanic coverage and gate | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 3 agents, 0 dead: agent 1 CHECKPOINT at 154k after 18 minutes (core, `testing` area, tests); agent 2 CHECKPOINT at 155k after 9 minutes + one cut by the 08:10 usage limit, resumed by message at 12:19 (every hook group); agent 3 finished at 160k (105 calls, 21 minutes: bench modes, gate lists, finish) | low: nothing was redone; agent 2's suggested matrix (3 short matches) fired too little, so agent 3 measured candidate matches and widened it to 7. Hooks spread over 25 files fit one agent run once the core and its contract were written first. |
| 2026-11-17 | (I5) Look of the interface | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 4 agents, 0 dead: agent 1 CHECKPOINT at 165k after 11 minutes (baseline, font + SDF text); agent 2 CHECKPOINT at 131k (lowered cap) after 12 minutes (layouts); agent 3 CHECKPOINT at 158k after 14 minutes (screenshots and docs of steps 2-3, frames, skins, palette core); agent 4 finished at 163k (92 calls, 23 minutes) | low: nothing was redone; the screenshots and docs of steps 2-3 slipped one agent each time, and the suites were not run from step 2 to the finish (green when run). The orchestrator's look at agent 3's screenshots between agents caught an almost unchanged UEF skin and an unskinned top bar, fixed first by agent 4. |
| 2026-11-17/18 | (A3) Fuzz player and invariants | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 3 agents, 0 dead: agent 1 CHECKPOINT at 155k after 15 minutes (FuzzPlayer, SimInvariants, first `fuzz` mode); agent 2 CHECKPOINT at 158k after 19 minutes (crash 1 fixed by `CommandValidation`, hash checks, bench modes, `FuzzTests`, campaign 1); agent 3 finished at 156k (109 calls, 18 minutes: campaigns 2-4, 2 fixes, finish) | low: nothing was redone; agent 2's guess on the cause of the overlaps was half right, agent 3 needed two more campaigns to sort real failures from checker false positives. The suites were not run from agent 2's `CommandValidation` to the finish (green when run, one test needed an update). |
| 2026-11-18 | (A4) Test tiers | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 2 agents, 0 dead: agent 1 CHECKPOINT at 165k after 21 minutes (baseline, bench `ai` named arguments, `slow` trait, `check.py` and a first merge tier run); agent 2 finished at 147k (88 calls, 30 minutes including an 11-minute nightly run: review detail, wrapper, docs, NaN proof, finish) | none: agent 1's note was enough on its own and its guess about the failing arch review was right; the long test runs, not the cap, set the pace. |
| 2026-11-18 | (A2) Scenario players | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 5 agents over two windows, 0 dead: agent 1 the baseline and the plan (148k, 7 minutes); agents 2 and 3 the grammar move, parser, runner, tests, bench and client scene (13 and 11 minutes); agent 4 twelve scenarios, stopped at 151k by the orchestrator for the owner's 10 % usage margin; agent 5 the finish in the next window (103k, 9 minutes) | low: each note was accurate and nothing was redone; the stop for the usage margin cost one more start-up reading (about 4 $ of a window), not lost work. 2,376 lines against a 1,500 target. |
| 2026-11-18 | (E13) Durable saves, instant seek | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 3 agents in one window, 0 dead: agent 1 CHECKPOINT at 156k after 8 minutes, of which 146k reading (step 1 and the container core); agent 2 CHECKPOINT at 156k after 20 minutes (steps 2-3, step 4 core); agent 3 the finish at 117k in 14 minutes | low: each note was accurate and nothing was redone; the cost was reading, not hand-over: 497 lines took three start-up readings, so a module this small would fit in one agent with a reading list of named ranges instead of whole area files. |
| 2026-11-25 | (V2) Terrain strata | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 2 agents in one window, 0 dead: agent 1 CHECKPOINT at 158k after 13 minutes, of which about 110k reading (steps 1-2: generators and texture arrays); agent 2 the rest (steps 3-6) at 164k in 18 minutes | none: agent 2 read only the note and re-read nothing; the cost was again the first reading (E12 agent 1 in the same window: 110k too), so the next briefs name line ranges for every file, not area sections. |
| 2026-11-25 | (E12) Desync tooling, cross-OS proof | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 3 agents across two orchestrator sessions, 0 dead: agent 1 CHECKPOINT at 154k after 13 minutes, of which about 110k reading (step 1, half of step 2); agent 2 CHECKPOINT at 160k after 22 minutes (steps 2-3); agent 3 the finish (steps 4-6) at 166k in 28 minutes | none: each note was accurate ("not verified" lists included) and nothing was redone; agent 3 spent its context on the long Wine and soak runs, not on re-reading. |
| 2026-11-25 | (E1) Scale probe, 2048 maps | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 2 agents in one window, 0 dead: agent 1 CHECKPOINT at 152k after 12 minutes (the probe, the size lists); agent 2 the 2048 map test, the measured table at three sizes and the finish at 157k in 15 minutes | none: agent 1's note named the size limits with file:line and agent 2 re-read nothing; it lacked the RAM a 4096 run needs (the probe now prints a line per step, so an out-of-memory names its step). 463 lines against a 700 target (size S). |
| 2026-11-28 | (V3) Unit materials | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 4 agents across three orchestrator sessions and two windows (three days apart), 0 dead: agent 1 CHECKPOINT at 155k after 11 minutes (step 1, the material table); agent 2 CHECKPOINT at 159k after 11 minutes (step 2b); agent 3 CHECKPOINT at 157k after 12 minutes (steps 3-4 in code); agent 4 the AO budget, the look, the GPU A/B and the finish at 161k in 17 minutes | low: every note was accurate and nothing was re-read; the cost was a fourth start-up (about 1 $) because the look and the AO budget, never checked by agent 3, came back as work for agent 4. 1,149 lines against a 1,500 target (size M). |
| 2026-11-28 | (V5) Unit parts and animation | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 5 agents across two orchestrator sessions in two windows, 0 dead: agent 1 CHECKPOINT at 157k after 11 minutes (steps 1-3a); agent 2 CHECKPOINT at 161k after 12 minutes (step 3b, the part system); agent 3 cut by the 5-hour limit after 8 minutes (walkers fixed, aircraft begun: the orchestrator committed it as WIP); agent 4 CHECKPOINT at 152k after 13 minutes (aircraft, treads); agent 5 the factories, mex pistons and the finish at 154k in 13 minutes, after the owner's "one rule per family" message | low: every note was exact; screenshots were the main context cost (agent 3 reached 110k by its first fix), and the tread check cost two agents a method that could not work (LESSONS 2026-11-28). 1,029 lines (size M). |
| 2026-11-28 | (M1) Economy rules completion | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh | 5 agents across three orchestrator sessions in two windows, 0 dead: agent 1 CHECKPOINT at 167k after 10 minutes (step 1, the plan); agent 2 CHECKPOINT at 161k after 15 minutes (steps 2-3); agent 3 CHECKPOINT after 17 minutes (step 4, most of step 5, the merge gate with two red lines); agent 4 cut by the 5-hour limit after 2 minutes (it had found the reproducing match; the orchestrator added its findings to the note); agent 5 the cause, the fix and the finish at 157k in 13 minutes | low: the notes were accurate and nothing was re-read; the cost was the hunt for the missing TML launches (agents 3-5), which one main-vs-branch run of the same match settled (LESSONS 2026-11-28). 583 lines (size M). |
| 2026-11-28 | (M3) Wrecks, volatile deaths and crashes | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, alone | 4 agents in one orchestrator session and one window (22:37-23:29), 0 dead: agent 1 at 173k after 11 minutes (step 1, the plan, step 2; the orchestrator sent the CHECKPOINT, the agent had not measured itself in time); agent 2 at 155k after 13 minutes (step 3, wreck health); agent 3 at 158k after 12 minutes (step 4, coverage, scenario, docs); agent 4 the proof run, the re-baseline, screenshots, the merge gate and the report at 150k in 15 minutes | low: each note was exact (agent 4: the proof toggles gave the old hashes on the first try); what no note foresaw was the coverage gate and the arch review of core / persistence, fixed by agent 4. 1,099 lines (size M) for 14.7 $: one module per window when it runs alone. |
| 2026-11-29 | (I9) Sound identity, audio tests | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, beside M4 | 3 agents in one orchestrator session and one window (14:05-14:46), 0 dead: agent 1 at about 176k after 11 minutes (baseline, harness; it passed 165k without measuring itself and had no commit at all until the orchestrator's watcher fired at 170k and sent the CHECKPOINT); agent 2 at 152k after 11 minutes (harness tests, faction recipes, unit responses); agent 3 the motion loops, docs and finish at about 160k in 15 minutes | low: agent 2's handoff review: the note was exact (it warned of the old 0.9 peak in `SynthTests`); agent 3: no re-reading needed. Two agents in a row (M3 agent 1, I9 agent 1) reached 170k+ before measuring: the watcher at the agent's cap - 5k is the real safety net, and the second prompt now says "every 8 tool calls, WIP after each step". 2,261 lines (above the 1,500 target) in three runs. |
| 2026-11-29 | (M4) Weapon rules from blueprints | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, beside I9 | 4 agents in one orchestrator session and one window (14:05-14:57), 0 dead: agent 1 CHECKPOINT at 156k after 8 minutes (baseline, FA rules from the FAF database, step 2a, untested); agent 2 at about 150k after 9 minutes (step 2, defaults = today proven); agent 3 at about 157k after 10 minutes (FA data in 59 blueprints by one script, data tests, coverage); agent 4 the scenario, the re-baseline and the finish at about 151k in 19 minutes | low: each handoff review says the note was accurate and its numbers matched on rerun; the one miscount (agent 3's "153 of 486 duel cells" also counted the margin tables: 58 of 216) was caught by agent 4. A 795-line module took four runs: the reading phase (FAF data, five sim files) filled agent 1. |
| 2026-11-29 | (M2) Economy priorities | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, beside E2 | 3 agents across two orchestrator sessions (9857cca8, c4026182 after a `/clear`) in one window, 0 dead: agent 1 at about 170k after 11 minutes (baseline, plan, half of step 2, not building; started with a pointer to the prompt file, so `--self` could not find its tag: the watcher caught it); agent 2 CHECKPOINT at 158k after 18 minutes (steps 2-3, coverage, the re-baseline proven); agent 3 the snapshot breakdown, scenario, docs, re-baseline commit and finish at about 165k in 17 minutes | none: agent 3's handoff review says the note was accurate (build green, proof log present, TODO order right); one gap: `dn.sh` fails in a `git archive` copy of main (DEV_GUIDE pitfall). 1,057 lines (size M, the track said S) for 10.6 $. |
| 2026-11-30 | (E2) Nav data for big maps | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, beside M2; finishing agent low (150k) on Sonnet 5.5, effort high | 5 agents across three orchestrator sessions (9857cca8, c4026182, 2cb4ee13) and two days, 0 dead: agent 1 at about 190k (baseline, plan, step 1; started with a pointer to the prompt file, so `--self` found no tag and the watcher caught it); agent 2 CHECKPOINT at 157k (setup build, out of the saves, occupancy log); agent 3 at 158k (sector labels, portals, byte-bounded cache, cell budget); agent 4 at 157k (the load fix, `SolveBatch`, scale-probe rows, docs); agent 5 finished at 72k in 7 minutes (17 calls: savebench pairs, merge gate, report) | low: nothing was redone; each note named its commits and numbers. Agent 4 found a seam bug the earlier runs left (the `[NoSave]` budget read 0 after a load) because it ran the save tests on the compacted graph. 760 lines for 13.4 $: the compaction was dense work (17.6 $ / 1000 lines, about twice a feature module). The finishing task fitted Sonnet 5.5 again. |
| 2026-11-30 | (V13) Art direction, first pass | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, beside U3 | 3 agents across two orchestrator sessions (2cb4ee13, fdf56e82), 0 dead: agent 1 CHECKPOINT at about 155k (its reading phase cost 114k: baseline, shot-list file, parser, sheet layout, child capture); agent 2 at about 155k (driver, final shot list, palette rule, desert cracks); agent 3 finished at about 164k (biome presets, docs, merge gate, report) | low: nothing was redone; agent 3 read only the note and the ranges it named, and the note's judgement of the earlier sheet held. A client module of 572 lines took three runs because the reading phase of a look task is large (rendering docs plus the shaders and rules it tunes) and every sheet Read costs context: one sheet instead of thirty shots kept it to three. |
| 2026-11-30 | (U3) Fidelity pass A: structures | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, beside V13; finishing agent low (150k) on Sonnet 5.5, effort high | 5 agents across two orchestrator sessions (2cb4ee13, fdf56e82), 0 dead: agent 1 at about 174k, past its 165k cap (baseline, defences, strategic, shields); agent 2 CHECKPOINT at 147k (intel, economy, factories); agent 3 at 151k (tests on old numbers, docs, step-6 checks); agent 4 at 160k (scenarios, the Guard key, the re-baseline); agent 5 finished at 79k (AiTech test, merge tier, report), cut once by the 5-hour limit at 41k and resumed by SendMessage 11 hours later with nothing lost | low: nothing was redone; each note named its commits, its numbers and the next failing check. A data module of about 1,100 lines took five runs because every data group breaks tests and scenarios that hold old numbers, and each check (fast tier, AI matches on 3 seeds, duels, scenarios, coverage) is long output: the checks, not the data, filled the contexts. 13.7 $ / 1000 lines. |
| 2026-11-30 | (A7) Test helpers and suite hygiene | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, beside A5 | 3 agents in one orchestrator session (e5779552), 0 dead: agent 1 CHECKPOINT at about 157k (baseline, `TestWorld`, the scenario `dead` fix); agent 2 at about 157k (20 rewrites, timing ratios, trx report; its background measuring run stopped by message so agent 3 could start in the same worktree); agent 3 finished at about 157k (AI checks over seeds, seek calibration, shard weights, docs, gates, report) | low: nothing was redone; each note named its commits, numbers and what was unverified. A tests-and-tools module of 950 lines took three runs because its checks are the longest outputs in the project (full sim suite, `check.py merge` and `nightly`, AI games over 8 seeds); agent 2 went from 57k to 157k in 40 tool calls. 10.7 $ / 1000 lines. |
| 2026-12-16 | (track C, C2) The owner's CAD model drawn at rest | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus 5.5 xhigh, after ~900 unbuilt lines an owner session wrote itself (stopped by the owner: orchestrator + agents only) | 2 agents in two orchestrator sessions (a2a430e7, d48673cd after a `/clear`), 0 dead: agent 1 CHECKPOINT at ~162k after 55 calls (the WIP built and wired, team share, sandbox tab, 6 tests, docs; only the CAD tests run); agent 2 finished at 146k in 20 minutes (95 calls: heading check, close-up, perf-log, contact sheet, docs, full suites) | low: nothing redone; agent 2 found what the note missed: C1's `CadManifestTests` broken by agent 1's manifest change (it had run only the CAD tests) and client.md lacking `--cad` (the first `arch.py review` failed). 1,338 lines over main for the module. |
| 2026-12-22 | (track C, C3) Joint poses, clips, debug tools | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus xhigh; the orchestrator tried the CAD library's API read-only before the brief | 2 agents in one orchestrator session (00f37ccf), 0 dead: agent 1 CHECKPOINT at 166k after only 27 calls (8 minutes: pose, clips, markers, animator, golden fixture, hook); agent 2 stopped at 166k after 53 calls (17 minutes: overlay, sandbox clips, sheets, video, docs), and the orchestrator ran the last checks itself (merge of main, gate, `arch.py review`) instead of a third agent | low: nothing redone; the note's guess about the overlay bug was wrong (the studio's pixel read, not the overlay), its TODO order right. About 2,060 lines over main, fixture included. |
| 2026-12-22 | (track C, C4) Drivers, aim, recoil, secondary motion | module agents medium (200k, CHECKPOINT 165k), no coordinator, Opus xhigh; the module split in two parts before the start | 4 agents across four orchestrator sessions (2ee11041, 7e3eec44, 8d024e59, bef121af), 0 dead: agent 1 finished part a (aim); agent 2 closed at 173k with the code of part b committed but nothing looked at (the owner's weekly quota); agent 3 CHECKPOINT at 167k after 76 calls in 18 minutes (screen checks, tuning, sheet); agent 4 finished at 157k after 57 calls in 11 minutes (two tiles retaken, docs, merge of main, suites) | low: no code was redone. Two of the six tiles agent 3 left (rebuilt after its last look) did not show what their label said (no flash, no visible recoil): the orchestrator saw it by looking at the sheet itself, and agent 4 found the cause (a short `--live` is eaten by the first slow frame). The docs of part a waited for the last agent |

## What a module costs (measured 2026-10-10 → 2026-12-08, before the token ledger was removed)

For sizing a brief; list prices. The full tables: `git show 261e829:docs/LESSONS.org`, chapter "Costi".
- 6-9 $ per 1,000 lines up to wave 13, 10-12 $ in waves 14-17. New code with a written contract costs 1-5 $, code that touches many existing
  systems 2-4 times as much, AI work 13 $ and more every round (it costs in turns, not in lines).
- The context costs more than the code: 97 % of the tokens are re-reads, so the cost follows the size of the context times the number of calls.
  A session without a cap costs three times as much per call.
- Successors are a third of the spend (51-78 % of a wave from the 9th on), the orchestrator a quarter. Each extra agent pays its start again.
- Two agents at a time hold about 2,000 merged lines per usage window. A Fable 5.2 call costs twice an Opus 5.5 call.
- To close a module, a list of checks with the expected values counts more than the model.

## What the architecture docs are worth (measured 2026-12-22 at the owner's request)

Question: how much do ARCHITECTURE.md + architecture/ save against deducing the concepts from the code? Data: 153 agent transcripts of
2026-11-25 → 12-22 (141 edit code), and one test of six module questions answered first from the code, then from the docs.
- **Cost**: about 6 % of the agents' spend counting every call made for them (1.7 % counting only their text); about half is reading, half writing
  and the gate. A third of what is read is read only to update it.
- **Use**: before the first edit the median agent reads 0 tokens of them (first agents of a module 1.8k, successors 0: they read the handoff)
  against 9k of code. ARCHITECTURE.md, which every new agent is told to read whole, was opened by 6 agents; naval, transport, game-options and
  sandbox by one or none for understanding.
- **Saving**: six questions cost 17.2k tokens from the code and 13.2k from the docs (-23 %), in the same number of steps. The code answers well because
  20 % of it is `///` comments, which are abstract documentation already, next to what they describe. Where one class header explains the mechanism
  (tick order, economy, path requests) the doc repeats it. It wins where the answer is spread over many files (reconnect: half the
  tokens and complete) and for what no code says: why, limits, "never do this" (no depth after the composite, `[NoSave]` reads 0 after a load).
- **Balance**: on tokens about even or slightly at a loss, because an agent that must change the code reads it anyway; the gain is in errors avoided,
  which this did not measure. Limits: one reader, six questions chosen by the reader, no A/B between agents.
- **Upkeep grows**: from 2,817 lines (2026-11-24) to 4,508 (+60 %), while the source grew from 84,654 to 110,485 lines (+31 %).
- **Decided** (owner, 2026-12-22): the docs keep contracts, flows across files, formats, reasons and limits; what a `///` header says is dropped
  as each area is touched; an ordinary commit is no longer refused, the merge is. The rules: ARCHITECTURE "Keeping these docs true".

## Usage limits

The account hits usage limits about every 2–5 hours, and the agents stop wherever they are. After the reset:
1. Commit the leftovers in every dirty worktree as `WIP` (the work is never lost, even if it doesn't compile).
2. In the same orchestrator session: resume each agent under ~200k context with SendMessage, and tell it which of
   its sub-agents were cut off (and their context sizes). Replace bigger ones with fresh agents plus their handoff
   note.
3. In a new orchestrator session, old agent ids don't carry over. A session resumed with `--resume` keeps them.
   Without the ids, start a fresh agent in the existing worktree path.

**How big a window is** (measured 2026-10-16 with a tool of the token ledger, removed 2026-12-22; input-side tokens,
mostly cache reads, of every session and agent of the project):
- every 5-hour window ended at about **40–60M tokens** (250–650 model calls), at any hour of the day or night:
  steadiest measure, about **20–23 $** of input-side list price per window (cache reads 0.2 $/M, cache writes 5 $/M),
  so bigger contexts mean fewer calls per window. (A first version of the script claimed bigger evening windows:
  a bug with resets after midnight, fixed.) The weekly limit (resets Thursday 10:00) came at about **716M tokens**
  (about 280 $), so roughly 13 windows per week.
- On 2026-10-16, 2 agents (plus at times one sub-agent and the orchestrator) used the 10:40 window in 63 minutes
  (606 calls, 80M tokens, 22 $), and finished and merged three agents in it.
- On 2026-10-15 15:01, 12 agents resumed together (5 agents + 7 sub-agents, many with 200k contexts whose cache had
  expired) used the whole window in 9 minutes; on 11:00 the same five agents used it in 20 minutes.
- A window holds a fixed amount of work, whatever the number of agents: more agents in parallel only make the window
  end sooner, and each one is cut and needs a resume (about 1 $ of start-up reading each, plus its cache rewrite).
  So each orchestrator runs **at most 2 agents at a time, sub-agents counted** (owner rule since 2026-11-10, per
  orchestrator since 2026-12-22; until 2026-11-10 waves 6-8 ran 2 coordinators plus their sub-agents), and sizes each brief
  to finish within one window. Parallel orchestrators share the window, so with 4 agents it ends about twice as soon: WIP
  commits and notes current at every step.
- **Parallel orchestrators share the machine too**: before a merge gate or a timing run write one line to the other session
  (`ListAgents`, `SendMessage`); a session that needs quiet timings asks for a window (about 10 minutes) and says when it is over.
  Before starting a module, check that no running agent of another session owns the same files.
- **On Fable 5.2 a window is about 5 times smaller** (measured 2026-11-10 from the transcripts' usage fields; all
  numbers above are for Opus 5.5). The session and its agents ran on Fable 5.2 (the owner's `/model` choice; agents
  inherit it): the 13:00 window ended after 129 calls and 10M tokens of this project (plus 2.3M of another session
  of the owner), the 18:00 window after 93 calls and 7.7M (plus 1.9M elsewhere). That was 8-10 minutes of
  2 coordinators + 2-3 sub-agents each time, and every resume first pays the re-read of each agent's context.
  Per window (`windows.py`, lines added by the work done in the window): the last five Opus 5.5 windows (Oct 23-24)
  each held 480-670 calls, about 30 $ at list price and 800-4,000 lines (2,500 on average); the two Fable 5.2 windows
  95-128 calls, about 12 $ and 200 and 830 lines. So a Fable window holds half the list-price dollars and, at twice
  the price per token, a fifth of the work.
  Decided by the owner on 2026-11-10 (replaced on 2026-12-24: Sonnet at medium effort for all; how much a window holds on it is not measured yet): agents on Opus 5.5 (`model: "opus"` in every Agent call; about 5 times more
  agent work per window, as in waves 1-7a). Fable 5.2 stays for the orchestrator and for pieces of class high or
  critical. Check again at the merge of 7b and 8a whether the work done on Fable 5.2 was much better.

**When a window resets.** Only the limit message ("resets 12am") or the owner's `/usage` tells it; `windows.py`
knows the resets of the windows that were hit, not of the current one. On 2026-11-11 the orchestrator worked out
"previous reset 18:00 + 5 h = 23:00" (first call of the project 18:09) and scheduled the next agents for 23:04 with
CronCreate; the window in fact reset at 00:00, and at 23:02 it had 1 $ left. So schedule a start for the reset time
of a limit message, or one hour later than the estimate, and let the job first make one small call: if the limit
message comes, its time is the real reset. A CronCreate job survives `/clear` (same process) but not a restart of
Claude Code, and fires only while the session is idle. Its prompt must be self-contained: a `/clear` keeps the job but drops the
transcript, so a ready agent prompt goes in a file the job names (2026-11-12: the 8b-3 prompt in the scratchpad of
session e3d118ad). A job runs on the session's model: on 2026-11-12 the 06:07 job fired in a session on Fable 5.2
whose usage had run out and did nothing, unseen until the owner came back at 10:40.
The same mistake again on 2026-11-12: the window was put at 10:00-15:00 (on the hour, as `windows.py` prints it),
but the first calls were 10:34-10:41 and it reset at 15:40; the 15:07 job passed its checks (no hit yet) and its
module agent was cut after 28 minutes. Windows do not start on the hour: the estimate is the first call after the
previous reset + 5 h, and the job's "one small call" check does not help while the old window still has some usage.

## Resuming (new orchestrator session)

1. Read the newest `.claude/handoff-<topic>.md` of your topic, then ROADMAP "▶ NEXT STEPS".
2. Make sure no other orchestrator session is running. It happened on 2026-10-14: a second session found main
   moving under it. Check `ps -eo etime,args | grep claude`, `git log --oneline -5` and the times of the recent
   session transcripts in `~/.claude/projects/-run-media-marco-RTS/` (before 2026-10-23: `-run-media-marco-Volume-D-RTS`;
   sessions started with another config dir write to `$CLAUDE_CONFIG_DIR/projects/-run-media-marco-RTS/`, e.g.
   `~/.claude-nemcla` since 2026-11-16: `agent_ctx.py` and `handoffs.py` read every such home).
3. `git log --oneline -5`, `git worktree list`, `git branch`.
4. For each worktree: is it finished (report written, clean tree, final commit) or does it need a fresh agent
   (read its `.claude/handoff.md`)?
5. Continue with the merges and the next wave as the NEXT STEPS say.

## Sub-agents

Since 2026-11-10 a module agent does its module itself: there is no coordinator, which cost a third of 6a, 6b and
7a. It starts a sub-agent (general-purpose, `model: "sonnet"`, `effort: "medium"`: "Lifecycle of a wave" step 3)
only for separable content with a written contract
(blueprints, unit models, tests), not to split a feature into sim and client. Sub-agents count toward their
orchestrator's limit of 2 agents at a time, so the orchestrator writes in the prompt how many the agent may run at once: 1 when it runs
alone, 0 when two module agents run. Rules for a sub-agent:
- they work in the parent's worktree (absolute path, no isolation flag), on disjoint files;
- only one `dotnet build`/`dotnet test` runs at a time per worktree: use `tools/agents/dn.sh` (see DEV_GUIDE);
- they commit only their own files: `git add <files> && git commit -m "..." -- <files>`;
- a cap sized like any agent's ("Sizing an agent's context cap", default 150k); short reports; before finishing or stopping, the essentials go to `.claude/notes/<piece>.md`.

Sub-agents cannot write outside their worktree, e.g. the orchestrator's private folder. That's why reports go to
`<worktree>/.claude/agent-report.md`.

## Review of the process rules (2026-11-10)

The owner asked whether the rules in "Owner decisions" and this way of orchestrating are right or harmful. The
answer, checked against the token ledger (numbers: chapter "Costi", now only in git; harm to the result: the
fragmentation table above): **the framework is right. Three choices cost throughput (work done per usage window).
None of them measurably hurt the result, except in the AI tuning of (k).** The table judges the rules as they stood
before the changes at the end of this section.

| Rule | Verdict | Evidence |
|---|---|---|
| Durable knowledge in `docs/`, handoff notes, WIP commits (2026-10-14, 2026-10-16) | Right, the most valuable one. | At least 25 session limits, one weekly limit and a 17-day account block: each time the work went on from ROADMAP "NEXT STEPS" and the notes, and no committed work was lost. |
| Context cap sized by the task (2026-10-16) | Right. | The context re-read per step went from 209k to 93k tokens and the cost of a step from 0.117 $ to 0.049 $. In the fragmentation table the harm is none or low in 7 rows of 8, and medium for the (k) stall diagnosis and for (k) as a whole. |
| Token ledger (2026-10-15) | Right. | Documentation and cost analysis are 4.5 % of the spend (32 $ of 718 $), and nothing in this review could be judged without it. |
| Agents may start sub-agents (2026-10-12) | Harmful as a general rule. | Point 1. |
| As many agents as needed, in parallel (2026-10-10) | Harmful under a subscription. | Point 2. |
| Agents inherit the session's model (not a written rule: the owner's `/model` default) | The most harmful one today. | Point 3. |

The weak points:

1. **The relay between agents spent what the cap saved.** A step got 2.4 times cheaper, but 1000 lines took 28
   steps in wave 1 and 177 in wave 6, and cost 3.3 $ and 8.6 $. Part of that is the project growing (more code to
   read, more checks); how much the relay alone weighs is not measured. What is measured:
   - resumes and successors are 28 % of the total spend;
   - a module went through 1 agent in wave 1 and through 9-11 in waves 5 and 6;
   - the coordinator is a third of the cost of 6a, 6b and 7a.

   The coordinator layer follows from two rules together: with a 150k cap a module of 2,500-3,500 lines does not
   fit in one agent. Fewer hands cost less: 7a (4 agents, 1,515 lines) 6.9 $ per 1000 lines, 6b (5 agents) 7.2 $,
   6a (13 agents) 9.6 $. Sub-agents pay off on separable content with a written contract: Cybran, 20 agents, 4.9 $.
   So the cap stands on the quality of the result and on cheaper cuts, not on savings: per line it was
   cost-neutral (wave 6 8.6 $, wave 5 8.2 $).
2. **Parallelism gains nothing under a usage limit.** A window holds a fixed amount of work ("Usage limits"), so
   more agents only end it sooner, and every agent that is cut needs a resume. Twelve agents resumed together used
   a window in 9 minutes (2026-10-15), and resumes were 57 % of the cost of wave 5. "Usage limits" already says "at
   most 2 agents at a time, without sub-agents", but waves 6-8 ran 2 coordinators plus their sub-agents (4-5 agents
   at a time on 2026-11-10): the written rule and the practice disagreed (change 3 below).
3. **The model weighs more than any rule.** On Fable 5.2 a usage window holds about a fifth of the agent work of
   an Opus 5.5 window ("Usage limits"; LESSONS "Fable 5.2 costa il doppio per passo").

Two more observations:
- **Tuning does not work as a relay.** (k) took 11 coordinators one after another and 76.6 $ (19.6 $ per 1000
  lines, the dearest module) and left its goals unmet. The raised cap of 2026-10-16 reduced the re-reading but did
  not change the outcome: the next step there would have been an AI design change (wave 9a, removed from the plan by the owner on
  2026-11-11: improving the AI is no longer a goal; taken up again on 2026-11-16 as the rule for A8-A13, stopped again on 2026-12-24, ROADMAP2
  section 3), then few measuring rounds that
  re-read only summaries.
- **Bookkeeping** is cheap over the whole project (the 4.5 % above), but on 2026-11-10 it was 12 $ of the day's
  39 $ (three waves of cost tables brought up to date, on Fable 5.2), against 18 $ of module work.

**Changes. The owner approved all four on 2026-11-10 ("effettua le modifiche consigliate"). They are binding: see
"Owner decisions", "Lifecycle of a wave" steps 1, 3 and 7, "Usage limits", "Sub-agents" and AGENT_RULES.** In
order of effect:
1. (Replaced on 2026-12-24: Sonnet at medium effort for all.) Agents on Opus 5.5 (`model: "opus"` in the Agent call). Fable 5.2 for the orchestrator and for pieces of class
   high or critical (diagnosis, desync hunts). Check again at the merge of 7b and 8a whether the work done on
   Fable 5.2 was much better.
2. One agent per module, no coordinator: modules of about 1,500 lines (the size of 7a), cap 200k. Sub-agents only
   for separable content with a written contract (blueprints, models, tests). The price: more and smaller merges
   for the orchestrator.
3. At most 2 agents at a time, sub-agents counted, and no start when other sessions of the owner have already
   used part of the window (as on 2026-11-10 14:08). Since 2026-12-22: 2 for each orchestrator ("Owner decisions").
4. (Dropped 2026-12-22 with the token ledger.) Bring LESSONS "Costi" up to date every 2-3 waves instead of after every wave (`summary.org` is always
   current). This was the weakest of the four: earlier on 2026-11-10 the owner had asked for these tables to be
   kept current, and chose this cadence with the other three.

## Where things live

| What | Where | Lasting? |
|---|---|---|
| Documentation (all of it) | `docs/` (this folder), `CLAUDE.md` | yes, in git |
| Agent/orchestrator tools | `tools/agents/` (build lock, context monitor), `tools/ai-lab/` (AI test matrices) | yes, in git |
| Architecture docs gate | `tools/arch/arch.py`, `tools/git-hooks/commit-msg`, `tests/Shared/ArchitectureDocsTests.cs`; the Claude Code hooks in `.claude/settings.json` (DEV_GUIDE "Architecture docs gate") | yes, in git (the hooks file is local) |
| An agent's working notes and final report | `<worktree>/.claude/handoff.md`, `<worktree>/.claude/agent-report.md` | until the merge; then the report goes into HISTORY.md |
| Screenshots, saves, replays | `screenshots/`, `saves/`, `replays/` | local only (gitignored) |
| AI matrix logs | `<worktree>/.claude/ai-lab/runs/<tag>/` | local only |
| Session transcripts, private memory | `~/.claude/projects/-run-media-marco-RTS/` (older sessions: `-run-media-marco-Volume-D-RTS/`; sessions with another config dir: `~/.claude-nemcla/projects/-run-media-marco-RTS/`) | private. Memory holds only pointers to these docs and how-to-work preferences. |
| Scratchpads | `/tmp/claude-1000/...` | **wiped on reboot**: never keep anything important there |

## Incidents worth remembering

- **Stray `.gitignore` rewrite (wave 4):** an unknown sub-agent rewrote main's `.gitignore`. It was reverted. Since
  then sub-agents commit only their own files. Before merging, check `git status` in main.
- **Locked build (wave 4):** four orphaned MSBuild nodes held the shared build lock forever, and every build in that
  worktree hung. The fix is `flock -o` with MSBuild node reuse off: `tools/agents/dn.sh`. Killing the orphaned
  processes was left to the owner.
- **Two orchestrators (2026-10-14):** a new session started while the previous orchestrator was still merging into
  main. Hence step 2 of "Resuming".
- **Disk remounted (2026-10-23):** the data partition, mounted until then at `/run/media/marco/Volume D` (owner marco),
  came up at `/run/media/marco` as root (`fuseblk`, `user_id=0`), so the repo moved to `/run/media/marco/RTS`. Git
  refused it ("dubious ownership": fixed with `git config --global --add safe.directory <path>` for main and each
  worktree), the worktrees pointed at the old path (`git worktree repair <new paths>` from main), and Claude Code
  filed the transcripts under a new project key (`-run-media-marco-RTS`; the ledger and `handoffs.py` also read the
  old folder). New worktrees need their own `safe.directory` entry.
- **Isolation worktrees refused (2026-11-12):** both Agent calls with `isolation: "worktree"` failed with "git could
  not be run to resolve it": Claude Code creates the worktree and then runs git in it, which git refused for the
  same ownership reason, before any agent could add its entry. Fixed for good with one prefix entry (git 2.46+):
  `git config --global --add safe.directory '/run/media/marco/RTS/.claude/worktrees/*'`. The two empty worktrees
  of the failed calls stay behind, locked: `git worktree unlock`, `git worktree remove`, `git branch -d`.

- **A second Claude home (2026-11-16):** the owner ran the orchestrator with `CLAUDE_CONFIG_DIR=~/.claude-nemcla`
  (another account). Its transcripts are under `~/.claude-nemcla/projects/`, so `agent_ctx.py` found no agent (no
  watcher, no `--self`) and the token ledger had no rows for the session. Since c8c6372 `agent_ctx.py`, `handoffs.py`
  and `ledger.py` read every home (`~/.claude`, `~/.claude-*`, `$CLAUDE_CONFIG_DIR`). The private memory folder of a
  new home is empty: the docs are the memory.
- **`cd` into a worktree (2026-11-16):** a `cd <worktree> && ...` in the orchestrator's own shell made Claude Code
  switch the session's primary working directory to that worktree: new agents would have started there, and a new
  isolated worktree could have branched from the module's branch. Use `git -C <worktree>` or a subshell
  `( cd <worktree> && ... )`. A `cd /run/media/marco/RTS` in a command of its own switched it back.
- **Small usage windows, and the orchestrator's share (2026-11-16, the second account):** a 5-hour window held 27
  minutes of work with the orchestrator and two module agents on Fable 5.2 at xhigh, and 40 minutes with the agents
  on Opus 5.5 (one on Fable 5.2). The orchestrator on Fable 5.2 with a context of 100-180k was about 45 % of the
  first window (45 calls, 5.2M cache-read tokens): each call re-reads the whole context. Few orchestrator calls,
  batched commands, a restart at 200k. Two agents were cut with a WIP commit minutes old and lost nothing; one was
  cut after 8 minutes with nothing saved: every prompt now says "WIP commit + note lines after each step".
- **A module in pieces (2026-11-16, 12b-2 and 12c-1):** a module agent at xhigh fills 150-180k in 8-15 minutes on
  Fable 5.2 and on Opus 5.5 alike (750-1,400 lines written), and does not always stop by itself. What worked: cut
  the module by milestone, one fresh agent per piece, each ending with a word (TESTS DONE, DOCS DONE, MODELS DONE);
  the prompt names the two files to read (the note, the rules) and forbids a reading phase; the next piece's prompt
  is written from the note; ready prompts for the pieces left are kept in `.claude/prompts/<module>-pieces.md`.
