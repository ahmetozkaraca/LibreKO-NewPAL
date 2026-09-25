using System.Globalization;

namespace LibreKO.Crowd;

public static class CrowdCull
{
    public const int GroupSize = 64;
    public const int PushConstantBytes = 64;
    public const int ViewBytes = 112;
    public const int CommandUints = 5;
    public const int InstanceCountUint = 1;
    public const int InstanceVec4s = CrowdPacking.FloatsPerInstance / 4;

    public static string Source() => string.Create(CultureInfo.InvariantCulture, $$"""
#version 450
layout(local_size_x = {{GroupSize}}) in;

struct Entity { vec4 pose; vec4 bounds; vec4 frames; };

layout(set = 0, binding = 0, std430) restrict readonly buffer Entities { Entity e[]; } entities;
layout(set = 0, binding = 1, std430) restrict readonly buffer View { vec4 planes[6]; vec4 eye; } view;
layout(set = 0, binding = 2, std430) restrict readonly buffer Members { uvec2 m[]; } members;
layout(set = 0, binding = 3, std430) restrict writeonly buffer Instances { vec4 d[]; } instances;
layout(set = 0, binding = 4, std430) restrict buffer Commands { uint c[]; } commands;

layout(push_constant, std430) uniform Bucket {
    vec4 row0;
    vec4 row1;
    vec4 row2;
    uint count;
    uint surfaces;
    uint pad0;
    uint pad1;
} bucket;

const float LOOK_SCALE = {{CrowdPacking.LookScale:0.0}};
const float SHINE_LEVELS = {{CrowdPacking.ShineLevels}}.0;

shared uint visible;

vec4 times(vec4 row) {
    return row.x * bucket.row0 + row.y * bucket.row1 + row.z * bucket.row2 + vec4(0.0, 0.0, 0.0, row.w);
}

void main() {
    if (gl_LocalInvocationIndex == 0u) visible = 0u;
    barrier();
    for (uint i = gl_LocalInvocationIndex; i < bucket.count; i += {{GroupSize}}u) {
        uvec2 member = members.m[i];
        Entity en = entities.e[member.x];
        float alpha = en.bounds.w;
        if (alpha <= 0.0) continue;
        vec3 center = en.pose.xyz + vec3(0.0, en.bounds.z, 0.0);
        float radius = en.bounds.y;
        if (distance(center, view.eye.xyz) - radius > view.eye.w) continue;
        bool inside = true;
        for (int k = 0; k < 6; k++) {
            if (dot(view.planes[k].xyz, center) - view.planes[k].w > radius) { inside = false; break; }
        }
        if (!inside) continue;
        uint slot = atomicAdd(visible, 1u);
        float c = cos(en.pose.w) * en.bounds.x;
        float s = sin(en.pose.w) * en.bounds.x;
        uint o = slot * {{InstanceVec4s}}u;
        instances.d[o + 0u] = times(vec4(c, 0.0, s, en.pose.x));
        instances.d[o + 1u] = times(vec4(0.0, en.bounds.x, 0.0, en.pose.y));
        instances.d[o + 2u] = times(vec4(-s, 0.0, c, en.pose.z));
        uint param = member.y;
        vec3 tint = vec3(float(param & {{CrowdPacking.ChannelMask}}u),
                         float((param >> {{CrowdPacking.ChannelBits}}u) & {{CrowdPacking.ChannelMask}}u),
                         float((param >> {{2 * CrowdPacking.ChannelBits}}u) & {{CrowdPacking.ChannelMask}}u))
                    / {{CrowdPacking.ChannelMask}}.0;
        float look = float((param >> {{CrowdPacking.ShineShift}}u) & {{CrowdPacking.ShineMask}}u)
            + SHINE_LEVELS * float((param >> {{CrowdPacking.GlowShift}}u) & {{CrowdPacking.GlowMask}}u);
        instances.d[o + 3u] = vec4(tint, clamp(alpha, 0.0, 1.0) + LOOK_SCALE * look);
        instances.d[o + 4u] = en.frames;
    }
    memoryBarrierShared();
    barrier();
    if (gl_LocalInvocationIndex == 0u) {
        for (uint s = 0u; s < bucket.surfaces; s++) commands.c[s * {{CommandUints}}u + {{InstanceCountUint}}u] = visible;
    }
}
""");
}
