using System;
using MW.EditorTools.Modules.LinePlacement;

Check(3.99, 0, 0, 0);
Check(4, 1, 1, 0);
Check(7.99, 1, 1, 0);
Check(8, 2, 2, 4);
Check(20, 5, 2, 4);

static void Check(double length, int count, int points, float distance)
{
    var run = FenceRun.Plan(length, -1, 3);
    if (run.Count != count || run.NativePointCount != points || run.NativeDistance != distance ||
        (count > 0 && (run.First != 1 || run.Last != 1 + (count - 1) * 4)))
        throw new InvalidOperationException($"Incorrect native placement plan for a {length} m drag.");
}
