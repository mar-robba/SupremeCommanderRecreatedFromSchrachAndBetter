// From the map to the screen. The C# twin: FrameData.cs.
#ifndef VIEW_GLSL
#define VIEW_GLSL
#extension GL_EXT_buffer_reference : require
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer View {
    mat4 toScreen; // turns and projects, moves nothing: y down, depth 1 near and 0 far away
    vec3 focus;    // the camera stands at focus + offset
    float part;    // of the tick now running, 0 to 1
    vec3 offset;
    float unused;
};

// Where a place of the map is from the camera: the first thing to do with a position. On an 81 km map a float32 step is a
// visible part of a pixel, and only this difference is exact. "precise": no compiler may add focus and offset first.
vec3 FromCamera(View view, vec3 onMap) {
    precise vec3 place = (onMap - view.focus) - view.offset;
    return place;
}

// Back, for what is read from a grid of the map (fog of war, lights): never for a place on the screen.
vec3 OnMap(View view, vec3 fromCamera) { return fromCamera + view.offset + view.focus; }

// From the camera through a point of the screen, x and y from -1 to 1, y down: not of length 1. The rows of toScreen are the axes of the camera.
vec3 Ray(View view, vec2 onScreen) {
    vec3 right = vec3(view.toScreen[0][0], view.toScreen[1][0], view.toScreen[2][0]), down = vec3(view.toScreen[0][1], view.toScreen[1][1], view.toScreen[2][1]);
    vec3 ahead = vec3(view.toScreen[0][3], view.toScreen[1][3], view.toScreen[2][3]);
    return ahead + right * (onScreen.x / dot(right, right)) + down * (onScreen.y / dot(down, down));
}

// How far ahead of the camera, along the middle of its view, lies what left this depth: gl_Position.w of it. Nothing there (depth 0): very far.
float AheadOf(View view, float depth) { return view.toScreen[3][2] / max(depth, 1e-12); }

vec4 ToScreen(View view, vec3 fromCamera) { return view.toScreen * vec4(fromCamera, 1); }
#endif
