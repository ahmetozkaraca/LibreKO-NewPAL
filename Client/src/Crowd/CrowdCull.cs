using System.Globalization;

namespace LibreKO.Crowd;

public static class CrowdCull
{
    public const int GroupSize = 64;
    public const int ViewPlanes = 6;
    public const int Vec4Bytes = 16;
    public const int ViewBytes = (ViewPlanes + 1) * Vec4Bytes;
    public const int PlacedVec4s = 5;
    public const int PlacedBytes = PlacedVec4s * Vec4Bytes;
    public const int PlacePushBytes = Vec4Bytes;
    public const int GatherPushBytes = BonePose.FloatsPerMatrix * sizeof(float) + Vec4Bytes;
    public const int CommandUints = 5;
    public const int CommandBytes = CommandUints * sizeof(uint);
    public const int InstanceCountUint = 1;
    public const int InstanceVec4s = CrowdPacking.FloatsPerInstance / CrowdPacking.FloatsPerVec4;
    public const int CounterUints = 2;
    public const int CounterBytes = CounterUints * sizeof(uint);

    public static int Groups(int count) => count <= 0 ? 1 : (count + GroupSize - 1) / GroupSize;

    public static string PlaceSource() => string.Create(CultureInfo.InvariantCulture, $$"""
#version 450
layout(local_size_x = {{GroupSize}}) in;

struct Entity { vec4 pose; vec4 bounds; vec4 frames; };
struct Placed { vec4 row0; vec4 row1; vec4 row2; vec4 frames; vec4 look; };

layout(set = 0, binding = 0, std430) restrict readonly buffer Entities { Entity e[]; } entities;
layout(set = 0, binding = 1, std430) restrict readonly buffer View { vec4 planes[{{ViewPlanes}}]; vec4 eye; } view;
layout(set = 0, binding = 2, std430) restrict writeonly buffer Places { Placed p[]; } placed;

layout(push_constant, std430) uniform Frame {
    uint count;
    uint pad0;
    uint pad1;
    uint pad2;
} frame;

void main() {
    uint i = gl_GlobalInvocationID.x;
    if (i >= frame.count) return;
    Entity en = entities.e[i];
    float alpha = en.bounds.w;
    vec3 center = en.pose.xyz + vec3(0.0, en.bounds.z, 0.0);
    float radius = en.bounds.y;
    bool shown = alpha > 0.0 && distance(center, view.eye.xyz) - radius <= view.eye.w;
    for (int k = 0; k < {{ViewPlanes}} && shown; k++) {
        if (dot(view.planes[k].xyz, center) - view.planes[k].w > radius) shown = false;
    }
    if (!shown) {
        placed.p[i].look = vec4(0.0);
        return;
    }
    float c = cos(en.pose.w) * en.bounds.x;
    float s = sin(en.pose.w) * en.bounds.x;
    placed.p[i].row0 = vec4(c, 0.0, s, en.pose.x);
    placed.p[i].row1 = vec4(0.0, en.bounds.x, 0.0, en.pose.y);
    placed.p[i].row2 = vec4(-s, 0.0, c, en.pose.z);
    placed.p[i].frames = en.frames;
    placed.p[i].look = vec4(clamp(alpha, 0.0, 1.0), 0.0, 0.0, 0.0);
}
""");

    public static string GatherSource() => string.Create(CultureInfo.InvariantCulture, $$"""
#version 450
layout(local_size_x = {{GroupSize}}) in;

struct Placed { vec4 row0; vec4 row1; vec4 row2; vec4 frames; vec4 look; };

layout(set = 0, binding = 0, std430) restrict readonly buffer Places { Placed p[]; } placed;
layout(set = 0, binding = 1, std430) restrict readonly buffer Members { uvec2 m[]; } members;
layout(set = 0, binding = 2, std430) restrict writeonly buffer Instances { vec4 d[]; } instances;
layout(set = 0, binding = 3, std430) restrict buffer Commands { uint c[]; } commands;
layout(set = 0, binding = 4, std430) coherent buffer Counters { uint c[]; } counters;

layout(push_constant, std430) uniform Bucket {
    vec4 row0;
    vec4 row1;
    vec4 row2;
    uint count;
    uint surfaces;
    uint counter;
    uint capacity;
} bucket;

const float LOOK_SCALE = {{CrowdPacking.LookScale:0.0}};
const float SHINE_LEVELS = {{CrowdPacking.ShineLevels}}.0;

shared bool last;

vec4 times(vec4 row) {
    return row.x * bucket.row0 + row.y * bucket.row1 + row.z * bucket.row2 + vec4(0.0, 0.0, 0.0, row.w);
}

void main() {
    uint i = gl_GlobalInvocationID.x;
    uint visible = bucket.counter * {{CounterUints}}u;
    if (i < bucket.count) {
        uvec2 member = members.m[i];
        Placed at = placed.p[member.x];
        if (at.look.x > 0.0) {
            uint slot = atomicAdd(counters.c[visible], 1u);
            if (slot < bucket.capacity) {
                uint o = slot * {{InstanceVec4s}}u;
                instances.d[o + 0u] = times(at.row0);
                instances.d[o + 1u] = times(at.row1);
                instances.d[o + 2u] = times(at.row2);
                uint param = member.y;
                vec3 tint = vec3(float(param & {{CrowdPacking.ChannelMask}}u),
                                 float((param >> {{CrowdPacking.ChannelBits}}u) & {{CrowdPacking.ChannelMask}}u),
                                 float((param >> {{2 * CrowdPacking.ChannelBits}}u) & {{CrowdPacking.ChannelMask}}u))
                            / {{CrowdPacking.ChannelMask}}.0;
                float look = float((param >> {{CrowdPacking.ShineShift}}u) & {{CrowdPacking.ShineMask}}u)
                    + SHINE_LEVELS * float((param >> {{CrowdPacking.GlowShift}}u) & {{CrowdPacking.GlowMask}}u);
                instances.d[o + 3u] = vec4(tint, at.look.x + LOOK_SCALE * look);
                instances.d[o + 4u] = at.frames;
            }
        }
    }
    memoryBarrierBuffer();
    barrier();
    if (gl_LocalInvocationIndex == 0u) {
        uint done = atomicAdd(counters.c[visible + 1u], 1u);
        last = done == gl_NumWorkGroups.x - 1u;
    }
    barrier();
    if (last && gl_LocalInvocationIndex == 0u) {
        uint shown = min(atomicAdd(counters.c[visible], 0u), bucket.capacity);
        for (uint s = 0u; s < bucket.surfaces; s++) commands.c[s * {{CommandUints}}u + {{InstanceCountUint}}u] = shown;
    }
}
""");
}
