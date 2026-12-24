// (R6) What stands for a unit on the flat screen: strategic icons, health ticks, minimap dots, contacts. The C# twin: Rendering/Core/UnitMarks.cs.
#extension GL_EXT_buffer_reference : require
#include "row.glsl"
struct MarkLook { uint cell; uint side; float footprint; uint kind; }; // cell: its corner in the sheet, x and y << 16; side in pixels of the card
struct MarkContact { vec3 position; uint modelAndArmy; vec2 velocity; float phase; uint flags; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer MarkLooks { MarkLook of[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer MarkContacts { MarkContact of[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer MarkColors { vec4 of[]; }; // the armies (w = shape of the team), then the bars
layout(buffer_reference, std430, buffer_reference_align = 8) readonly buffer MarkWords { uint of[]; };
layout(push_constant) uniform MarksParameters {
    View view;
    UnitRows before;
    UnitRows now;
    MarkContacts contacts;
    MarkWords entries;
    MarkLooks looks;
    MarkColors colors;
    MarkWords selected; // one bit a slot
    vec2 size;          // of the picture, in pixels of the card, as everything here
    float scale;        // pixels of the card in one of the window
    float shown;        // 1, less while icons and units share the screen
    vec4 map;           // the minimap: where the map begins, pixels a map unit
    uint sheet, nearest;
    float thick;        // of a health tick
    float dot;          // side of a dot
    uint what;
    uint count;         // instances of one round; the dots go over their list more than once
    float time;
    uint teams;         // 1: the shape of a dot says the team
};
const uint Icons = 0, Ticks = 1, Dots = 2;                          // what
const uint Contact = 0x80000000, Building = 0x40000000, Slot = 0x0FFFFFFF; // an entry
const uint IsStructure = 1, IsCommander = 2;                        // MarkLook.kind
const uint Plain = 0, FromSheet = 1;                                // what a pixel does
const uint MaxArmies = 32, Good = 32, Warn = 33, Bad = 34, Built = 35;
