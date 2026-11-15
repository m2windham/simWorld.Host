#ifndef SIMWORLD_PALETTE_SWAY_INCLUDED
#define SIMWORLD_PALETTE_SWAY_INCLUDED

// Foliage sway for the palette material's plant variant (AGENTS.md §3: the world moves when you are not
// touching it). Pure vertex work, no texture and no CPU: each plant bends about its own base, more the
// higher a vertex stands above it, with a phase from where the plant stands so a stand of trees does not
// move in lockstep. Worked in world space because a delivered model's child transform turns Blender's
// Z-up into Unity's Y-up; object-space Y is not "up" for every model. The instance must be set up first.

// World units a vertex moves per (world unit of height above the base) squared, and its cap: a 3-unit
// poplar's crown moves about 0.15 of a cell, a knee-high bush barely at all.
#define SWAY_BEND 0.017
#define SWAY_MAX_HEIGHT 4.0

float3 SwayObjectPosition(float3 positionOS)
{
    float3 baseWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
    float3 positionWS = TransformObjectToWorld(positionOS);
    float h = clamp(positionWS.y - baseWS.y, 0.0, SWAY_MAX_HEIGHT);

    float phase = dot(baseWS.xz, float2(0.37, 0.61));
    float t = _Time.y;
    // A slow gust that rolls across the map, carrying a quicker flutter.
    float gust = 0.6 + 0.4 * sin(t * 0.35 + dot(baseWS.xz, float2(0.05, 0.03)));
    float2 bend = float2(sin(t * 1.3 + phase), sin(t * 0.9 + phase * 1.7 + 1.1)) * (gust * SWAY_BEND * h * h);

    positionWS.xz += bend;
    return TransformWorldToObject(positionWS);
}

#endif
