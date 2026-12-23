using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Hanabi.Unity
{
    // Draws all bullets as one mesh, with one material for each texture.
    internal sealed class BulletMesh : IDisposable
    {
        private const int DiscSize = 32; // pixels

        private struct Look
        {
            public Vector2[] Vertices; // in units of the scene, pointing up
            public Vector2[] Uv;
            public ushort[] Triangles;
            public Color32 Color;
            public float Bottom, Height;
            public bool FacesDirection;
            public int Submesh;
        }

        private readonly List<Look> looks = new List<Look>();
        private readonly Dictionary<int, Look> discs = new Dictionary<int, Look>(); // types that the game didn't describe
        private readonly List<Material> materials = new List<Material>();
        private readonly List<List<int>> triangles = new List<List<int>>(); // for each material
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<Color32> colors = new List<Color32>();
        private readonly Texture2D discTexture;
        private readonly int discSubmesh;
        private readonly float pixelsPerUnit;

        public readonly Mesh Mesh;

        public BulletMesh(HanabiBulletTypes types, Material material, float pixelsPerUnit)
        {
            this.pixelsPerUnit = pixelsPerUnit;
            Mesh = new Mesh { name = "Hanabi bullets", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            Mesh.MarkDynamic();
            discTexture = CreateDisc();
            var submeshes = new Dictionary<Texture, int>();

            int SubmeshOf(Texture texture)
            {
                if (submeshes.TryGetValue(texture, out var index)) return index;
                var m = material != null ? new Material(material) : new Material(Shader.Find("Sprites/Default"));
                m.hideFlags = HideFlags.DontSave;
                m.mainTexture = texture;
                materials.Add(m);
                triangles.Add(new List<int>());
                return submeshes[texture] = materials.Count - 1;
            }

            discSubmesh = SubmeshOf(discTexture);
            for (var type = 1; types != null && type <= types.types.Count; type++)
            {
                var t = types.types[type - 1];
                if (t.sprite == null)
                {
                    var disc = Disc(type, t.scale);
                    if (t.color != Color.white) disc.Color = ToVertexColor(t.color);
                    looks.Add(disc);
                    continue;
                }
                looks.Add(new Look
                {
                    Vertices = Array.ConvertAll(t.sprite.vertices, v => v * t.scale),
                    Uv = t.sprite.uv,
                    Triangles = t.sprite.triangles,
                    Color = ToVertexColor(t.color),
                    Bottom = t.sprite.bounds.min.y * t.scale,
                    Height = t.sprite.bounds.size.y * t.scale,
                    FacesDirection = t.facesDirection,
                    Submesh = SubmeshOf(t.sprite.texture),
                });
            }
            Materials = materials.ToArray();
        }

        public Material[] Materials { get; }
        public Bounds Bounds { private get; set; }

        public void Draw(IReadOnlyList<Bullet> bullets, Vector2 fieldSize)
        {
            vertices.Clear();
            uv.Clear();
            colors.Clear();
            foreach (var t in triangles) t.Clear();

            for (var n = 0; n < bullets.Count; n++)
            {
                var b = bullets[n];
                if (!b.IsAlive) continue;
                var look = Find(b.Type);
                var x = ((float)b.X - fieldSize.x / 2) / pixelsPerUnit;
                var y = (fieldSize.y / 2 - (float)b.Y) / pixelsPerUnit;
                var isLaser = b.Length > 0;
                var angle = look.FacesDirection || isLaser ? (float)(b.Direction % 360) * Mathf.Deg2Rad : 0;
                var sin = Mathf.Sin(angle);
                var cos = Mathf.Cos(angle);
                var size = (float)b.Size;
                var stretch = isLaser && look.Height > 0 ? (float)b.Length / pixelsPerUnit / look.Height : 0;

                var first = vertices.Count;
                for (var i = 0; i < look.Vertices.Length; i++)
                {
                    var side = look.Vertices[i].x * size;
                    // A laser starts at its position. Other bullets are around theirs.
                    var forward = isLaser ? (look.Vertices[i].y - look.Bottom) * stretch : look.Vertices[i].y * size;
                    vertices.Add(new Vector3(x + side * cos + forward * sin, y - side * sin + forward * cos));
                    uv.Add(look.Uv[i]);
                    colors.Add(look.Color);
                }
                var indices = triangles[look.Submesh];
                foreach (var t in look.Triangles) indices.Add(first + t);
            }

            Mesh.Clear();
            Mesh.SetVertices(vertices);
            Mesh.SetUVs(0, uv);
            Mesh.SetColors(colors);
            Mesh.subMeshCount = triangles.Count;
            for (var i = 0; i < triangles.Count; i++) Mesh.SetTriangles(triangles[i], i, false);
            Mesh.bounds = Bounds;
        }

        public void Dispose()
        {
            Object.Destroy(Mesh);
            Object.Destroy(discTexture);
            foreach (var m in materials) Object.Destroy(m);
        }

        private Look Find(int type)
        {
            if (type >= 1 && type <= looks.Count) return looks[type - 1];
            if (!discs.TryGetValue(type, out var disc)) discs[type] = disc = Disc(type, 1);
            return disc;
        }

        // A disc with a radius of 7 pixels of the field, in a colour that is easy to tell from the ones of the types before it.
        private Look Disc(int type, float scale)
        {
            var r = 7 / pixelsPerUnit * scale;
            return new Look
            {
                Vertices = new[] { new Vector2(-r, -r), new Vector2(-r, r), new Vector2(r, r), new Vector2(r, -r) },
                Uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) },
                Triangles = new ushort[] { 0, 1, 2, 0, 2, 3 },
                Color = ToVertexColor(Color.HSVToRGB(Mathf.Repeat(type * 0.381966f, 1), 0.75f, 1)),
                Bottom = -r,
                Height = 2 * r,
                Submesh = discSubmesh,
            };
        }

        private static Texture2D CreateDisc()
        {
            var texture = new Texture2D(DiscSize, DiscSize, TextureFormat.RGBA32, false) { name = "Hanabi disc", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[DiscSize * DiscSize];
            for (var i = 0; i < pixels.Length; i++)
            {
                var x = i % DiscSize + 0.5f - DiscSize / 2f;
                var y = i / DiscSize + 0.5f - DiscSize / 2f;
                var alpha = Mathf.Clamp01(DiscSize / 2f - Mathf.Sqrt(x * x + y * y));
                pixels[i] = new Color(1, 1, 1, alpha);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        // Unity converts the colours of sprites by itself, but not the ones of meshes.
        private static Color32 ToVertexColor(Color color) => QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
    }
}
