# VK2 The device: hand-off (branch owner/vk2-device, worktree vk2-device)
Brief: track-R-render-core.md 4.1-4.3 + "### VK2" (VK3 is NOT ours), plus the orchestrator's brief (steps 1-5). Agents 1 and 2 so far.
## WINDOW RUNS: the orchestrator's rule (agent 2's back-to-back `resize` runs flashed the owner's whole screen)
- On this desktop only ONE run on X11 and ONE on Wayland, at the very end, on the final code. Never loops of several runs.
- Need more? First see whether `gnome-shell --headless --virtual-monitor 1280x720` (or similar, already installed) gives a screen of its own; few calls.
- No window opens from check.py or from the test suite.
## State
- Step 1 DONE: validation proved by mistakes made on purpose (wrong use, two copies without order, two passes on one target). 3 samples x 2 cards:
  no faults, pictures looked at.
- Step 2 DONE: tests/Rts.Gpu.Tests, 23 tests, ~2 s, no window. Four deliberate breaks of the layer: all noticed (two needed a new test).
- Step 3 ALMOST: tools/Rts.GpuLab/Window/ (LabWindow, WindowLoop), commands `window`, `resize`. With the OLD loop (4 rounds of minimise / full screen):
  Wayland no faults, ~560 pictures, ~193 swapchains, every run since the loop refuses to run blind. X11: see TODO 1.
  The loop is now changed (minimise, full screen, next screen once per run; dark window): builds, NEVER RUN.
## TODO in order
1. X11 `resize`, old loop, last 4 runs: 2 clean ("brought back again: 0"); 1 failed ("44 frames drew nothing after 'back from full screen'", brought back
   68 times); 1 PRINTED NOTHING within `timeout 90`: hang, crash or exception, not known. A hang inside the layer is a fault of ours: read
   Acquire / Present / WaitForPresents and LabWindow.Restore first; in the one allowed run keep the exit code (124 = hang) and all the output.
   Why X11 hides the window again: not known. Guess: the window manager ends the minimise late, or refuses a window without the keyboard.
2. The orchestrator's two sights in the owner's video, BY READING: (1) growing window: the new strip is black for a moment; (2) black before the first
   picture after a restore. Ours = fix; else one line in gpu.md's limits (VK4 will show the same). First reading, not proved: Acquire looks at the size every
   frame after Pump, and no picture is made while the window is out of sight, so both look like X11 / the compositor.
3. Not tried: change of screen (one screen here).
4. Step 4: check.py line "gpu tests" (fast, merge) + tools/test/test_check.py green; build Rts.slnx whole (never done); win-x64 publish under Wine
   (DEV_GUIDE "Wine proxy", prefix in the scratchpad), at most two attempts, a sample without a window first.
5. Step 5: git merge main; docs/architecture/gpu.md + row in the map; COMMANDS "GPU laboratory" (must say that `resize` takes the screen for a
   moment); DEV_GUIDE Tools (Vortice.Vulkan, Vortice VMA, ppy.SDL3-CS); EXTERNAL 6; arch.py sync + check; ArchitectureDocsTests (red until then);
   .claude/agent-report.md; final commit. The report says how many "brought back again" are left and why.
## Decisions
- Agent 1's hold: timeline value per submission; _dying stamped only when no frame is open; uploads in their own list before the frame; BindTexture only
  for VK2's samples; Undefined as "from" = full wait; after a hang Dispose frees nothing; HandlePool.cs adapts Borealis (MIT).
- SDL3 package: ppy.SDL3-CS 2026.1217.0, first tried, worked at once on X11 and Wayland, holds linux-x64 and win-x64. The other was not tried.
- Lab window NOT_FOCUSABLE. Wayland gives a program no way back from minimised: last act there.
- Acquire waits 250 ms for an image, not HangSeconds: late image = picture skipped (seen going to full screen on Wayland).
- Sample.Background: light blue for the reference pictures, dark in a window.
## For the report
- Found by tests, repaired: the message's identifier (SYNC-HAZARD-...) was thrown away; hazards between two passes on one target were not checked;
  WaitIdle and EndFrame did not refuse a lost device. Found by reading, repaired, NOT covered by a test: a size corrected by the driver =
  swapchain made every frame; Acquire could freeze for 20 s.
- Design errors: (a) validation (1.4.341) never sees a missing barrier on a buffer shaders reach by its ADDRESS, no setting helps: open; VK3: a pass
  gets a buffer's address only by declaring its use. (b) running pass exact only with VK_AMD_buffer_marker: open.
- The "gpu tests" line will be RED here without the Ubuntu packages or env.sh: the owner installs vulkan-validationlayers, or the gate sources it.
- The layer says it does not know syncval_load_op_after_store_op_validation, yet it works: a warning, not a fault (GpuInstance).
## Pitfalls
- "no faults" and exit 0 are not enough: read pictures shown / out of sight. zsh aliases `t` and `tr`: do not use them.
- References are exact for one driver (References/driver.txt); RTS_GPU_BLESS=1 makes them again, after looking.
## Commands (cd W; source /run/media/marco/RTSe3D/RTS/.claude/tools/vulkan/env.sh in every call)
- bash tools/agents/dn.sh build tests/Rts.Gpu.Tests ; dotnet test --no-build tests/Rts.Gpu.Tests --filter "FullyQualifiedName!~ArchitectureDocs"
- dotnet tools/Rts.GpuLab/bin/Debug/net10.0/Rts.GpuLab.dll triangle --gpu 1 --out F.png ; resize --system x11|wayland (rule above)
