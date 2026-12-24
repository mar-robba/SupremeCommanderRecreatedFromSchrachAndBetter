// Who burns away: under 0 there is a hole. The same for the picture and for the sun's shadow. "gone": 0 = whole, 1 = nothing left. After sky.glsl.
float Left(Sky sky, vec3 inModel, float gone) {
    return Noises(sky, inModel.xz * 2.3 + vec2(inModel.y * 1.9, 0)).r * 0.65 + Noises(sky, inModel.zy * 5.1 + inModel.x).g * 0.35 - gone;
}
