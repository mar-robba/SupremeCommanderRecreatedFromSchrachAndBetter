# Platform: the game's own doors (track R, VK1)

What the game says to the machine, in types and calls of its own, so that the library behind can change: raylib today, SDL3 and Vulkan
from VK4 to VK8. Design and decisions: [track R](../roadmap2/track-R-render-core.md) sections 4.1 (rule 9) and "VK1".

**Contracts of this area**
- `src/Rts.Platform` has no reference to the game and names no unit. Its one package is SDL3 (`ppy.SDL3-CS`), named only in `src/Rts.Platform/Sdl/`; who refers to the project
  gets the libraries but cannot compile against SDL (`PrivateAssets`); `RaylibFilesTests` holds it, as it holds Vulkan's binding in `src/Rts.Gpu`.
- `Colour` is 4 bytes R G B A, `RectF` 4 floats, `Camera3` and `Ray3` have the memory of raylib's; `Key` and `MouseKey` have the names and the numbers of
  raylib (GLFW). A backend converts by reinterpreting. `PlatformTypesTests` compares all of it with raylib while raylib is here.
- The names of `Key` are a file format (saved key bindings), its rows (0-9, A-Z, F1-F12, keypad 0-9) are counted on. A backend
  with other numbers translates, `Key` never changes.
- The client speaks to static doors in `src/Rts.Client/Backend/`: `GameWindow`, `UserInput` (keys, mouse, pointer, clipboard), `Draw2D`, `Draw3D`,
  `SoundOut.cs`. Each forwards to an interface (`IWindow`, `IInput`, `ICursor`, `IClipboard`, `IDraw2D`, `IDraw3D`, `ISoundOut`), whose comments say what a call means.
- **A call through a door allocates nothing** (`DoorCostTests`): the interface makes thousands per frame. The one exception is the text of the clipboard.
- Shapes keep the order and the meaning of raylib's parameters, so that the change of VK1 was a change of names and no pixel moved. No call
  without a caller in the game: a new shape enters its interface together with the code that needs it.
- raylib's side is `src/Rts.Client/Backend/Raylib/` alone (`RaylibWindow.cs`, `RaylibInput.cs`, `RaylibDraw2D.cs`, `RaylibDraw3D.cs`, `RaylibTypes.cs`, `Media*.cs`), and
  VK8 deletes it. `RaylibTypes` (`Rl()`, `Ours()`) is for the files that still hold raylib's own things: textures, render targets, meshes.
- **Which library is behind the doors** is chosen once, first thing in `GameApp.Run`, by `Gfx.Choose`: Vulkan (the default since VK8) or, with `--gfx gl`, raylib;
  no fallback from one to the other: without Vulkan 1.3 a message names the flag (`Ending.Tell`). With Vulkan nothing calls raylib (without its window it ends the process), the sound neither (VK8: `Gfx.ChooseSound`): its native library is never loaded
  (looked for in `/proc/PID/maps` during a game), only the managed binding `Raylib-cs.dll`, whose types stand in signatures;
  `RaylibTypes.Refuse` turns any call into an exception with the caller in its stack.
- Vulkan's side is `src/Rts.Client/Backend/Vulkan/`: `VulkanWindow.cs` (a window whose picture is Vulkan's), `VulkanFrame.cs` (gpu.md "The game's frame"), `VulkanDraw2D.cs` and
  `VulkanDraw2D.Pictures.cs` (the shapes, pictures and letters of a frame: gpu.md "The interface"), `VulkanDraw3D.cs` (world to screen and back; the shapes in the world are only collected here: rendering.md "The scene on Vulkan"). `GroundPick.cs` finds the ground under a pixel from the map alone.
- `--hidden --screenshot F.png` has no window at all on Vulkan: `SizeOnlyWindow` and `NoInput` of `Rts.Platform`. Every other run opens `SdlWindow` with `SdlInput`:
  `SdlInput.Take` turns events into the state of a frame without a window; `SdlKeys.cs` holds SDL's places on the keyboard as `Key`; `WindowSurface.cs` gives the window to `Rts.Gpu`, which does not know `Rts.Platform`. X11 or Wayland is SDL's choice, `SDL_VIDEO_DRIVER` is stronger.
