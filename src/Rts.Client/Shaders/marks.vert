#version 460
#extension GL_GOOGLE_include_directive : require
#include "marks.glsl"
layout(location = 0) out vec4 color;
layout(location = 1) out vec2 texel;
layout(location = 2) flat out uint kind;
layout(location = 3) flat out vec4 box; // Bar: width, height, filled width. PipRow: side of a pip, their distance, the end of the last

const vec2 Corners[6] = vec2[](vec2(0, 0), vec2(0, 1), vec2(1, 1), vec2(0, 0), vec2(1, 1), vec2(1, 0));

void Rectangle(vec2 from, vec2 sides) {
    gl_Position = vec4((from + Corners[gl_VertexIndex % 6] * sides) / size * 2 - 1, 0, 1);
}

// The health bar over a unit, the shield's above it, the fuel's below it, the marks of rank at its right end: one rectangle each, with its dark edge.
void BarOver(MarkLook look, vec3 place, uint piece) {
    vec4 clip = ToScreen(view, place + vec3(0, look.middle, 0));
    if (clip.w <= 0) return;
    vec2 at = (clip.xy / clip.w * 0.5 + 0.5) * size;
    float radius = look.radius * length(vec3(view.toScreen[0][0], view.toScreen[1][0], view.toScreen[2][0])) * size.x * 0.5 / clip.w;
    float ui = form.x, high = form.y, thin = form.z, pip = form.w, edge = max(1, round(scale));
    // As wide as HealthBars.Width says, just above the bracket of the selection (HealthBars.BarOrigin).
    float wide = clamp(14 + look.radius * 6, 18, 60) * ui;
    wide = round(clamp(radius * 1.2, wide * 0.5, wide * 1.6));
    vec2 from = round(vec2(at.x - wide * 0.5, at.y - max(radius * 1.1, 6 * ui) - round(2 * ui) - high)), sides;
    uint line = piece >> 24;
    float part = float(piece & 0xFFFF);
    color = vec4(colors.of[piece >> 16 & 0xFF].rgb, 1);
    if (line == Pips) {
        kind = PipRow;
        from += vec2(wide + 2 * edge, round((high - pip) * 0.5));
        sides = vec2(part * (pip + edge) - edge, pip);
        box = vec4(pip, pip + edge, sides.x, 0);
    } else {
        kind = Bar;
        sides = vec2(wide, line == HealthLine ? high : thin);
        if (line == ShieldLine) from.y -= thin + 2 * edge;
        if (line == FuelLine) from.y += high + 2 * edge;
        box = vec4(sides, round(wide * part / 65535), 0);
    }
    texel = Corners[gl_VertexIndex] * (sides + 2 * edge) - edge;
    Rectangle(from - edge, sides + 2 * edge);
}

bool Selected(uint slot) { return (selected.of[slot >> 5] >> (slot & 31) & 1) != 0; }

void main() {
    gl_Position = vec4(2, 2, 0, 1); // outside: nothing to see unless a branch below says so
    color = vec4(0);
    texel = vec2(0);
    kind = Plain;
    box = vec4(0);
    if (what == Bars) {
        uint unit = entries.of[2 * gl_InstanceIndex];
        BarOver(looks.of[now.rows[unit].modelAndArmy & 0xFFFF], PlaceBetween(view, before.rows[unit], now.rows[unit]), entries.of[2 * gl_InstanceIndex + 1]);
        return;
    }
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
