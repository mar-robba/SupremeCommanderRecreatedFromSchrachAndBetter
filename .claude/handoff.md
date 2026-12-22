# VK2 The device: hand-off (branch owner/vk2-device, worktree vk2-device)
Brief: track-R-render-core.md 4.1-4.3 + "### VK2" (VK3 is NOT ours), plus the orchestrator's brief (7 steps). One WIP commit so far.
## State
Written and building: src/Rts.Gpu (whole layer, swapchain included), tools/Rts.GpuLab (list, triangle, instances, compute, lost),
tools/gpu/shaders.py. Rts.slnx has Rts.Gpu and Rts.GpuLab, not the test project (no csproj yet; tests/Rts.Gpu.Tests is an empty folder).
SEEN: the 3 samples ran on Radeon (gpu 0) and llvmpipe (gpu 1), "no faults"; `lost --gpu 0` printed the report.
Agent 2: step 1 (validation proved) and TODO 1 (tests/Rts.Gpu.Tests, 23 tests, ~2 s) DONE. Next: TODO 2 the window.
- Validation never sees a missing barrier on a buffer reached by its ADDRESS (layer 1.4.341, no setting helps): design limit, for the report.
- Tests found: message id was lost; WaitIdle / EndFrame did not refuse a lost device; load-op hazards were not checked. All repaired.
- Tests need the environment sourced (or the Ubuntu packages); without: red, naming vulkan-validationlayers.
## NOT verified
- That validation / sync validation was really ON in those runs (the Info line was filtered out): "no faults" proves nothing until a
  deliberate mistake is reported. ComputeSample.ForgetBarrier is there for that.
- The pictures were written, nobody looked at them. NO test exists. GpuSwapchain has never run. Rts.slnx not built as a whole.
- Pass markers seen only as "not started"; hang path, upload ring wrap / full, mips, PngFile.Read, leak report: never run.
## TODO in order
1. tests/Rts.Gpu.Tests (csproj like Rts.Net.Tests + Shared/ArchitectureDocsTests.cs; reference Rts.Gpu + Rts.GpuLab; add to slnx). Fixture:
   Kind=Cpu, Validation=Required, collect messages, zero with Validation=true or Error at the end. Tests: forgotten barrier -> SYNC-HAZARD message; a
   plain API mistake; Choose() with fake cards (pure); stale / foreign / empty handle; ring smaller than the data; texture mips; Read;
   3 reference PNGs in References/ (exact, two runs equal, bless by env variable, the driver's name kept beside them and in the failure
   text); PassTimes; StateOf; SimulateLoss (event once, later calls throw, Dispose returns); SimulateHang (set HangSeconds small);
   1,000 resources -> LiveResourceCount 0, MemoryByOwner back to the ring only; a forgotten resource is reported by Dispose.
2. Window: try ppy.SDL3-CS 2026.1217.0 and SDL3-CS 3.4.20 (+ .Linux, .Windows), choose, write why. tools/Rts.GpuLab/Window/ implements
   IGpuSurfaceSource; commands `window`, `resize` (200 events in a row, X11 and Wayland; session is Wayland with DISPLAY :0). Small, brief.
3. check.py line "gpu tests" (fast, merge) + test_check.py; win-x64 publish under Wine (DEV_GUIDE "Wine proxy", prefix in the scratchpad).
4. git merge main; docs/architecture/gpu.md + row in the map; COMMANDS (cited as "GPU laboratory"); DEV_GUIDE Tools; EXTERNAL 6;
   arch.py sync + check; .claude/agent-report.md; final commit.
## Decisions
- Timeline value per submission; frame slots, command lists, ring pieces and dead resources each keep the value they wait for.
- Destroyed inside a frame = waits for that frame's own submission (_dying is stamped only when no frame is open).
- Uploads: own list, sent before the frame's; seen by the whole frame. After UploadTexture the level is in use Sampled.
- BindTexture (one texture, set 0) exists only for VK2's samples; VK3's table replaces it.
- GpuUse.Undefined as "from" waits for everything (AllCommands): simple, costs a full wait; VK3 derives finer ones.
- Which pass was running: exact only with VK_AMD_buffer_marker; elsewhere the report says "sent" (state Unknown).
- After a hang Dispose frees nothing (vkDeviceWaitIdle would never return).
- Swapchain rebuild uses vkQueueWaitIdle; if validation complains about the present semaphores: VK_KHR_swapchain_maintenance1 fences.
- HandlePool.cs adapts Borealis (MIT notice in its header). Nothing copied from Stride.
## Pitfalls
- Debug-utils functions are on VkInstanceApi, not VkDeviceApi; Vortice struct constructors set sType.
- ArchitectureDocsTests is red until step 4 (new projects and files in no area).
- ComputeSample draws 128x128 cells pixel by pixel: use a 128x128 picture.
## Commands (cd W; the environment must be sourced in every call)
- source /run/media/marco/RTSe3D/RTS/.claude/tools/vulkan/env.sh
- bash tools/agents/dn.sh build tools/Rts.GpuLab ; dotnet tools/Rts.GpuLab/bin/Debug/net10.0/Rts.GpuLab.dll instances --gpu 1 --out F.png --size 128x128
- python3 -I tools/gpu/shaders.py [--check]
- signatures of the binding: dotnet /tmp/claude-1000/s/111248196660/scratchpad/vk2/apibin/api.dll Vortice.Vulkan '^VkDeviceApi\.vkCmdDraw$' (temporary folder)
