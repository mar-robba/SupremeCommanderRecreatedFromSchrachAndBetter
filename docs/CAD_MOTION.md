# From shape to motion: the method for a CAD model (track C, G5)

How ANY model of the owner's library goes from its 3D shape to the way it moves: what the modeller declares, what the code
infers, how it is checked, what to do when a check fails. Code contracts: architecture/rendering.md "CAD models"; flags:
COMMANDS.md "Models: studio, CAD". No playable unit comes out of this (roadmap2/track-C-cad-models.md 0a).

## 1. What the modeller declares (the library's two files)

| file | holds | needed for |
|---|---|---|
| `NAME.glb` | rigid pieces with a path and a material of the library; metres, Z up, front +X | the shape, colours |
| `NAME.cinematica.txt` | per joint: name, parent, rotation or slide, **pivot**, **axis**, rest, **min, max**; which piece hangs from which joint; optionally clips (keys per joint) and tracks (`cingolo`, `pattino`) | every motion |

Rules that the rest depends on:
- A joint is where the real mechanism turns: the pivot on the axle, not at the centre of the part.
- Limits are the mechanism's real travel. They are the only source of firing arcs, stride and reach: a wide-open limit is a lie
  the code believes.
- Parents before children by mechanism: a barrel hangs from its mount, a foot from its shin.
- A foot is the lowest geometry of the last joint of its leg; the sheet's ground is z = 0.
- A looping clip ends on the value it starts with.
- Names say what a thing is (recognition reads them beside the geometry).

Optional, in RTS only, beside the glb: `model.json` (roles, drivers, markers, virtual joints, `locomotion`: what recognition got
wrong or cannot know) and `test.json` (health, damage, range of the test unit).

## 2. What is inferred, and from what

| inferred | from | when it is wrong |
|---|---|---|
| colours, team pieces | materials, piece names | `palette`, `team` in `model.json` |
| the role of each joint and its driver | tree, axes, limits, names, materials (`--cad-recognize`, with a reason and a confidence a line) | write the draft (`--write`), correct the line |
| legs, spine, gait, top walking speed | the leg and spine roles, the geometry, the limits | `locomotion` in `model.json` |
| aim arcs, how the hull helps | joint limits between barrel and hull | the limits in the sheet |
| game bones | which joints move something one can see (`--cad-skeleton`) | (nothing to declare) |

Not inferred yet (module G4, paused): caterpillar tracks, wheels, steering, suspension, a gun's barrels spinning with its
shots, a torso. Their joints stand still.

## 3. The procedure

1. Copy the model: `python3 -I tools/models/import_cad.py LIBRARY/uscite NAME --dest cadlab` (the reader refuses a broken
   sheet with the file and line).
2. `--cad-check NAME` (section 4). Fix what it says before looking at anything.
3. `--cad-recognize NAME`: read the reason of every line with low or medium confidence.
4. `--stage NAME --screenshot` (and `--stage-video`): the eye. The checks do not see an ugly motion, a part crossing another or a
   joint that should move and does not.
5. `--sandbox --cad-test NAME`: it drives, aims and fights in the real simulation.
6. Where recognition was wrong: `--cad-recognize NAME --write` (into the model's folder), correct `model.json`, back to 2.

## 4. The checks: `--cad-check NAME|FOLDER|all [--cad-dir DIR]`

Headless; one line per check, `PASS`, `FAIL` or `n/a`, the worst faults under it; exit 1 = a failure.

| check | what it asks | the limit | when it fails |
|---|---|---|---|
| `limits` | every value a clip key or a driver asks is inside the joint's limits (else it is clamped: motion lost) | exact | decide which is true: widen the joint in the sheet, or correct the key / the driver |
| `jumps` | no joint moves faster than a mechanism between two pictures: in the scripted life (30 a second) and in every clip, the seam of a loop included | 720 deg/s (a rotor, i.e. an all-round joint with a `spin` driver: 2700, a quarter turn a picture; not at a loop's seam; a `spin` driver's own rate has the same cap); a slide 2 lengths of the model a second (a recoil is not asked) | a seam: make the clip end as it starts. In a clip: spread the keys. In the scripted life on a driven joint: a wrong axis or role (the aim flips through a half turn). On a leg: a joint path that breaks, see `feet` |
| `feet` | a foot the gait holds down stays where it came down and on the ground, over the whole scripted life; every limb that looks like a leg (hinges down to the ground) is walked by a leg | 2 % of the leg's length across, 1 % up or down | look at the leg's limits and pivots; a wrong leg chain is corrected in `locomotion`. A leg the rig skipped is listed here |
| `pivots` | each joint alone, through its limits: the part stays as near to what carries it as at rest | 3 % of the part's diagonal more than at rest (points of the part, 80 to its diagonal, to the carrier's triangles: the size of the model does not loosen it) | the pivot or axis is off, or the limits let the part travel further than its guide; correct the sheet. A part that is meant to leave (a launched thing) is a fair exception: say so in the model's notes |

What they do not see: parts crossing each other, a joint that never moves, motion that is within every limit and still wrong,
slopes (the feet are checked on flat ground), the real game's turns (the sandbox). A `PASS` is not a look.
