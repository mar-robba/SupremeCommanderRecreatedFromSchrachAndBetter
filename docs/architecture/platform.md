# Platform: the game's own doors (track R, VK1)

What the game says to the machine, in types of its own, so that the library behind can change: raylib today, SDL3 and Vulkan from
VK4 to VK8. Design and decisions: [track R](../roadmap2/track-R-render-core.md) sections 4.1 (rule 9) and "VK1".

**Contracts of this area**
- `src/Rts.Platform` has no package, no reference to the game, and names no library and no unit.
- `Colour` is 4 bytes R G B A, `RectF` 4 floats, `Camera3` and `Ray3` have the memory of raylib's; `Key` and `MouseKey` have the names and the numbers of
  raylib (GLFW). A backend converts by reinterpreting. `PlatformTypesTests` compares all of it with raylib while raylib is here.
- The names of `Key` are a file format (saved key bindings), its rows (0-9, A-Z, F1-F12, keypad 0-9) are counted on. A backend
  with other numbers translates, `Key` never changes.

- The client speaks to static doors in `src/Rts.Client/Backend/`: `GameWindow`, `UserInput` (keys, mouse, pointer, clipboard), `Draw2D`, `Draw3D`. Each
  forwards to an interface (`IWindow`, `IInput`, `ICursor`, `IClipboard`, `IDraw2D`, `IDraw3D`), whose comments say what a call means; a
  call allocates nothing. Shapes keep the order and the meaning of raylib's parameters. No call without a caller in the game.
- raylib's side is `src/Rts.Client/Backend/Raylib/` alone (`RaylibWindow.cs`, `RaylibInput.cs`, `RaylibDraw2D.cs`, `RaylibDraw3D.cs`, `RaylibTypes.cs`), and VK8 deletes it. `RaylibTypes` (`Rl()`, `Ours()`) is for the files that still
  hold raylib's own things: textures, pictures, meshes.
- `tools/client/doors.py` turns raylib's names into the doors', also on a branch opened before them; `tools/client/raylib_files.txt` lists the
  files that may still name raylib, each with the module that ends it.

Files and top-level types of this area: [index/platform.txt](index/platform.txt) (generated).
