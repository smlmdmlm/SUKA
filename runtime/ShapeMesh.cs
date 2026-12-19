// Adapted from the supplied Apocars 0.7.16 build by Maxim Loginov. See LICENSE.
using System.Collections.Generic;
using UnityEngine;

namespace Apocars
{
    internal static class ShapeMesh
    {
        public static Mesh Box(Vector3 c, Vector3 size)
        {
            Vector3 a = size / 2f;
            Vector3[] array = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                array[i] = c + Vector3.Scale(a, new Vector3(((i & 1) != 0) ? 1 : (-1), ((i & 2) != 0) ? 1 : (-1), ((i & 4) != 0) ? 1 : (-1)));
            }
            int[] triangles = new int[36]
            {
                0, 2, 1, 1, 2, 3, 4, 5, 6, 5,
                7, 6, 0, 1, 4, 1, 5, 4, 2, 6,
                3, 3, 6, 7, 0, 4, 2, 2, 4, 6,
                1, 3, 5, 3, 7, 5
            };
            return new Mesh
            {
                name = "box collider",
                vertices = array,
                triangles = triangles
            };
        }

        public static Mesh Tyre(Vector3 centre, Vector3 size)
        {
            const int steps = 20;
            int axle = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            int u = (axle + 1) % 3, v = (axle + 2) % 3;
            float radius = Mathf.Max(size[u], size[v]) * 0.5f;
            var vertices = new Vector3[2 * steps];
            var triangles = new List<int>();
            for (int i = 0; i < steps; ++i)
            {
                float angle = i * 2f * Mathf.PI / steps;
                var offset = Vector3.zero;
                offset[u] = Mathf.Cos(angle) * radius;
                offset[v] = Mathf.Sin(angle) * radius;
                offset[axle] = -size[axle] * 0.5f;
                vertices[i] = centre + offset;
                offset[axle] *= -1;
                vertices[i + steps] = centre + offset;
                int next = (i + 1) % steps;
                triangles.AddRange(new[] { i, next, i + steps, next, next + steps, i + steps });
                if (i > 0 && next > 0)
                    triangles.AddRange(new[] { 0, next, i, steps, steps + i, steps + next });
            }
            return new Mesh { name = "tyre collider", vertices = vertices, triangles = triangles.ToArray() };
        }
    }
}
