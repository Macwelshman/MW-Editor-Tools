using Unity.Mathematics;

namespace MW.EditorTools.Modules.PropReplacer
{
    internal static class FoliageRebuildPolicy
    {
        internal static bool SamePose(float3 position, quaternion rotation, float3 expectedPosition, quaternion expectedRotation) =>
            math.distancesq(position, expectedPosition) <= 0.000001f &&
            math.min(math.lengthsq(rotation.value - expectedRotation.value),
                math.lengthsq(rotation.value + expectedRotation.value)) <= 0.000001f;

        internal static bool SameGroundPose(float3 position, quaternion rotation, float3 expectedPosition, quaternion expectedRotation) =>
            math.lengthsq(position.xz - expectedPosition.xz) <= 0.000001f &&
            math.abs(position.y - expectedPosition.y) <= .05f &&
            SameGroundHeading(expectedRotation, rotation);

        internal static bool SameGroundHeading(quaternion authored, quaternion live)
        {
            var source = math.mul(authored, new float3(0, 0, 1)).xz;
            var actual = math.mul(live, new float3(0, 0, 1)).xz;
            return math.lengthsq(source) > .0001f && math.lengthsq(actual) > .0001f &&
                math.lengthsq(math.normalize(source) - math.normalize(actual)) < 4e-8f;
        }
    }
}
