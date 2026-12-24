// (R6) What stands for a unit on the flat screen: strategic icons, health ticks, bars, minimap dots, contacts. The C# twin: Rendering/Core/UnitMarks.cs.
#extension GL_EXT_buffer_reference : require
#include "row.glsl"
// cell: its corner in the sheet, x and y << 16; side in pixels of the card; radius and middle: what the bars stand clear of, half its height, on the map.
struct MarkLook { uint cell; uint side; float footprint; uint kind; float radius; float middle; };
struct MarkContact { vec3 position; uint modelAndArmy; vec2 velocity; float phase; uint flags; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer MarkLooks { MarkLook of[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer MarkContacts { MarkContact of[]; };
layout(buffer_reference, std430, buffer_reference_align = 16) readonly buffer MarkColors { vec4 of[]; }; // the armies (w = shape of the team), then the bars. Wrecks: place and side of each dot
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
    vec4 form;          // Dots, BlipDots: where the map begins, pixels a map unit. Bars: size of the interface, heights of the health bar, of the thin ones, side of a pip
    uint sheet, nearest;
    float thick;        // of a health tick; Dots: radius of the shape of a team
    float dot;          // side of a dot
    uint what;
    uint count;         // instances of one round; the dots go over their list more than once. Blips, BlipDots: rows of the contacts before the first
    float time;
    uint teams;         // 1: the shape of a dot says the team
};
const uint Icons = 0, Ticks = 1, Bars = 2, Dots = 3, Blips = 4, BlipDots = 5, Wrecks = 6; // what; blips = radar contacts, two instances each on the screen, one on the minimap
const uint Contact = 0x80000000, Building = 0x40000000, Slot = 0x0FFFFFFF; // an entry
const uint IsStructure = 1, IsCommander = 2;                        // MarkLook.kind
// Bars: an entry is two words, the slot and what to draw of it: how full in 65535ths (Pips: how many), its color << 16, its line << 24.
const uint HealthLine = 0, ShieldLine = 1, FuelLine = 2, Pips = 3;
const uint Plain = 0, FromSheet = 1, Bar = 2, PipRow = 3, OnRadar = 4, Ring = 5, Shapes = 6; // what a pixel does; Shapes + one of the next line
const uint Circle = 0, Square = 1, Diamond = 2, Triangle = 3;       // DotMark
const uint MaxArmies = 32, Good = 32, Warn = 33, Bad = 34, Built = 35;
