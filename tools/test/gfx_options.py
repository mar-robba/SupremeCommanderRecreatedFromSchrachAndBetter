#!/usr/bin/env python3
"""Every drawing option of the client on both paths (track R, VK7): does it run, does it draw, does the switch do anything?

  python3 -I tools/test/gfx_options.py [--only a,b*] [--out DIR] [--jobs 3] [--client PATH] [--cadlab DIR] [--replay FILE] [--save FILE]

Each line of LINES is one hidden run on OpenGL and one on Vulkan at 960x540 with a fixed clock. The table (OUT/table.md) has one row a line:
exit codes, the share of pixels that change against the line's base on each path (a switch that changes OpenGL's picture and not Vulkan's
does nothing there), and the first message that is not usual. OUT/sheet_N.png has the pictures, OpenGL left, Vulkan right.
Looking for faults, not for equal pixels. A Debug client also fails on a message of the validation layer. OpenGL's half leaves with VK8.
"""
import argparse, concurrent.futures as cf, glob, os, subprocess, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
W, H = 960, 540
# units, shots, a big blast, a damaged tank and its smoke in view at frame 260
BATTLE = ('--sandbox --nofog --seed 42 --camera 132,128,26 --exec "spawn tank 14 enemy at 137,128; spawn tank 14 me at 119,128; '
          'spawn mobile_artillery 4 enemy at 142,124; spawn bomber 3 me at 112,132; spawn uef_t2_mobile_missile 3 me at 112,124"')
AIR = ('--sandbox --nofog --seed 42 --camera 128,128,40 --exec "spawn uef_t1_interceptor 8 enemy at 142,128; '
       'spawn uef_t1_interceptor 8 me at 114,128; spawn uef_t1_mobile_aa 4 me at 128,120"')
COAST = "--demo --nofog --seed 42 --preset archipelago --camera 128,128,90"
STUDIO = "--scene studio:uef_t2_amphibious_tank --model-swap uef_t2_amphibious_tank=cad:carro_hover"
SANDBOX = "--sandbox --nofog --seed 42 --camera 128,128,30"
CADLAB = "--cad-dir {cadlab}"

