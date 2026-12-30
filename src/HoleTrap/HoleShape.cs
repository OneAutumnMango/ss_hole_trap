using System.Collections.Generic;
using UnityEngine;

namespace SlipSkidHoleTrap
{
    /// <summary>
    /// Planes (xyz = outward normal, w = offset) in the hole's own space, where the cylinder has radius 1 and runs
    /// from y = -1 to 1. Rotation and stretch come from the hole's matrix.
    /// </summary>
    public static class HoleShape
    {
        public static Vector4[] Cylinder(int sides = 24)
        {
            var planes = new List<Vector4>();
            for (int i = 0; i < sides; i++)
            {
                float a = 2 * Mathf.PI * i / sides;
                planes.Add(new Vector4(Mathf.Cos(a), 0, Mathf.Sin(a), 1));
            }
            planes.Add(new Vector4(0, 1, 0, 1));
            planes.Add(new Vector4(0, -1, 0, 1));
            return planes.ToArray();
        }
    }
}
