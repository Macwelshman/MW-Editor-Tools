using System;

namespace MW.EditorTools.Modules.LinePlacement
{
    internal readonly struct FenceRun
    {
        internal readonly int Count;
        internal readonly double First, Last;

        private FenceRun(int count, double first, double last)
        {
            Count = count;
            First = first;
            Last = last;
        }

        internal static FenceRun Plan(double length, double min, double max)
        {
            double pitch = max - min;
            double count = Math.Floor(length / pitch);
            if (!(pitch > 0) || double.IsInfinity(pitch) || !(count >= 1 && count <= 1024))
                return default;

            return new FenceRun((int)count, -min, (count - 1) * pitch - min);
        }
    }
}