# name | base ("" = none) | frames | arguments
LINES = f"""
# what a game shows
battle            |            | 260 | {BATTLE}
coast             |            | 120 | {COAST}
fog               |            | 300 | --demo --seed 42 --camera 128,128,110
far               |            | 120 | --demo --nofog --seed 42 --camera 128,128,400
crowd             |            |  60 | --scene crowd --nofog --camera 256,256,120
# the frame: settings menu and command line
postfx_off        | battle     | 260 | {BATTLE} --postfx off
postfx_low        | battle     | 260 | {BATTLE} --postfx low
postfx_medium     | battle     | 260 | {BATTLE} --postfx medium
postfx_ultra      | battle     | 260 | {BATTLE} --postfx ultra
msaa_off          | battle     | 260 | {BATTLE} --postfx high,msaa=off
fxaa_on           | battle     | 260 | {BATTLE} --postfx high,msaa=off,fxaa=on
bloom_off         | battle     | 260 | {BATTLE} --postfx high,bloom=off
grading_off       | biome_desert | 260 | {BATTLE} --biome desert --postfx high,grading=off
fp16_on           | battle     | 260 | {BATTLE} --postfx high,fp16=on
render_scale      | battle     | 260 | {BATTLE} --render-scale 0.5
sharpen           | render_scale | 260 | {BATTLE} --postfx high,scale=0.5,sharpen=1
strata_off        | battle     | 260 | {BATTLE} --strata off
terrain_shadows_off | hills    | 120 | --demo --nofog --seed 42 --preset highlands --sun-elevation 15 --camera 128,128,200 --terrain-shadows off
hills             |            | 120 | --demo --nofog --seed 42 --preset highlands --sun-elevation 15 --camera 128,128,200
sun_elevation     | battle     | 260 | {BATTLE} --sun-elevation 15
terrain_lod       | hills      | 120 | --demo --nofog --seed 42 --preset highlands --sun-elevation 15 --camera 128,128,200 --terrain-lod 3
watersky_off      | coast      | 120 | {COAST} --watersky off
debugwater        | battle     | 260 | {BATTLE} --debugwater 12
materials_off     | battle     | 260 | {BATTLE} --materials off
detail_off        | battle     | 260 | {BATTLE} --detail off
anim_off          | battle     | 260 | {BATTLE} --anim off
unit_lod_off      | crowd      |  60 | --scene crowd --nofog --camera 256,256,120 --unit-lod off
unit_lod_pixels   | battle     | 260 | {BATTLE} --unit-lod 400
lights_off        | battle     | 260 | {BATTLE} --lights off
light_stress      | battle     | 260 | {BATTLE} --light-stress 256
damage_off        | battle     | 260 | {BATTLE} --damage off
air_fight         |            | 240 | {AIR}
trails_off        | air_fight  | 240 | {AIR} --trails off
fa_air            |            | 240 | --nofog --scene fa:air
soft_off          | battle     | 260 | {BATTLE} --soft off
buildfx           |            | 900 | --demo --nofog --seed 42 --ui-orders 128,128 --camera 98,158,20
buildfx_off       | buildfx    | 900 | --demo --nofog --seed 42 --ui-orders 128,128 --camera 98,158,20 --buildfx off
cad_on            |            | 150 | {SANDBOX} --model-swap uef_t1_tank=cad:carro_hover --exec "spawn tank 4 at 128,128"
cad_off           | cad_on     | 150 | {SANDBOX} --model-swap uef_t1_tank=cad:carro_hover --exec "spawn tank 4 at 128,128" --cad off
cad_info          | cad_on     | 150 | {SANDBOX} --model-swap uef_t1_tank=cad:carro_hover --exec "spawn tank 4 at 128,128" --cad-info
cad_joints        | cad_on     | 150 | {SANDBOX} --model-swap uef_t1_tank=cad:carro_hover --exec "spawn tank 4 at 128,128" --cad-joints
cad_test          |            | 150 | {SANDBOX} {CADLAB} --cad-test zampa,carro_hover --exec "spawn cadtest_zampa 1 at 126,128; spawn cadtest_carro_hover 1 enemy at 134,128" --camera 130,128,12
model_swap        | swap_base  | 150 | {SANDBOX} --exec "spawn tank 4 at 128,128" --model-swap uef_t1_tank=uef_t3_siege_bot
swap_base         |            | 150 | {SANDBOX} --exec "spawn tank 4 at 128,128"
hitboxes          | battle     | 260 | {BATTLE} --hitboxes
icons_off         | far        | 120 | --demo --nofog --seed 42 --camera 128,128,400 --icons off
bare              | battle     | 260 | {BATTLE} --bare
biome_lava        | battle     | 260 | {BATTLE} --biome lava
biome_tundra      | battle     | 260 | {BATTLE} --biome tundra
biome_desert      | battle     | 260 | {BATTLE} --biome desert
biome_tropical    | battle     | 260 | {BATTLE} --biome tropical
mapfile           |            | 120 | --demo --nofog --mapfile great_lakes --camera 256,256,300
map_4096          |            |  60 | --demo --nofog --seed 42 --map 4096 --camera 2048,2048,700
camera_tilt       | battle     | 260 | {BATTLE} --camera 132,128,26,12
# the camera, replays, saves
cinematic         |            | 300 | --replay {{replay}} --cinematic
replay            |            | 200 | --replay {{replay}}
replay_seek       | replay     | 120 | --replay {{replay}} --seek 600
load              |            | 120 | --load {{save}}
save_dialog       |            | 120 | --demo --seed 42 --save-dialog
# menus and panels
menu              |            |  60 | --menu
setup             |            | 120 | --setup --seed 42
settings_audio    |            |  60 | --settings --settings-tab audio
settings_graphics |            |  60 | --settings --settings-tab graphics
settings_gameplay |            |  60 | --settings --settings-tab gameplay
settings_minimap  |            |  60 | --settings --settings-tab minimap
settings_keys     |            |  60 | --settings --settings-tab keys
keys_capture      |            |  60 | --keys-capture Stop
saves             |            |  60 | --saves
replays           |            |  60 | --replays
multiplayer       |            |  60 | --multiplayer
unit_db           |            | 120 | --unit-db uef_t1_tank
unit_db_game      |            | 120 | --demo --seed 42 --unit-db uef_commander
pause_menu        | hud        | 120 | --demo --nofog --seed 42 --pause-menu
endscreen         | hud        | 120 | --demo --nofog --seed 42 --endscreen
help_overlay      | hud        | 120 | --demo --nofog --seed 42 --help-overlay
diplomacy         | hud        | 120 | --demo --nofog --seed 42 --diplomacy
ai_intent         | hud        | 120 | --demo --nofog --seed 42 --ai-intent
hud               |            | 120 | --demo --nofog --seed 42
perf_log          | hud        | 200 | --demo --nofog --seed 42 --perf-log
hud_compact       | hud        | 120 | --demo --nofog --seed 42 --hud layout=compact,scale=1.5
hud_right_cvd     | hud        | 120 | --demo --nofog --seed 42 --hud layout=right,hide=info+idle,palette=cvd
minimap           | hud        | 120 | --demo --nofog --seed 42 --minimap size=1.5,zoom=3,resources=off
minimap_no_trees  | hud        | 120 | --demo --nofog --seed 42 --minimap trees=off,units=off
ui_demo           | hud        | 120 | --demo --nofog --seed 42 --ui-demo
ui_place          | hud        | 120 | --demo --nofog --seed 42 --ui-place uef_t1_land_factory
ui_formation      | hud        | 120 | --demo --nofog --seed 42 --select army --ui-formation 120,120:140,130
ui_waypoints      | hud        | 120 | --demo --nofog --seed 42 --select army --ui-waypoints 140,140
ui_pings          |            | 280 | --demo --nofog --seed 42 --ui-pings 130,130 --camera 130,130,60
ui_orders         | hud        | 120 | --demo --nofog --seed 42 --ui-orders 128,128 --camera 128,128,60
ui_cursor         | hud        | 120 | --demo --nofog --seed 42 --ui-cursor all
unit_card         | hud        | 120 | --demo --nofog --seed 42 --unit-card uef_t1_tank,uef_t1_aa_tank
ui_groups         |            | 240 | --demo --nofog --seed 42 --ui-groups 1=commander,2=tank
ui_stall          | hud        | 120 | --demo --nofog --seed 42 --ui-stall mass
select_rings      | hud        | 120 | --demo --nofog --seed 42 --select commander --camera 40,40,60
# test scenes
tech_demo         |            | 300 | --tech-demo
stress            |            |  60 | --stress 500 --nofog --camera 128,128,100
strategic         |            | 300 | --nofog --scene strategic
strategic_shields |            | 300 | --nofog --scene strategic:shields
strategic_tml     |            | 300 | --nofog --scene strategic:tml
strategic_nuke    |            |  60 | --nofog --scene strategic:nuke
experimental      |            | 300 | --nofog --scene experimental
experimental_fog  |            | 300 | --scene experimental:fog
transport         |            | 300 | --nofog --scene transport
naval             |            | 600 | --nofog --scene naval
cybran            |            | 240 | --nofog --scene cybran
units8a           |            | 300 | --nofog --scene units8a
fa_stations       |            | 300 | --nofog --scene fa:stations
props             |            | 240 | --nofog --scene props
props_fire        |            | 300 | --nofog --scene props:fire
props_rocks       |            | 240 | --nofog --scene props:rocks
deaths            |            | 110 | --scene deaths:0
deaths_acu        |            | 130 | --scene deaths:acu:0
deaths_warp       |            |  90 | --scene deaths:warp:0
wake              | coast      | 120 | {COAST} --wake 128,128,20
scenario          |            | 200 | --scenario choke_crowd --live 100
# sandbox
sandbox           |            | 150 | {SANDBOX} --exec "spawn tank 20 enemy at 140,128; spawn tank 20 me at 120,128"
sandbox_nuke      |            | 200 | {SANDBOX} --exec "nuke instant 128,128" --camera 128,128,120
sandbox_panel_units  |         | 120 | {SANDBOX} --exec "panel units"
sandbox_panel_groups |         | 120 | {SANDBOX} --exec "panel groups"
sandbox_panel_tools  |         | 120 | {SANDBOX} --exec "panel tools"
sandbox_panel_cad    |         | 120 | {SANDBOX} --exec "panel cad"
# studio, gallery, stage
gallery           |            | 120 | --gallery
studio            |            |   0 | --scene studio:uef_t1_tank
studio_views      |            |   0 | --scene studio:uef_t1_tank --studio-views 30:20:6,120:40:10
studio_build      |            |   0 | --scene studio:uef_t1_land_factory --studio-build uef_t1_tank
studio_cad        |            |   0 | {STUDIO}
cad_pose          | studio_cad |   0 | {STUDIO} --cad-pose torretta/brandeggio=20,torretta/elevazione=25
cad_clip          | studio_cad |   0 | {STUDIO} --cad-clip brandeggio@1.5
studio_clip       |            |   0 | {STUDIO} --studio-clip brandeggio@0,1.5
ui_gallery        |            |   0 | --ui-gallery {{out}}
stage             |            |   0 | --stage zampa {CADLAB}
stage_all         |            |   0 | --stage carro_hover,zampa,minigun {CADLAB}
"""


