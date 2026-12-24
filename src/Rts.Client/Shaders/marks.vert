#version 460
#extension GL_GOOGLE_include_directive : require
#include "marks.glsl"
layout(location = 0) out vec4 color;
layout(location = 1) out vec2 texel;
layout(location = 2) flat out uint kind;
layout(location = 3) flat out vec4 box; // Bar: width, height, filled width. PipRow: side of a pip, their distance, the end of the last. The others: marks.frag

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

// A dot of the minimap; edge: how strong its dark edge of one window pixel is. Squares lie on whole pixels.
void Dot(uint shape, vec2 at, float radius, vec4 fill, float edge) {
    float wide = edge > 0 ? max(1, round(scale)) : 0, reach = shape == Square ? radius + wide : radius + 1.5 * wide + 1;
    if (shape == Square) at = floor(at - radius + 0.5) + radius;
    kind = Shapes + shape;
    color = fill;
    box = vec4(radius, wide, edge, 0);
    texel = (2 * Corners[gl_VertexIndex] - 1) * reach;
    Rectangle(at - reach, vec2(2 * reach));
}

// Turn 0: structures, what is dark of the shapes of teams or, without them, the dots; with teams turn 1: their fills. The selected come in the last one, white.
void UnitDot() {
    uint turn = gl_InstanceIndex / count, last = 1 + teams, entry = entries.of[gl_InstanceIndex % count], slot = entry & Slot;
    bool contact = (entry & Contact) != 0, chosen = !contact && Selected(slot), mine = chosen ? turn == last : turn < last;
    uint who = contact ? contacts.of[slot].modelAndArmy : now.rows[slot].modelAndArmy;
    vec3 place = contact ? contacts.of[slot].position : OnMap(view, PlaceBetween(view, before.rows[slot], now.rows[slot]));
    vec2 at = form.xy + place.xz * form.zw;
    MarkLook look = looks.of[who & 0xFFFF];
    vec4 army = colors.of[min(who >> 16, MaxArmies - 1)], fill = vec4(chosen ? vec3(1) : army.rgb, 1);
    if ((look.kind & IsStructure) != 0) {
        if (!mine || turn == 1 && last == 2) return;
        if (contact) fill = vec4(army.rgb * 0.6, 150.0 / 255);
        Dot(Square, at, round(max(dot + scale, look.footprint * form.z)) / 2, fill, contact ? 160.0 / 255 : 1);
    } else if ((look.kind & IsCommander) != 0) {
        if (mine && turn >= teams) Dot(Diamond, at, dot * 1.6, fill, 1);
    } else if (teams == 0) {
        if (mine) Dot(Square, at, dot / 2, fill, 0);
    } else if (turn == 0 || mine) {
        uint shape = uint(army.w);
        float radius = shape == Square ? round(thick * 1.7) / 2 : shape == Circle ? thick : shape == Diamond ? thick * 1.2 : thick * 1.25;
        if (shape == Triangle) at.y += thick * 0.2;
        if (turn == 0) Dot(shape, at, radius, vec4(0, 0, 0, 1), 1);
        else Dot(shape, at, radius, fill, 0);
    }
}

// A wreck at the strategic zoom, under the icons.
void WreckDot(vec4 wreck) {
    vec4 clip = ToScreen(view, FromCamera(view, wreck.xyz));
    if (clip.w <= 0) return;
    Dot(Square, (clip.xy / clip.w * 0.5 + 0.5) * size, round(wreck.w * scale) / 2, vec4(vec3(150, 146, 136), 200 * shown) / 255, 160 * shown / 255);
}

void RingAt(vec2 at, float side, vec4 fill) {
    kind = Ring;
    color = fill;
    box = vec4(64 / side);
    texel = Corners[gl_VertexIndex] * 64 - 32;
    Rectangle(at - side / 2, vec2(side));
}

// A radar contact: two rings that beat, or, once it was seen, one ring around its icon; on the minimap one ring.
void Blip() {
    MarkContact seen = contacts.of[count + (what == Blips ? gl_InstanceIndex / 2 : gl_InstanceIndex)];
    uint army = seen.modelAndArmy >> 16, model = seen.modelAndArmy & 0xFFFF;
    vec3 fill = colors.of[army < MaxArmies ? army : Bad].rgb, back = vec3(seen.velocity.x, 0, seen.velocity.y) * (0.1 * (1 - view.part)); // a tick is 0.1 s
    if (what == BlipDots) {
        RingAt(form.xy + (seen.position - back).xz * form.zw, dot * 2.6 + 4 * scale, vec4(fill, 1));
        return;
    }
    vec4 clip = ToScreen(view, FromCamera(view, seen.position) - back + vec3(0, 0.6, 0));
    if (clip.w <= 0) return;
    vec2 at = (clip.xy / clip.w * 0.5 + 0.5) * size;
    float pulse = 0.5 + 0.5 * sin(time * 4 + seen.phase);
    bool second = (gl_InstanceIndex & 1) != 0;
    fill = mix(fill, vec3(1), 0.2);
    if (model == 0xFFFF) {
        if (second) RingAt(at, (28 + pulse * 12) * scale, vec4(fill, 90.0 / 255 * (1 - pulse)));
        else RingAt(at, (20 + pulse * 3) * scale, vec4(fill, 240.0 / 255));
        return;
    }
    MarkLook look = looks.of[model];
    float side = look.side;
    if (!second) {
        RingAt(at, side * 1.25 + pulse * 6 * scale, vec4(fill, (70 + 50 * pulse) / 255));
        return;
    }
    kind = OnRadar;
    color = vec4(fill, 235.0 / 255);
    box = vec4(look.cell & 0xFFFF, look.cell >> 16, side, 0);
    texel = box.xy + Corners[gl_VertexIndex] * side;
    Rectangle(floor(at - side * 0.5 + 0.5), vec2(side));
}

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
    if (what == Wrecks) { WreckDot(colors.of[gl_InstanceIndex]); return; }
    if (what == Dots) { UnitDot(); return; }
    if (what >= Blips) { Blip(); return; }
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
    if (contact) return;
    float damage = now.rows[slot].damage, left = clamp(building ? now.rows[slot].built : 1 - damage, 0, 1);
    if (!building && damage <= 0.001) return;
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