- **Two sizes of the window.** `Width` / `Height` and `MonitorWidth` / `MonitorHeight` are window pixels: interface, pointer, picking, the camera's shape. `RenderWidth` / `RenderHeight`
  are the card's pixels: every picture that is drawn (`VulkanFrame.Target`, `PostFx` on raylib). They differ on a scaled Wayland screen (at 1.33: 600x360 and 800x480) and the game
  is sharp there; on X11 they are equal and the desktop does the scaling.
- SDL3's window as the desktop knows it: application id `rtsgame` (X11 and Wayland), so GNOME finds the icon of the installed `rtsgame.desktop`; without that file GNOME 50 shows
  a generic icon, whatever `SetIcon` gave (raylib's window too, which it never finds).
- Out of sight (`SdlWindow.Unseen`: minimised, or covered and the system says so) the frame is drawn and not shown, at 60 a second at most. Size of a maximised window: the
  resolution chosen in the settings comes with the way back to a normal window.
- No window, or no card for it: `Ending.cs` tells the player once, on the console and through `SdlMessage.cs` (a message window of the system's, which SDL shows also after its own end),
  exit code 1, nothing in the crash log. `Ending.PlayerIsThere` is the one place that says whether a window may wait for an answer: not with `--screenshot`, `--hidden` or `--frames`, nor in a test.
- The card is lost while playing (`GpuDeviceLostException` out of the loop of `GameApp.Run`): one more autosave where an autosave is allowed (`IScreen.SaveAtTheEnd`: not in a
  multiplayer game, a replay, a sandbox, or with the setting off; a screen that owns a paused game passes the call on) and only into an empty slot or after a minute of play
  (`Autosave.SlotAtTheEnd`: a card that fails at every start must not replace the good ones), then everything closes as at any end, each part also after a fault in another, then the
  report goes to `graphics-lost.log` beside the crash log and the message names both files, or says why no game was saved; exit code 1. The game does not go on: nothing makes the device again. `--lose-device N` simulates it (COMMANDS).
- The window's surface is lost and the window gives no other (`GpuSurfaceLostException`, VK8): the same way out and the same autosave, without a report; `--lose-window N` simulates it.
- `WindowFlags.BorderlessWindowMode` says what is there, not what was asked: a full screen that the system refuses leaves it, one that the system ends by itself takes it away.
- A new file of the client never names raylib: "The files that may still name raylib" below.

## Media: fonts, pictures, meshes, sound

- Fonts: `Media/TrueTypeFont.cs` reads the file (TrueType outlines only; anything else = null), `Media/GlyphCoverage.cs` and
  `Media/GlyphDistance.cs` draw a letter as coverage or as distances from its edge, `Media/FontAtlas.cs` puts the letters on one picture.
  They are ports of stb_truetype and stb_rect_pack, which raylib contains: the order of the float operations is part of the contract,
  `MediaFontTests` compares every byte and place with raylib.
  `FontAtlas.Measure` gives the size of a text without a window; `Media/BuiltInFont.cs` is raylib's small pixel font, for when no file is found or it is broken.
- Pictures: `Media/Picture.cs`, always RGBA with straight alpha, rows from the top. What a card gives back from a render target starts from
  the bottom: the caller turns it. `Media/PictureResize.cs` is a port of stb_image_resize2. `MediaPictureTests` compares
  each operation with raylib, byte by byte.
- PNG files: `Media/Png.cs` is the only PNG code (game, laboratory of `Rts.Gpu`, tests). It reads 8 bits a channel, not interlaced, and always writes PNG,
  whatever the name of the file ends with, packed at zlib's fastest level (the usual one costs a screenshot 0.25 s for a file 16 % smaller). `Load` and `Save` throw;
  `TryLoad` (null) and `TrySave` (false) are for a picture the game can do without: **a missing or broken file never ends the game** (no detail
  atlas = plain units, an empty tile on a sheet, `PICTURE NOT WRITTEN` and exit code 1 for a screenshot somebody asked for).
- The screen is read by `ShotCapture.ReadScreen` alone, before `GameWindow.EndFrame` ([rendering.md](rendering.md), "Comparing pictures").
- Meshes: `Media/MeshData.cs`, what a builder makes before any card has it; a stream that is null is one the mesh does not have. Streams of
  different lengths, indices outside and more than 65,535 vertices are refused at the making. `MeshBuilder.Build` makes it,
  `InstancedMesh` takes it to the card.
- Sound: `Media/ISoundOut.cs` is the only door to the loudspeakers; `Audio/` speaks to nothing else ([audio.md](audio.md)). No device is no error.
- `Media/OutputMixer.cs` (VK8) makes what the loudspeakers get, without a library: voices, streams, master volume, at 44,100 a second. Between the game's thread and the
  device's there is no lock: a change is one field, taken at the next block. Loudness is raylib's: a sound **or stream** in the centre comes out at 11/16 (-3.25 dB), one at the side
  whole on that side. That is not the law inside the game's own mixer (centre whole, `Mixer.cs`), which goes through this one as a stream.
- `Sdl/SdlSoundOut.cs` (VK8, with Vulkan): one SDL stream to the default device, 44,100 float stereo, in blocks of 441 of the device's frames (10 ms at 44,100, 9.2 ms at 48,000); SDL converts for the device and follows it when the
  default changes. When it finds none, `ISoundOut.Error` is SDL's reason, printed in the line that says there is no sound. The variables `SDL_AUDIO_DRIVER` and `SDL_AUDIO_DEVICE_SAMPLE_FRAMES` are stronger. A test opens only `dummy` or `disk`, and gives the hint before **every** opening:
  the end of SDL forgets hints, and the next opening would be on the loudspeakers. `disk` waits 10 ms **and** the time of the work, so a game reads there 37,000 to 41,000
  frames a second, not 44,100: that is the driver, no hole (a hole = zeros in the file while something plays).
  The Windows package holds `SDL3.dll` with WASAPI and DirectSound; under Wine the packaged game opened `dummy` and played two voice lines (`--voice-test`).
- SDL has two owners, window and sound: each starts and ends its part through `Sdl/SdlLibrary.cs`, never with a bare `SDL_Quit`, which would free what the other holds.
- Textures and letters of the interface go through `Draw2D` too: made from a `Picture` or a `FontAtlas`, written again, freed, drawn by a number of our own. **Who makes one frees
  it**; the door frees what is left when the window closes. A texture drawn in this frame may be freed or written at once, on Vulkan nothing waits for it.
- Raylib's side: `MediaFont`, `MediaPicture` and `MediaMesh` (VK7), `RaylibSoundOut` in `MediaSound.cs` (VK8), the only files that hand
  these types to raylib. The tests that compare with raylib go when it goes (VK8). What needs a window (textures, the screen, the upload of
  a font and of a mesh, raylib's own `ImageDrawText`) was compared once, on 2026-12-23, in a hidden one: 0 bytes different.

Files and top-level types of this area: [index/platform.txt](index/platform.txt) (generated).

## The doors

- Which door for what: a game action asks `Hotkeys` (input-ui.md), never `UserInput.KeyDown` for a key of the table; what is drawn or animated
  asks `FrameClock` for time and pointer (client.md "The clock of everything drawn"), never `GameWindow.Time` or `UserInput.MousePosition`;
  the rest (text fields, menus, window, modifiers) asks the doors.
- The doors are static because the immediate-mode interface calls them from everywhere; the object behind (`Backend`, `Cursor`, `Clipboard`) is a public
  field so that a test puts its own there: `FakeInput` (keys, characters, wheel, pointer, clipboard, clock). Such a test gives the field back
  when it ends and sits in `[Collection("HotkeyTable")]`, which runs alone: the fields are shared by the whole process.
- `Draw3D` holds the simple shapes in the world, the projection between world and screen, and the few states of the card that the overlays change
  (depth test, culling, matrix stack, `Flush`). A renderer that still speaks to the card keeps its `Rlgl` calls together: half of a state through the
  door and half beside it would be harder to move to Vulkan than either.

## What a library behind the doors must keep (for VK4)

Habits of the game that no picture shows. `InputHabitsTests` was written on the game before the doors and plays into raylib's own state;
`SdlInputTests` gives SDL's events by hand to `SdlInput.Take`, without a window, and expects the same answers; `InputDoorTests` plays into `FakeInput`:
it holds the game's half, whatever the library.
- **State changes once per frame**, in `GameWindow.EndFrame`; pressed and released last exactly one frame.
- **Keys** are places on the keyboard, not letters: `Key.Q` is right of Tab on every layout. `KeyPressed` ignores the system's repeat, `KeyRepeated` is
  only that repeat. Backspace takes one letter at the press and one per repeat; Enter and Escape never count at a repeat, or a held Enter would send twice.
  A key or button that goes down **and up** between two frames counts as pressed, and its release comes with the next frame (SDL3). raylib loses it for
  `KeyPressed` (it compares the state at two frames) and has it only in the key queue; nothing in the game relies on the loss.
- **The window goes behind**: every key and button held is let go at once, because the system sends their release to another window.
- **Key queue** (`NextKey`): all the keys of the frame, in order, 0 at the end. The key editor empties it when a capture begins.
- **Characters** (`NextChar`): all those of the frame, in order, after layout and dead keys, repeats included. A field that opens throws away those of its
  own frame, or the hotkey that opened it would be its first letter. SDL3 sends characters only while its text input is on.
- **Wheel**: away from the hand is positive; one step is 1, a touchpad gives fractions, and the zoom takes them (0.82 to the power of the steps).
- **Pointer**: free look holds it (`HoldPointer`) and reads where it is, frame after frame; it is moved back only within 40 pixels of the window's edge and
  at the end of the look, never every frame, because some systems lose motion after a move. A held pointer therefore still has a position; after
  `MovePointer` the position is the new one at once, or the camera turns back, and `MouseDelta` does not count the jump.
  Held: raylib only hides it, SDL3 gives the movements alone, at the speed of the ordinary pointer (`SDL_HINT_MOUSE_RELATIVE_SYSTEM_SCALE`: accelerated,
  on X11 and Wayland). On Wayland the first event of a look is sometimes missing (one of the mouse's many a second; seen on a headless screen).
  A pointer that is only hidden (the game draws its own over the world) stays the system's.
- X11: of the first steps of the wheel after the pointer comes in, one can be lost (seen once, cause unknown).
- **Edge scroll** wants the pointer over the window (`IsCursorOnScreen`) and the window in front (`IsFocused`).
- **Exit key**: none (`SetExitKey(Key.Null)`); Escape belongs to the menus. **Clipboard**: null for "nothing" and for "not text".
- **Drawing**: `Draw2D.Triangle` draws nothing for clockwise corners; scissors do not nest; blending goes back to alpha at `EndBlend`.
- Not covered by a test, to be tried by hand: the double click of the save and network lists (0.4 s), number fields, the prompt of the key editor.

## The files that may still name raylib

- `tools/client/raylib_files.txt` lists them, each with the module of track R that ends it. It only gets shorter: `RaylibFilesTests` is red for a file
  that names raylib and is not there, for a row whose file no longer does, and for a row without a module.
- The rows of `Rendering/` are the files that speak to the card (shaders, meshes, textures, `Rlgl`); in their signatures the types are ours already, so
  the rest of the client does not see raylib through them.
- `tools/client/doors.py` turns raylib's names into the doors' (COMMANDS "Build, tests, gates"; tests: `tools/test/test_doors.py`). It ends with the list of what it
  could not convert, exit 1, and with the calls that the files on the list keep (no error; new ones in a branch want a door by hand). A second run
  changes nothing. **A branch opened before VK1** is converted by it too, but only in the order of merges at
  the head of the script: merging main first gives a conflict in every file both sides changed.