def words(text):
    import shlex
    return shlex.split(text)


def parse():
    rows = []
    for line in LINES.strip().splitlines():
        if line.startswith("#"):
            continue
        name, base, frames, args = (p.strip() for p in line.split("|", 3))
        rows.append((name, base, int(frames), args))
    return rows


def run(client, row, gfx, out, given):
    name, _, frames, args = row
    folder = os.path.join(out, gfx)
    os.makedirs(folder, exist_ok=True)
    png = os.path.join(folder, name + ".png")
    for old in glob.glob(os.path.join(folder, name + ".png")) + glob.glob(os.path.join(folder, name + "_[0-9s]*.png")):
        os.remove(old)
    cmd = [client] + [w.format(out=png, **given) for w in words(args)] + ["--gfx", gfx, "--size", f"{W}x{H}", "--nosound", "--novsync", "--hidden"]
    if "--stage" not in args:
        cmd.append("--fixed-clock")
    if "--ui-gallery" not in args:
        cmd += ["--screenshot", png]
    if frames:
        cmd += ["--frames", str(frames)]
    try:
        p = subprocess.run(cmd, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=240)
        code, text = p.returncode, p.stdout
    except subprocess.TimeoutExpired as e:
        code, text = -1, "timeout"
    with open(os.path.join(folder, name + ".txt"), "w") as f:
        f.write(" ".join(cmd) + "\n" + text)
    sheet = os.path.join(folder, name + "_sheet.png")
    return name, gfx, code, sheet if os.path.exists(sheet) else png, text


