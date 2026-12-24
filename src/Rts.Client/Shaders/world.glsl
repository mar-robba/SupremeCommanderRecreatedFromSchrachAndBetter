// The last line of every shader that draws something solid into the picture of the world (ScenePasses.WorldFormat).
#ifndef WORLD_GLSL
#define WORLD_GLSL
// R11G11B10F has 6 bits after the point, blue 5: from 0.5 up that is coarser than the screen, and a smooth sky would show bands. So the
// color is rounded here, up or down by a grain, to a value that the format has: the mean stays, whatever way the card rounds.
vec4 ToWorld(vec3 color) {
    vec3 grain = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))) + vec3(0, 0.33, 0.67));
    vec3 c = max(color, vec3(1e-4)), step_ = exp2(floor(log2(c))) * vec3(1 / 64.0, 1 / 64.0, 1 / 32.0);
    return vec4(floor(c / step_ + grain) * step_, 1);
}
#endif
