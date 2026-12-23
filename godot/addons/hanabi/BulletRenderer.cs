using System;
using System.Collections.Generic;
using Godot;
using Hanabi;

namespace HanabiGodot
{
    // Draws all bullets with one MultiMesh for each type.
    internal sealed class BulletRenderer
    {
        private const int FloatsPerBullet = 8; // a 2D transform, as MultiMesh wants it

        private sealed class Batch
        {
            public MultiMesh Mesh;
            public Texture2D Texture;
            public float[] Buffer = new float[64 * FloatsPerBullet];
            public int Count;
            public float Height;
            public bool FacesDirection;
        }

        private readonly HanabiField field;
        private readonly SortedDictionary<int, Batch> batches = new SortedDictionary<int, Batch>(); // by type
        private Texture2D disc;

        public BulletRenderer(HanabiField field)
        {
            this.field = field;
        }

        // Fills in the meshes. The field keeps drawing them, so it only needs to draw again when there is a new type.
        public void Update(IReadOnlyList<Bullet> bullets)
        {
            foreach (var batch in batches.Values) batch.Count = 0;
            for (var i = 0; i < bullets.Count; i++)
            {
                var b = bullets[i];
                if (!b.IsAlive) continue;
                if (!batches.TryGetValue(b.Type, out var batch))
                {
                    batches[b.Type] = batch = CreateBatch(b.Type);
                    field.QueueRedraw();
                }
                Add(batch, b);
            }
            foreach (var batch in batches.Values)
            {
                var capacity = batch.Buffer.Length / FloatsPerBullet;
                if (batch.Mesh.InstanceCount != capacity) batch.Mesh.InstanceCount = capacity;
                if (batch.Count > 0) RenderingServer.MultimeshSetBuffer(batch.Mesh.GetRid(), batch.Buffer);
                batch.Mesh.VisibleInstanceCount = batch.Count;
            }
        }

        public void Draw()
        {
            foreach (var batch in batches.Values) field.DrawMultimesh(batch.Mesh, batch.Texture);
        }

        private static void Add(Batch batch, Bullet b)
        {
            var i = batch.Count++ * FloatsPerBullet;
            if (i == batch.Buffer.Length) Array.Resize(ref batch.Buffer, i * 2);
            var isLaser = b.Length > 0;
            var angle = batch.FacesDirection || isLaser ? Mathf.DegToRad((float)(b.Direction % 360)) : 0;
            var sin = Mathf.Sin(angle);
            var cos = Mathf.Cos(angle);
            var width = (float)b.Size;
            var height = isLaser ? (float)b.Length / batch.Height : width;
            // A laser starts at its position. Other bullets are around theirs.
            var forward = isLaser ? (float)b.Length / 2 : 0;
            var buffer = batch.Buffer;
            buffer[i] = cos * width;
            buffer[i + 1] = -sin * height;
            buffer[i + 3] = (float)b.X + sin * forward;
            buffer[i + 4] = sin * width;
            buffer[i + 5] = cos * height;
            buffer[i + 7] = (float)b.Y - cos * forward;
        }

        private Batch CreateBatch(int type)
        {
            var known = field.FindType(type);
            var scale = known?.Scale ?? 1;
            var texture = known?.Texture;
            var color = known?.Color ?? Colors.White;
            var region = new Rect2(0, 0, 1, 1); // the part of the texture to draw
            Vector2 size;
            if (texture == null)
            {
                texture = disc ??= CreateDisc();
                size = new Vector2(14, 14) * scale;
                // Easy to tell from the colours of the types before it.
                if (color == Colors.White) color = Color.FromHsv(Mathf.PosMod(type * 0.381966f, 1), 0.75f, 1);
            }
            else
            {
                size = texture.GetSize() * scale;
                if (texture is AtlasTexture atlas && atlas.Atlas != null)
                {
                    texture = atlas.Atlas;
                    var whole = texture.GetSize();
                    region = new Rect2(atlas.Region.Position / whole, atlas.Region.Size / whole);
                    size = atlas.Region.Size * scale;
                }
            }
            return new Batch
            {
                Texture = texture,
                Height = Mathf.Max(size.Y, 0.001f),
                FacesDirection = known?.FacesDirection ?? false,
                Mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform2D, Mesh = CreateQuad(size, region, color) },
            };
        }

        private static ArrayMesh CreateQuad(Vector2 size, Rect2 region, Color color)
        {
            var half = size / 2;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = new[] { -half, new Vector2(half.X, -half.Y), half, new Vector2(-half.X, half.Y) };
            arrays[(int)Mesh.ArrayType.TexUV] = new[]
            {
                region.Position, new Vector2(region.End.X, region.Position.Y), region.End, new Vector2(region.Position.X, region.End.Y),
            };
            arrays[(int)Mesh.ArrayType.Color] = new[] { color, color, color, color };
            arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: Mesh.ArrayFormat.FlagUse2DVertices);
            return mesh;
        }

        private static ImageTexture CreateDisc()
        {
            const int size = 64;
            var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var distance = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).Length();
                    image.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp((size / 2f - distance) / 4, 0, 1)));
                }
            }
            return ImageTexture.CreateFromImage(image);
        }
    }
}
