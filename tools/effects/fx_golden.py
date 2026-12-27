#!/usr/bin/env python3
"""Golden values of the effects, computed by the owner's effects laboratory itself.

Usage (from the repo root):
    python3 -I tools/effects/fx_golden.py [--check] [--library DIR]

Writes tests/Rts.Client.Tests/Fixtures/effects/particles.golden.txt, which FxGoldenTests compares with the game's own birth rule, motion and
curves (FxParticles, ParticleSystem.Update), so that the order of the draws, signs and powers are pinned to the source of truth. For every
layer of particles of every imported sheet, from a seed of its own, at place (3, 5, -2), along (0.6, 0.48, 0.64), at the effect's own size:
    strato   EFFECT  LAYER  SEED  SIZE  COUNT         how many are born
    nato     AGE LIFE  X Y Z  VX VY VZ  SIZE TURN TURNRATE  SEED  MIRRORED     the first two, at birth
    passo    K  X Y Z  VX VY VZ  WIDTH  R G B A       the first of them after K steps of 1/60 s, over flat ground at 0
Run it again after import_fx.py. --check: write nothing, exit 1 when the fixture differs.

The laboratory is read only: the script runs itself in the laboratory's environment with `uv run --frozen --no-sync`, without bytecode,
from a temporary folder.
"""
import argparse
import os
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LIBRARY = Path("/run/media/marco/RTSe3D/modelli3dRTS/effetti-speciali")
PLACE, ALONG, ARMY = (3.0, 5.0, -2.0), (0.6, 0.48, 0.64), (0.3, 0.6, 1.0)
STEPS = (3, 6, 18, 45)  # 3: a flash lives 0.1 s, step 6 is its very end


def fixture() -> str:
    from effetti.nucleo.foglio import leggi
    from effetti.nucleo.moto import Dado, avanza, nasce, quante

    def row(*values) -> str:
        return "\t".join(v if isinstance(v, str) else format(float(v), ".9g") for v in values)

    out = ["# golden values of the effects by the laboratory, written by tools/effects/fx_golden.py"]
    seed = 1000
    for path in sorted((ROOT / "data/effects/sheets").glob("*.effetto.txt")):
        effect = leggi(path.read_text(encoding="utf-8"))
        for layer in effect.particelle:
            seed += 7919
            dice = Dado(seed)
            count = quante(layer, effect.taglia, dice.tira())
            out.append(row("strato", effect.nome, layer.nome, str(seed), effect.taglia, str(count)))
            grains = [nasce(layer, dice, PLACE, ALONG, effect.taglia) for _ in range(2)]
            for g in grains:
                out.append(row("nato", g.eta, g.durata, *g.posto, *g.velocita, g.misura, g.giro, g.rotazione, g.seme, str(int(g.specchio))))
            g = grains[0]
            for k in range(1, max(STEPS) + 1):
                if not avanza(g, 1 / 60, lambda x, z: 0.0):
                    break
                if k in STEPS and g.eta >= 0:
                    out.append(row("passo", str(k), *g.posto, *g.velocita, g.larga(), *g.colore(ARMY)))
    return "\n".join(out) + "\n"


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--library", type=Path, default=LIBRARY)
    ap.add_argument("--inner", type=Path, help=argparse.SUPPRESS)
    a = ap.parse_args()
    if a.inner:
        a.inner.write_text(fixture(), encoding="utf-8")
        return 0
    with tempfile.TemporaryDirectory(prefix="fx_golden_") as tmp:
        out = Path(tmp) / "out.txt"
        subprocess.run(["uv", "run", "--frozen", "--no-sync", "--project", str(a.library), "python", str(Path(__file__).resolve()), "--inner", str(out)],
                       cwd=tmp, env={**os.environ, "PYTHONDONTWRITEBYTECODE": "1"}, check=True)
        text = out.read_text(encoding="utf-8")
    dest = ROOT / "tests/Rts.Client.Tests/Fixtures/effects/particles.golden.txt"
    same = dest.exists() and dest.read_text(encoding="utf-8") == text
    if not a.check:
        dest.parent.mkdir(parents=True, exist_ok=True)
        dest.write_text(text, encoding="utf-8")
    print(f"{text.count(chr(10) + 'strato')} layers; {'same as' if same else 'differs from' if a.check else 'written to'} {dest.relative_to(ROOT)}")
    return 1 if a.check and not same else 0


if __name__ == "__main__":
    sys.exit(main())
