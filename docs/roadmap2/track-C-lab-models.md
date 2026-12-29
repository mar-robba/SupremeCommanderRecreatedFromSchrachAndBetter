# Track C — finished models from the laboratory (module TX1)
> Part of [track C](track-C-cad-models.md). Written 2026-12-29. It takes the place of the texture plan T1-T5
> ([track-C-textures.md](track-C-textures.md)), which is on hold and under discussion: start none of its modules.

## 1. The owner's decision (2026-12-29)
The game is only an engine that represents models, effects and the rest, through a contract. Shape, optimisation, textures and motion are made in
the laboratory (`modelli3dRTS`), by hand too. Verbatim: "non serve che mi fai gli algoritimi di automazione e traduzione non servono io voglio solo che
dato il modello anche fatto a mano nel laboratorio tale possa essere rappresentato nel gioco passandogli il proprio contratto i porpri dati le proprie
immagini etc".

So: no automatic UV, bake, paint or optimiser is built for this. Textures are made on the optimised model, because its surfaces are not those
of the original.

| Laboratory | Game |
|---|---|
| shape, levels of detail, UV, images | picks the level, loads and lights the images |
| joints, limits, clips, what each joint is for | moves them by what happens in the match: aim, foot on the ground, recoil |
| which pieces take the army's colour (postponed, "Postponed" below) | puts the colour (not for now) |
| a package that follows the contract | refuses what does not, naming file, object and reason; guesses nothing |

**The contract** has one home: `modelli3dRTS/modelli-gioco/docs/contratto_modello.md` (Italian). What the reader does with it:
[rendering.md](../architecture/rendering.md) "CAD models".

## 2. TX1: the game shows a finished model
Branch `owner/cad-textured`. One agent after the other, Sonnet, medium effort.

| Step | What | State, 2026-12-29 |
|---|---|---|
| 1 | Reader: any standard glb with free, unique object names; the sheet binds them with `oggetto`; sheet and `model.json` optional | done (facd7329) |
| 2 | Images inside the glb: colour, relief, finish, own light; PNG, square, at most 2048 | done (cb11767a) |
| 3 | Drawing on Vulkan, near and small path; nothing new on OpenGL | done on the stage (248bfc24) |
| 4 | Looked at in the sandbox: near, far, army colour, shadow, wreck, building, cloak, levels with their own images | done: images and levels right near and far; half built, cloaked and wreck show one colour a piece, no images |
| 5 | Speed, memory, docs, merge gate | done: no loss measured (paired runs, 50 `carro_hover`: -1 % fps, inside the scatter); plain-model shots identical; a model with three 1024 images takes 16 MiB of card memory |
| 6 | One review, merge into main, contract text aligned to what the game reads | to do |

**Finished when**
- a model made by hand is shown in stage, sandbox and match without edits to its files, and its images stay on the piece when a joint turns;
- models without images are drawn as before: 0 pixels of difference;
- 50 `carro_hover` lose at most 3 % (before: 192 fps, GPU 4.97 ms, Release, 1920x1080, performance profile, mains);
- each refusal of the contract has a test;
- the owner has seen it.

## 3. After TX1 (nothing here is decided: the owner chooses)
- The first real model with images made in the laboratory: the 17 light models have none, so they stay in plain colours until then.
- Compressed images on the card, if the memory of many textured models asks for it.
- The optimiser and the importer (`tools/models`) leave the game's repository for the laboratory: the owner's direction of 2026-12-29. Other sessions use
  them today; ask before removing.
- T1-T5: resumed, changed or dropped.

## Postponed
- **Team colour (owner, 2026-12-29):** laboratory / CAD models are to be drawn as the laboratory defines them, with no team colour and no automatic assignment of it for now; it
  comes back later, once textured and playable models exist. Do not extend it. The game reads `team` and ignores it (`CadAsset.TeamColour`, rendering.md "CAD models").

## 4. Found on the way
- This raylib build decodes no JPEG: the contract says PNG.
- `--model-swap` lowercases the blueprint id and looks it up exactly, so an id with capitals (`cybran_commander+CloakingGenerator`) cannot be swapped (older than TX1).
- `flangia_pbr.glb` and `pistone_pbr.glb` of the laboratory have an all-black colour image, and hold the bake mesh over the detailed one: to be repaired there.
