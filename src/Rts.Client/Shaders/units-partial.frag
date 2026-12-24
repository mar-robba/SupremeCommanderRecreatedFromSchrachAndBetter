#version 460
// A unit of which a part is there. What grows is cut by a level plane: through the cut one sees the inside, faces from behind, all of one light, so that they
// look like a lid (the models are closed). The rest of it is drawn by units-hologram.frag over the picture.
#include "units-lit.glsl"
layout(location = 9) flat in vec2 part;
void main() {
    Shade(); // first: it takes steps between pixels
    float under = part.x - inModel.w, wide = fwidth(inModel.w);
    vec3 made = InHaze(fog, InFogOfWar(fog, BuildLight, OnMap(view, place).xz), place);
    if (part.y != 0) { // burning away: holes that grow, with an ember at their edge; inside it is dark
        float gone = abs(part.y), left = Noises(sky, inModel.xz * 2.3 + vec2(inModel.y * 1.9, 0)).r * 0.65 + Noises(sky, inModel.zy * 5.1 + inModel.x).g * 0.35 - gone;
        if (left < 0) discard;
        if (!gl_FrontFacing) result.rgb *= 0.25;
        if (part.y > 0) result.rgb += vec3(2.2, 0.55, 0.08) * (1 - smoothstep(0, 0.08, left)) * min(gone * 6, 1);
    }
    if (under < 0 || Faded()) discard;
    if (part.y != 0) return;
    if (!gl_FrontFacing) result.rgb = made * 0.42;
    else result.rgb += made * exp(-under / max(0.05, 1.5 * wide));
}
