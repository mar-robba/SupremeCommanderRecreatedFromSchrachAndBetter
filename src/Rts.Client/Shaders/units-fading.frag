#version 460
// A solid unit at the far end of the zoom, where the icons take over: it goes out pixel by pixel, in a grain that stands still on the screen.
#include "units-lit.glsl"
void main() {
    Shade(); // first: it takes steps between pixels, and beside a pixel that is gone there are none
    if (Faded()) discard;
}
