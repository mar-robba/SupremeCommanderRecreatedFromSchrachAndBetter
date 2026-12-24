#version 460
// A solid unit that is small in the picture, at the far end of the zoom, where the icons take over: it goes out pixel by pixel, in a grain that stands still on the screen.
#include "units-small.glsl"
void main() {
    Shade(); // first: it takes steps between pixels, and beside a pixel that is gone there are none
    if (fract(52.9829189 * fract(dot(floor(gl_FragCoord.xy), vec2(0.06711056, 0.00583715)))) >= shown) discard;
}
