using System;
using MW.EditorTools.Modules.PropReplacer;
using Unity.Mathematics;

var point = new float3(5, 511.5f, 20);
var rotation = quaternion.RotateY(1.2f);
Check(FoliageRebuildPolicy.SamePose(point, rotation, point, rotation), "exact placement");
Check(FoliageRebuildPolicy.SamePose(point, rotation, point, new quaternion(-rotation.value)), "equivalent quaternion");
Check(!FoliageRebuildPolicy.SamePose(point, rotation, point + new float3(.01f, 0, 0), rotation), "shifted placement");
Check(!FoliageRebuildPolicy.SamePose(point, rotation, point, quaternion.identity), "changed orientation");
Check(!FoliageRebuildPolicy.SamePose(new float3(float.NaN), rotation, point, rotation), "nonfinite placement");
var expected = new float3(103.9795f, 511.9453f, 72.26838f);
var rebuilt = new float3(103.9795f, 511.9444f, 72.26838f);
var expectedRotation = new quaternion(0,-.9239078f,0,.3826157f);
var rebuiltRotation = new quaternion(.0004730947f,.9239072f,-.001156043f,-.3826145f);
Check(!FoliageRebuildPolicy.SamePose(rebuilt,rebuiltRotation,expected,expectedRotation),"recorded strict refusal");
Check(FoliageRebuildPolicy.SameGroundPose(rebuilt,rebuiltRotation,expected,expectedRotation),"logged native ground fitting");
Check(!FoliageRebuildPolicy.SameGroundPose(rebuilt+new float3(.02f,0,0),rebuiltRotation,expected,expectedRotation),"horizontal movement still fails");
Check(!FoliageRebuildPolicy.SameGroundPose(rebuilt+new float3(0,.15f,0),rebuiltRotation,expected,expectedRotation),"different elevation still fails");
Check(!FoliageRebuildPolicy.SameGroundPose(rebuilt,quaternion.identity,expected,expectedRotation),"different heading still fails");
Console.WriteLine("PASS: 10 native foliage pose verification checks.");

static void Check(bool matches, string label)
{
    if (!matches) throw new InvalidOperationException(label);
}
