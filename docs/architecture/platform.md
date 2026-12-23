# Platform: the game's own doors (track R, VK1)

What the game says to the machine, in types of its own, so that the library behind can change: raylib today, SDL3 and Vulkan from
VK4 to VK8. Design and decisions: [track R](../roadmap2/track-R-render-core.md) sections 4.1 (rule 9) and "VK1".

**Contracts of this area**
- `src/Rts.Platform` has no package, no reference to the game, and names no library and no unit.
- `Colour` is 4 bytes R G B A, `RectF` 4 floats, `Camera3` and `Ray3` have the memory of raylib's; `Key` and `MouseKey` have the names and the numbers of
  raylib (GLFW). A backend converts by reinterpreting. `PlatformTypesTests` compares all of it with raylib while raylib is here.
- The names of `Key` are a file format (saved key bindings), its rows (0-9, A-Z, F1-F12, keypad 0-9) are counted on. A backend
  with other numbers translates, `Key` never changes.

## Media: fonts, pictures, meshes, sound (VK1 part b)

- Fonts: `Media/TrueTypeFont.cs` reads the file (TrueType outlines only; anything else = null), `Media/GlyphCoverage.cs` and
  `Media/GlyphDistance.cs` draw a letter as coverage or as distances from its edge, `Media/FontAtlas.cs` puts the letters on one picture.
  They are ports of stb_truetype and stb_rect_pack, which raylib contains: the order of the float operations is part of the contract,
  `MediaFontTests` compares every byte and place with raylib. `Ui.cs` still loads through raylib until the join of VK1.
  `FontAtlas.Measure` gives the size of a text without a window; `Media/BuiltInFont.cs` is raylib's small pixel font, for when no file is found.
- Pictures: `Media/Picture.cs`, always RGBA with straight alpha, rows from the top. What a card gives back from a render target starts from
  the bottom: the caller turns it. `Media/Png.cs` throws on what it cannot read (raylib gave an empty image). `Media/PictureResize.cs` is a
  port of stb_image_resize2. `MediaPictureTests` compares each operation with raylib, byte by byte.
- Meshes: `Media/MeshData.cs`, what a builder makes before any card has it; a stream that is null is one the mesh does not have. Streams of
  different lengths, indices outside and more than 65,535 vertices are refused at the making. The builders of `Rendering/` still fill raylib's
  `Mesh` until the join.
- Sound: `Media/ISoundOut.cs` is the only door to the loudspeakers; `Audio/` speaks to nothing else ([audio.md](audio.md)). No device is no error.
- Raylib's side is `src/Rts.Client/Backend/Raylib/Media*.cs` (`MediaFont`, `MediaPicture`, `MediaMesh`, `RaylibSoundOut`), the only files that hand
  these types to raylib. They and the tests that compare with raylib go with it (VK8). What needs a window (textures, the screen, the upload of
  a font and of a mesh, raylib's own `ImageDrawText`) was compared once, on 2026-12-23, in a hidden one: 0 bytes different.

Files and top-level types of this area: [index/platform.txt](index/platform.txt) (generated).
