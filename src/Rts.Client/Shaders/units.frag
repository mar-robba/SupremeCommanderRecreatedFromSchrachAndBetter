#version 460
// A solid unit. It never discards, so the card throws away what is hidden before it is shaded.
#include "units-lit.glsl"
void main() { Shade(); }
