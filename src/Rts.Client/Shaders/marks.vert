#version 460
#extension GL_GOOGLE_include_directive : require
#include "marks.glsl"
layout(location = 0) out vec4 color;
layout(location = 1) out vec2 texel;
layout(location = 2) flat out uint kind;

const vec2 Corners[6] = vec2[](vec2(0, 0), vec2(0, 1), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(1, 0));

void Rectangle(vec2 from, vec2 sides) {
    gl_Position = vec4((from + Corners[gl_VertexIndex % 6] * sides) / size * 2 - 1, 0, 1);
}

bool Selected(uint slot) { return (selected.of[slot >> 5] >> (slot & 31) & 1) != 0; }

void main() {
    gl_Position = vec4(2, 2, 0, 1); // outside: nothing to see unless a branch below says so
    color = vec4(0);
    texel = vec2(0);
    kind = Plain;
    uint entry = entries.of[gl_InstanceIndex % count], slot = entry & Slot;
    bool contact = (entry & Contact) != 0, building = (entry & Building) != 0;
    uint who = contact ? contacts.of[slot].modelAndArmy : now.rows[slot].modelAndArmy;
    vec3 place = contact ? FromCamera(view, contacts.of[slot].position) : PlaceBetween(view, before.rows[slot], now.rows[slot]);
    MarkLook look = looks.of[who & 0xFFFF];
    vec4 clip = ToScreen(view, place);
    if (clip.w <= 0) return;
    vec2 at = (clip.xy / clip.w * 0.5 + 0.5) * size;
    if (what == Icons) {
        float side = look.side;
        kind = FromSheet;
        bool chosen = !contact && Selected(slot);
        texel = vec2(look.cell & 0xFFFF, look.cell >> 16) + vec2(chosen ? side : 0, 0) + Corners[gl_VertexIndex] * side;
        vec3 army = colors.of[min(who >> 16, MaxArmies - 1)].rgb;
        if (contact) army = mix(army, vec3(120.0 / 255), 0.55);
        else if (building) army = mix(army, vec3(150, 210, 255) / 255, 0.6);
        color = vec4(army, shown * (contact ? 0.75 : 1));
        Rectangle(floor(at - side * 0.5 + 0.5), vec2(side)); // on whole pixels, and so is each texel
        return;
    }
    // A health tick: a dark rectangle and the part that is left over it.
    float damage = now.rows[slot].damage, left = clamp(building ? now.rows[slot].built : 1 - damage, 0, 1);
    if (contact || !building && damage <= 0.001) return;
    float edge = max(1, round(scale)), width = round(look.side * 0.7);
    vec2 from = floor(vec2(at.x - width * 0.5, at.y + look.side * 0.5 + scale) + 0.5);
    if (gl_VertexIndex < 6) {
        color = vec4(0, 0, 0, 180.0 / 255 * shown);
        Rectangle(from - edge, vec2(width, thick) + 2 * edge);
    } else {
        color = vec4(colors.of[building ? Built : left > 0.5 ? Good : left > 0.25 ? Warn : Bad].rgb, 230.0 / 255 * shown);
        Rectangle(from, vec2(round(width * left), thick));
    }
}
