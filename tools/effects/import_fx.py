#!/usr/bin/env python3
"""Bring the effects of the owner's effects laboratory into the game (docs/architecture/rendering.md "Effects of the laboratory").

Usage (from the repo root):
    python3 -I tools/effects/import_fx.py [NAME ...] [--source DIR] [--dest data/effects] [--check]

DIR is the output folder of the laboratory (default /run/media/marco/RTSe3D/modelli3dRTS/effetti-speciali/uscite). Copies byte for byte
the sheets DIR/effetti/NAME/NAME.effetto.txt into DEST/sheets/ and the books they name, DIR/libri/BOOK/BOOK.png and BOOK.libro.txt, into
DEST/books/, and writes DEST/source.txt (size, SHA-256 and mtime of every file). Without names: every effect; then a copy whose source
is gone is removed too. With names: those, and what else is there stays. bindings.json is written by hand and never touched.

--check: copy nothing; exit 1 when the copies differ from source.txt or the laboratory differs from the copies (a new export shows up here).
Where the laboratory is not on this machine, only the copies are looked at.

What a sheet must hold is checked by the game's own reader (FxSheet.cs, FxLibraryTests); here only that the files belong together.
Reads the laboratory, never writes it. Standard library only.
"""
import argparse
import datetime
import hashlib
import shutil
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LAB = Path("/run/media/marco/RTSe3D/modelli3dRTS/effetti-speciali/uscite")
SHEET, BOOK = ".effetto.txt", ".libro.txt"
SIDE = 1024


class Refused(Exception):
    pass


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def utc(seconds):
    return datetime.datetime.fromtimestamp(seconds, datetime.timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z")


def books_of(sheet):
    """The books a sheet names, after a look at its head."""
    rows = [line.split("\t") for line in sheet.read_text(encoding="utf-8").splitlines() if line and not line.startswith("#")]
    name = sheet.name.removesuffix(SHEET)
    if not rows or rows[0][:3] != ["effetto", name, "1"]:
        raise Refused(f"{sheet}: does not begin with the effect {name} of format 1")
    return {r[3].removeprefix("libro:") for r in rows if r[0] == "voce" and r[2] == "forma" and r[3].startswith("libro:")}


def look_at_book(card):
    picture = card.with_name(card.name.removesuffix(BOOK) + ".png")
    head = picture.read_bytes()[:26]
    if head[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack(">IIBB", head[16:26]) != (SIDE, SIDE, 8, 6):
        raise Refused(f"{picture}: not a PNG of {SIDE} x {SIDE}, 8 bits, RGBA")
    return picture


def sources(lab, names):
    """{path below DEST: source file}, for these effects or for all."""
    found = {}
    folder = lab / "effetti"
    names = names or sorted(p.name for p in folder.iterdir() if p.is_dir())
    for name in names:
        sheet = folder / name / (name + SHEET)
        if not sheet.is_file():
            raise Refused(f"no effect {name}: {sheet} is missing")
        found[f"sheets/{sheet.name}"] = sheet
        for book in sorted(books_of(sheet)):
            card = lab / "libri" / book / (book + BOOK)
            if not card.is_file():
                raise Refused(f"{sheet.name}: the book {book} is missing ({card})")
            for f in (card, look_at_book(card)):
                found[f"books/{f.name}"] = f
    return found


def read_record(path):
    record = {}
    if path.is_file():
        for line in path.read_text(encoding="utf-8").splitlines():
            f = line.split("\t")
            if f[0] == "file" and len(f) == 5:
                record[f[1]] = f[2:]
    return record


def write_record(path, lab, record):
    lines = [
        "# Effects copied by tools/effects/import_fx.py (rendering.md \"Effects of the laboratory\"): these hashes are the provenance.",
        "# Fields: tab-separated; file NAME SIZE SHA256 SOURCE_MTIME_UTC.",
        f"source_dir\t{lab}",
        "imported\t" + utc(datetime.datetime.now().timestamp()),
    ]
    lines += ["\t".join(["file", name, *record[name]]) for name in sorted(record)]
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")


def check(lab, dest):
    record, bad = read_record(dest / "source.txt"), []
    if not record:
        bad.append(f"no {dest / 'source.txt'}: import the effects first")
    copies = {f"{d}/{p.name}" for d in ("sheets", "books") for p in (dest / d).glob("*")}
    bad += [f"{name}: not in source.txt" for name in sorted(copies - set(record))]
    for name, (size, digest, _) in sorted(record.items()):
        copy = dest / name
        if not copy.is_file() or str(copy.stat().st_size) != size or sha256(copy) != digest:
            bad.append(f"{copy}: differs from source.txt")
    if lab.is_dir():
        now = sources(lab, None)
        bad += [f"{name}: new in the laboratory" for name in sorted(set(now) - set(record))]
        for name, (_, digest, _) in sorted(record.items()):
            if name not in now:
                bad.append(f"{name}: gone from the laboratory")
            elif sha256(now[name]) != digest:
                bad.append(f"{now[name]}: changed since the import")
    else:
        print(f"CHECK: no laboratory at {lab}: only the copies are looked at")
    for b in bad:
        print("CHECK: " + b)
    print("CHECK: " + ("ok" if not bad else f"{len(bad)} problem(s)"))
    return 1 if bad else 0


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("names", nargs="*", metavar="NAME")
    ap.add_argument("--source", type=Path, default=LAB)
    ap.add_argument("--dest", type=Path, default=ROOT / "data" / "effects")
    ap.add_argument("--check", action="store_true")
    a = ap.parse_args(argv)
    lab, dest = a.source.resolve(), a.dest.resolve()
    if dest == lab or dest.is_relative_to(lab) or lab.is_relative_to(dest):
        print("refusing to write into the laboratory's output folder", file=sys.stderr)
        return 1
    try:
        if a.check:
            return check(lab, dest)
        if not lab.is_dir():
            raise Refused(f"no laboratory at {lab}")
        found = sources(lab, a.names)
    except (Refused, OSError) as e:
        print(f"refused: {e}", file=sys.stderr)
        return 1
    record = read_record(dest / "source.txt")
    for name, source in found.items():
        copy = dest / name
        copy.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, copy)
        record[name] = [str(source.stat().st_size), sha256(source), utc(source.stat().st_mtime)]
        if sha256(copy) != record[name][1]:
            print(f"copy of {source} differs from its source", file=sys.stderr)
            return 1
    if not a.names:
        for name in sorted(set(record) - set(found)):
            (dest / name).unlink(missing_ok=True)
            del record[name]
            print(f"removed {name}: gone from the laboratory")
    write_record(dest / "source.txt", lab, record)
    sheets = sum(n.startswith("sheets/") for n in found)
    print(f"{sheets} effects, {sum(n.endswith('.png') for n in found)} books -> {dest}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
