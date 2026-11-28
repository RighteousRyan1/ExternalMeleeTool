using System.Numerics;
using ExternalMeleeTool.Melee;
using ExternalMeleeTool.Melee.Collision;

namespace MeleeVoip.Audio;

public static class Spatializer {
    // how far in front of the listener the stage is, in melee units (p sure its just meters)
    const float HRTF_DEPTH = 120f;
    const float STANDARD_DEPTH = 40f;

    public static float Falloff(FalloffConfig f, float distance) {
        if (distance <= f.MinDistance) return 1f;
        float range = Math.Max(f.MaxDistance - f.MinDistance, 0.01f);
        return Math.Clamp(1f - (distance - f.MinDistance) / range, 0f, 1f);
    }

    public static Vector3 Direction(Vector2 listener, Vector2 speaker, SpatializationMode mode) {
        var rel = speaker - listener;
        float depth = mode == SpatializationMode.Hrtf ? HRTF_DEPTH : STANDARD_DEPTH;
        return Vector3.Normalize(new Vector3(rel.X, rel.Y, -depth));
    }

    // pitch modifier in octaves
    public static float DopplerPitch(DopplerConfig d, float closingSpeed) =>
        1f + Math.Clamp(closingSpeed / d.FullShiftSpeed, -1f, 1f) * d.MaxPitchShift;

    // muffle scale from 0 to 1
    public static float Occlusion(OcclusionConfig o, Vector2 from, Vector2 to, List<(Vector2 Start, Vector2 End, MapLine Line)> lines) {
        var dist = to - from;
        float open = 1f;

        foreach (var (start, end, line) in lines) {
            var s = end - start;
            float denom = dist.X * s.Y - dist.Y * s.X;

            // epsilon might be too small....
            if (MathF.Abs(denom) < float.Epsilon) continue; // parallel

            var lstart = start - from;
            // how far along the path
            float t = (lstart.X * s.Y - lstart.Y * s.X) / denom;
             // how far along the line
            float d = (lstart.X * dist.Y - lstart.Y * dist.X) / denom;
            if (t < 0f || t > 1f || d < 0f || d >= 1f) continue;

            float amount = line.coll_property == CollProperty.DropThrough ? o.PlatformAmount : o.Materials.GetValueOrDefault(line.material_type, 0.3f);
            open *= 1f - Math.Clamp(amount, 0f, 1f);
        }
        return 1f - open;
    }
}