def pixels(path):
    from PIL import Image
    import numpy as np
    try:
        return np.asarray(Image.open(path).convert("RGB")).astype(int)
    except OSError:
        return None


def share(a, b):
    """The percentage of pixels that differ by more than 8 levels in a channel; None = no picture or another size."""
    if a is None or b is None or a.shape != b.shape:
        return None
    return 100.0 * float((abs(a - b).max(axis=2) > 8).mean())


def first_message(text):
    for l in text.splitlines():
        if "VALIDATION-SETTINGS" not in l and any(k in l for k in ("VALIDATION", "Unhandled", "Exception", "error", "Error", "not drawn", "NOT WRITTEN", "unknown", "timeout", "does nothing")):
            return l.strip()[:150].replace("|", "/")
    return ""


def sheets(rows, found, out):
    from PIL import Image, ImageDraw
    tw, th, per = 480, 270, 12
    for page in range(0, len(rows), per):
        part = rows[page:page + per]
        sheet = Image.new("RGB", (tw * 4 + 12, (th + 18) * ((len(part) + 1) // 2)), (24, 26, 30))
        draw = ImageDraw.Draw(sheet)
        for i, row in enumerate(part):
            x, y = (i % 2) * (tw * 2 + 12), (i // 2) * (th + 18)
            draw.text((x + 4, y + 3), f"{row[0]}   gl | vk", fill=(230, 230, 230))
            for k, gfx in enumerate(("gl", "vk")):
                path = found.get((row[0], gfx), (0, ""))[1]
                if os.path.exists(path):
                    im = Image.open(path).convert("RGB")
                    im.thumbnail((tw - 2, th))
                    sheet.paste(im, (x + k * tw, y + 18))
        sheet.save(os.path.join(out, f"sheet_{page // per + 1}.png"))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--only")
    ap.add_argument("--out", default=os.path.join(ROOT, "screenshots", "options"))
    ap.add_argument("--jobs", type=int, default=3)
    ap.add_argument("--client", default=os.path.join(ROOT, "src/Rts.Client/bin/Debug/net10.0/Rts.Client"))
    ap.add_argument("--cadlab", default=os.path.join(ROOT, "cadlab"))
    ap.add_argument("--replay", default="")
    ap.add_argument("--save", default="")
    a = ap.parse_args()
    rows = parse()
    if a.only:
        pats = a.only.split(",")
        rows = [r for r in rows if any(r[0] == p or (p.endswith("*") and r[0].startswith(p[:-1])) for p in pats)]
    if not rows:
        sys.exit("no line")
    os.makedirs(a.out, exist_ok=True)
    given = {"cadlab": a.cadlab, "replay": a.replay, "save": a.save}
    found = {}
    with cf.ThreadPoolExecutor(a.jobs) as pool:
        jobs = [pool.submit(run, a.client, r, g, a.out, given) for r in rows for g in ("gl", "vk")]
        for j in cf.as_completed(jobs):
            name, gfx, code, path, text = j.result()
            found[(name, gfx)] = (code, path, text)
    lines = ["| line | gl exit | vk exit | gl: % changed by it | vk: % changed by it | vk against gl | message |", "|---|---|---|---|---|---|---|"]
    show = lambda v: "-" if v is None else f"{v:.1f}"
    bad = 0
    for name, base, _, _ in rows:
        gl, vk = found[(name, "gl")], found[(name, "vk")]
        pg, pv = pixels(gl[1]), pixels(vk[1])
        dg = dv = None
        if base and (base, "gl") in found:  # with --only: never against the picture of an earlier run
            dg = share(pg, pixels(os.path.join(a.out, "gl", base + ".png")))
            dv = share(pv, pixels(os.path.join(a.out, "vk", base + ".png")))
        bad += any(code != 0 or picture is None for code, picture in ((gl[0], pg), (vk[0], pv)))
        say = first_message(vk[2]) or ("gl: " + first_message(gl[2]) if first_message(gl[2]) else "")
        lines.append(f"| {name} | {gl[0]} | {vk[0]}{'' if pv is not None else ' no picture'} | {show(dg)} | {show(dv)} | {show(share(pg, pv))} | {say} |")
    with open(os.path.join(a.out, "table.md"), "w") as f:
        f.write("\n".join(lines) + "\n")
    sheets(rows, found, a.out)
    print("\n".join(lines))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
