# Platform: the game's own doors (track R, VK1)

What the game says to the machine, in types of its own, so that the library behind can change: raylib today, SDL3 and Vulkan from
VK4 to VK8. Design and decisions: [track R](../roadmap2/track-R-render-core.md) sections 4.1 (rule 9) and "VK1".

**Contracts of this area**
- `src/Rts.Platform` has no package, no reference to the game, and names no library and no unit.
- `Colour` is 4 bytes R G B A, `RectF` 4 floats, `Camera3` and `Ray3` have the memory of raylib's; `Key` and `MouseKey` have the names and the numbers of
  raylib (GLFW). A backend converts by reinterpreting. `PlatformTypesTests` compares all of it with raylib while raylib is here.
- The names of `Key` are a file format (saved key bindings), its rows (0-9, A-Z, F1-F12, keypad 0-9) are counted on. A backend
  with other numbers translates, `Key` never changes.

## Media: fonts, pictures, sound (VK1 part b)

- Fonts: `Media/TrueTypeFont.cs` reads the file (TrueType outlines only; anything else = null), `Media/GlyphCoverage.cs` and
  `Media/GlyphDistance.cs` draw a letter as coverage or as distances from its edge, `Media/FontAtlas.cs` puts the letters on one picture.
  They are ports of stb_truetype and stb_rect_pack, which raylib contains: the order of the float operations is part of the contract,
  `MediaFontTests` compares every byte and place with raylib. `Ui.cs` still loads through raylib until the join of VK1.

Files and top-level types of this area: [index/platform.txt](index/platform.txt) (generated).
