#!/usr/bin/env python3
"""Golden values of a CAD model's animation, computed by the owner's CAD library itself (track C, C3).

Usage (from the repo root):
    python3 -I tools/models/cad_golden.py [NAME=carro_hover] [--check] [--library DIR]

Writes tests/Rts.Client.Tests/Fixtures/cad/NAME.golden.txt, which CadPoseTests and CadClipTests compare with the game's own maths
(CadClip, CadPose), so that signs, pivots, joint order and key interpolation are pinned to the source of truth:
    valore  CLIP  JOINT  T  VALUE                    Traccia.valore every 0.25 s of every clip, every joint it keys
    posa    POSE  JOINT=V ...                        a pose given to Assieme.in_posa (the other joints at rest)
    punto   POSE  INDEX  PATH  "X Y Z"  "X Y Z"      a point fixed on a piece: at rest, and in that pose (CAD mm)
A piece's points are its rest bounding box's centre and that centre moved 500 mm along each axis, so rotations show;
the posed ones go through the piece's rigid motion (posed placement x inverse of the rest one, OCCT doubles), checked
here against three real vertices of the posed solid. (Not the posed bounding box: a rotated solid's box is not the
rotated box.) Run it again after a re-import (import_cad.py): the header holds the sheet's SHA-256 and a test compares it.

--check: write nothing, exit 1 when the fixture differs.

The library is read only: the script runs itself inside the library's environment with `uv run --frozen --no-sync`,
no bytecode, from a temporary folder, and compares the library's file list (sizes, times) before and after. It also
refuses to write when the library no longer describes the sheet the game ships.
"""
import argparse
import hashlib
import os
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LIBRARY = Path("/run/media/marco/RTSe3D/modelli3dRTS")
STEP = 0.25
OFFSET = 500.0
PIECES = {
    "carro_hover": [
        "torretta/bustle", "torretta/cannone_sx/rotaie", "torretta/cannone_dx/rotaie",
        "torretta/lanciamissili/missili", "torretta/remota/arma/rotaie", "remota_sinistra/arma/rotaie",
        "torretta/botola/coperchio", "torretta/sensore/pod/testa",
    ],
}
# besides these, two poses of a clip: every joint together, as it plays
POSES = {
    "carro_hover": {
        "positiva": {
            "torretta/brandeggio": 10, "torretta/elevazione": 10, "torretta/lanciamissili/elevazione": 20,
            "torretta/sensore/pod/brandeggio": 35, "torretta/botola/cerniera": 45, "torretta/remota/brandeggio": 60,
            "torretta/remota/elevazione": 12, "remota_sinistra/brandeggio": 75, "remota_sinistra/elevazione": 15,
            "remota_destra/brandeggio": 40, "remota_destra/elevazione": 9,
        },
        "estrema": {
            "torretta/brandeggio": -20, "torretta/elevazione": -8, "torretta/lanciamissili/elevazione": 0,
            "torretta/sensore/pod/brandeggio": -170, "torretta/botola/cerniera": 110, "torretta/remota/brandeggio": -135,
            "torretta/remota/elevazione": 0, "remota_sinistra/brandeggio": -180, "remota_sinistra/elevazione": 0,
            "remota_destra/brandeggio": 180, "remota_destra/elevazione": 15,
        },
    },
}
CLIP_POSES = {"carro_hover": [("dimostrazione", 1.0), ("dimostrazione", 4.0)]}


