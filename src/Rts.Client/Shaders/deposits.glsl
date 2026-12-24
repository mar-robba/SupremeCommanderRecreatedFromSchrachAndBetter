// What the two shaders of the deposits share (SceneMap.Deposits). After view.glsl, fog.glsl and ground.glsl.
struct Deposit { vec2 place; uint kind; uint unused; }; // 0 mass, 1 hydrocarbon
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer Deposits { Deposit rows[]; };
layout(push_constant) uniform DepositParameters {
    View view; Fog fog; Ground ground; GroundCorners corners; Deposits deposits;
    float pixelAtOne; // map units that a pixel covers, one unit from the camera
};
