#version 460
#extension GL_EXT_buffer_reference : require
// Six corners a letter. place: pixels of the atlas from the picture's corner, and size. inAtlas: the same from 0 to 1.
struct GlyphRow { vec4 place; vec4 inAtlas; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Glyphs { GlyphRow rows[]; };
layout(push_constant) uniform TextParameters { Glyphs glyphs; vec2 pictureSize; float scale; uint atlas; uint smoothing; };
layout(location = 0) out vec2 uv;
layout(location = 1) flat out uvec2 numbers;
void main() {
    GlyphRow glyph = glyphs.rows[gl_VertexIndex / 6];
    int c = gl_VertexIndex % 6;
    vec2 corner = vec2(c == 1 || c == 2 || c == 4, c == 2 || c == 4 || c == 5);
    uv = glyph.inAtlas.xy + corner * glyph.inAtlas.zw;
    numbers = uvec2(atlas, smoothing);
    gl_Position = vec4((glyph.place.xy + corner * glyph.place.zw) * scale / pictureSize * 2 - 1, 0, 1);
}
