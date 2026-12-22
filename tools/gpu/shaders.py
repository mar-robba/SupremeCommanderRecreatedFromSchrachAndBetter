#!/usr/bin/env python3
"""Compiles the laboratory's GLSL to the SPIR-V kept in git, and checks it (until VK3 makes the build do it).

    python3 -I tools/gpu/shaders.py            compile every shader, check with spirv-val
    python3 -I tools/gpu/shaders.py --check    change nothing; exit 1 when a .spv is missing, invalid or not what its source gives

Needs glslc and spirv-val (Ubuntu: glslc spirv-tools). --check compares bytes, so another glslc version may differ.
"""
import pathlib
import shutil
import subprocess
import sys
import tempfile

FOLDER = pathlib.Path(__file__).resolve().parents[2] / "tools" / "Rts.GpuLab" / "Shaders"
TARGET = "vulkan1.3"


def run(*command):
    result = subprocess.run([str(c) for c in command], capture_output=True, text=True)
    if result.returncode != 0:
        print((result.stdout + result.stderr).strip())
    return result.returncode == 0


def main():
    check = "--check" in sys.argv[1:]
    for tool, package in (("glslc", "glslc"), ("spirv-val", "spirv-tools")):
        if not shutil.which(tool):
            sys.exit(f"{tool} is missing: install the package {package}")
    bad = 0
    sources = sorted(p for p in FOLDER.iterdir() if p.suffix in (".vert", ".frag", ".comp"))
    with tempfile.TemporaryDirectory() as temp:
        for source in sources:
            kept, made = source.with_name(source.name + ".spv"), pathlib.Path(temp) / "made.spv"
            good = run("glslc", "-O", "--target-env=" + TARGET, "-o", made, source) and run("spirv-val", "--target-env", TARGET, made)
            if good and check and (not kept.exists() or kept.read_bytes() != made.read_bytes()):
                print(f"{kept.name} is not what {source.name} gives: run tools/gpu/shaders.py")
                good = False
            elif good and not check:
                kept.write_bytes(made.read_bytes())
            bad += not good
    print(f"{len(sources)} shaders, {bad} bad")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