def fixture(name: str) -> str:
    """Inside the library's environment: the fixture's text."""
    from build123d import Pos
    from meccanica.nucleo.animazione import scheda_cinematica
    from meccanica.nucleo.registro import animazioni_registrate, carica_tutto

    rest = carica_tutto()[name]()
    clips = list(animazioni_registrate()[name]())
    shipped = ROOT / "data/models/cad" / name / f"{name}.cinematica.txt"
    data = shipped.read_bytes()
    if scheda_cinematica(rest, clips).strip() != data.decode("utf-8").strip():
        sys.exit(f"cad_golden: the library's sheet of '{name}' is not {shipped}: re-import the model first")

    def num(v: float) -> str:
        return format(round(float(v), 6) + 0.0, ".10g")

    def triple(v) -> str:
        return " ".join(num(c) for c in (v.X, v.Y, v.Z))

    out = [f"# golden values of '{name}' by the CAD library, written by tools/models/cad_golden.py: CAD frame, mm, degrees, s",
           f"# sheet-sha256 {hashlib.sha256(data).hexdigest()}"]
    for clip in clips:
        for k in range(round(clip.durata() / STEP) + 1):
            for joint, v in clip.posa(k * STEP).items():
                out.append(f"valore\t{clip.nome}\t{joint}\t{num(k * STEP)}\t{num(v)}")
    poses = dict(POSES[name])
    for clip_name, t in CLIP_POSES[name]:
        poses[f"{clip_name}@{num(t)}"] = dict(next(c for c in clips if c.nome == clip_name).posa(t))
    for pose_name, pose in poses.items():
        out.append("\t".join(["posa", pose_name] + [f"{j}={float(v)!r}" for j, v in pose.items()]))
        posed = rest.in_posa(pose)
        for path in PIECES[name]:
            i = next(i for i, p in enumerate(rest.pezzi) if p.nome == path)
            a, b = rest.pezzi[i].forma, posed.pezzi[i].forma
            motion = b.location * a.location.inverse()
            for va, vb in list(zip(a.vertices(), b.vertices(), strict=True))[:3]:
                moved = (motion * Pos(va.X, va.Y, va.Z)).position
                if max(abs(moved.X - vb.X), abs(moved.Y - vb.Y), abs(moved.Z - vb.Z)) > 1e-6:
                    sys.exit(f"cad_golden: {path} in '{pose_name}': its placement does not explain its vertices")
            c = a.bounding_box().center()
            for d in ((0, 0, 0), (OFFSET, 0, 0), (0, OFFSET, 0), (0, 0, OFFSET)):
                p = Pos(c.X + d[0], c.Y + d[1], c.Z + d[2])
                out.append(f"punto\t{pose_name}\t{i}\t{path}\t{triple(p.position)}\t{triple((motion * p).position)}")
    return "\n".join(out) + "\n"


def listing(folder: Path) -> dict[str, tuple[int, int]]:
    files = {}
    for base, _, names in os.walk(folder):
        for n in names:
            st = os.lstat(os.path.join(base, n))
            files[os.path.join(base, n)] = (st.st_size, st.st_mtime_ns)
    return files


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("name", nargs="?", default="carro_hover")
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--library", type=Path, default=LIBRARY)
    ap.add_argument("--inner", type=Path, help=argparse.SUPPRESS)
    a = ap.parse_args()
    if a.name not in PIECES:
        sys.exit(f"cad_golden: '{a.name}' has no pieces and poses in this script (PIECES, POSES, CLIP_POSES)")
    if a.inner:
        a.inner.write_text(fixture(a.name), encoding="utf-8")
        return 0
    before = listing(a.library)
    with tempfile.TemporaryDirectory(prefix="cad_golden_") as tmp:
        out = Path(tmp) / "out.txt"
        subprocess.run(
            ["uv", "run", "--frozen", "--no-sync", "--project", str(a.library), "python", str(Path(__file__).resolve()),
             a.name, "--inner", str(out)],
            cwd=tmp, env={**os.environ, "PYTHONDONTWRITEBYTECODE": "1"}, check=True)
        text = out.read_text(encoding="utf-8")
    if listing(a.library) != before:
        sys.exit("cad_golden: the CAD library changed while this ran; nothing written: check it")
    dest = ROOT / "tests/Rts.Client.Tests/Fixtures/cad" / f"{a.name}.golden.txt"
    same = dest.exists() and dest.read_text(encoding="utf-8") == text
    if not a.check:
        dest.parent.mkdir(parents=True, exist_ok=True)
        dest.write_text(text, encoding="utf-8")
    kinds = [line.split("\t")[0] for line in text.splitlines()]
    print(f"{a.name}: {kinds.count('valore')} clip values, {kinds.count('punto')} points in {kinds.count('posa')} poses; "
          f"{'same as' if same else 'differs from' if a.check else 'written to'} {dest.relative_to(ROOT)}")
    return 1 if a.check and not same else 0


if __name__ == "__main__":
    sys.exit(main())
