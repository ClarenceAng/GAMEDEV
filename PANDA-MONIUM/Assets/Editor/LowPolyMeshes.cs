using System.Collections.Generic;
using UnityEngine;

namespace Pandamonium.EditorTools
{
    /// <summary>
    /// Generates the flat-shaded low-poly meshes the scene is built from. Every triangle gets its
    /// own three vertices and its face normal, which is what gives the faceted low-poly look under
    /// a single directional light. All shapes fit a unit box centred like Unity's own primitives.
    /// </summary>
    static class LowPolyMeshes
    {
        /// <summary>Sphere of diameter 1. 0 subdivisions = 20 faces (rocks), 1 = 80 faces (round shapes).</summary>
        public static Mesh Icosphere(int subdivisions)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var verts = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
            };
            var faces = new List<int[]>
            {
                new[] {0, 11, 5}, new[] {0, 5, 1}, new[] {0, 1, 7}, new[] {0, 7, 10}, new[] {0, 10, 11},
                new[] {1, 5, 9}, new[] {5, 11, 4}, new[] {11, 10, 2}, new[] {10, 7, 6}, new[] {7, 1, 8},
                new[] {3, 9, 4}, new[] {3, 4, 2}, new[] {3, 2, 6}, new[] {3, 6, 8}, new[] {3, 8, 9},
                new[] {4, 9, 5}, new[] {2, 4, 11}, new[] {6, 2, 10}, new[] {8, 6, 7}, new[] {9, 8, 1}
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized * 0.5f;

            for (int s = 0; s < subdivisions; s++)
            {
                var midCache = new Dictionary<long, int>();
                var next = new List<int[]>();
                foreach (var f in faces)
                {
                    int a = Midpoint(f[0], f[1], verts, midCache);
                    int b = Midpoint(f[1], f[2], verts, midCache);
                    int c = Midpoint(f[2], f[0], verts, midCache);
                    next.Add(new[] {f[0], a, c});
                    next.Add(new[] {f[1], b, a});
                    next.Add(new[] {f[2], c, b});
                    next.Add(new[] {a, b, c});
                }
                faces = next;
            }

            var tris = new List<Vector3>();
            foreach (var f in faces)
            {
                tris.Add(verts[f[0]]);
                tris.Add(verts[f[1]]);
                tris.Add(verts[f[2]]);
            }
            return Flat("Icosphere" + subdivisions, tris);
        }

        /// <summary>Cylinder of diameter 1 and height 1, centred on the origin.</summary>
        public static Mesh Cylinder(int sides)
        {
            var tris = new List<Vector3>();
            var top = new Vector3(0, 0.5f, 0);
            var bottom = new Vector3(0, -0.5f, 0);
            for (int i = 0; i < sides; i++)
            {
                Vector3 r0 = Ring(i, sides), r1 = Ring(i + 1, sides);
                Vector3 t0 = r0 + top, t1 = r1 + top, b0 = r0 + bottom, b1 = r1 + bottom;
                tris.AddRange(new[] {top, t0, t1});         // top cap
                tris.AddRange(new[] {bottom, b1, b0});      // bottom cap
                tris.AddRange(new[] {t0, b0, b1, t0, b1, t1}); // side quad
            }
            return Flat("Cylinder" + sides, tris);
        }

        /// <summary>Cone of base diameter 1 and height 1, base centred on the origin, apex up.</summary>
        public static Mesh Cone(int sides)
        {
            var tris = new List<Vector3>();
            var apex = new Vector3(0, 1f, 0);
            for (int i = 0; i < sides; i++)
            {
                Vector3 r0 = Ring(i, sides), r1 = Ring(i + 1, sides);
                tris.AddRange(new[] {apex, r0, r1});
                tris.AddRange(new[] {Vector3.zero, r1, r0});
            }
            return Flat("Cone" + sides, tris);
        }

        static Vector3 Ring(int i, int sides)
        {
            float a = i * Mathf.PI * 2f / sides;
            return new Vector3(Mathf.Cos(a) * 0.5f, 0, Mathf.Sin(a) * 0.5f);
        }

        static int Midpoint(int i, int j, List<Vector3> verts, Dictionary<long, int> cache)
        {
            long key = i < j ? ((long)i << 32) + j : ((long)j << 32) + i;
            if (cache.TryGetValue(key, out int index)) return index;
            verts.Add(((verts[i] + verts[j]) * 0.5f).normalized * 0.5f);
            cache[key] = verts.Count - 1;
            return verts.Count - 1;
        }

        /// <summary>
        /// Builds a mesh from a triangle soup. Each triangle is wound so its normal points away from
        /// the shape's centre (all shapes here are convex), so source winding never matters.
        /// </summary>
        static Mesh Flat(string name, List<Vector3> soup)
        {
            Vector3 centre = Vector3.zero;
            foreach (var v in soup) centre += v;
            centre /= soup.Count;

            var vertices = new Vector3[soup.Count];
            var normals = new Vector3[soup.Count];
            var indices = new int[soup.Count];
            for (int i = 0; i < soup.Count; i += 3)
            {
                Vector3 a = soup[i], b = soup[i + 1], c = soup[i + 2];
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, (a + b + c) / 3f - centre) < 0f)
                {
                    (b, c) = (c, b);
                    n = -n;
                }
                n.Normalize();
                vertices[i] = a; vertices[i + 1] = b; vertices[i + 2] = c;
                normals[i] = normals[i + 1] = normals[i + 2] = n;
                indices[i] = i; indices[i + 1] = i + 1; indices[i + 2] = i + 2;
            }

            var mesh = new Mesh { name = name, vertices = vertices, normals = normals, triangles = indices };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
