using UnityEngine;
using UnityEngine.UI;

namespace Archaeology.UI
{
    public enum DiggingGlyphKind
    {
        Shovel,
        Trowel,
        Brush,
        BambooPick,
        Backpack
    }

    public sealed class DiggingToolGlyph : Graphic
    {
        public DiggingGlyphKind glyphKind;

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            var rect = rectTransform.rect;
            var unit = Mathf.Min(rect.width, rect.height) * 0.43f;
            var center = rect.center;
            var tint = color;

            Vector2 P(float x, float y) => center + new Vector2(x * unit, y * unit);

            switch (glyphKind)
            {
                case DiggingGlyphKind.Shovel:
                    DrawLine(vertexHelper, P(-0.17f, 0.43f), P(0.16f, 0.43f), unit * 0.12f, tint);
                    DrawLine(vertexHelper, P(0f, 0.38f), P(0.03f, -0.36f), unit * 0.09f, tint);
                    DrawPolygon(vertexHelper, tint, P(-0.18f, -0.3f), P(0.22f, -0.3f), P(0.12f, -0.68f), P(-0.09f, -0.68f));
                    break;
                case DiggingGlyphKind.Trowel:
                    DrawLine(vertexHelper, P(-0.34f, 0.34f), P(0.02f, 0.29f), unit * 0.13f, tint);
                    DrawLine(vertexHelper, P(0.01f, 0.29f), P(0.25f, -0.06f), unit * 0.09f, tint);
                    DrawPolygon(vertexHelper, tint, P(0.19f, -0.04f), P(0.46f, -0.25f), P(0.34f, -0.62f), P(0.12f, -0.39f));
                    break;
                case DiggingGlyphKind.Brush:
                    DrawLine(vertexHelper, P(-0.43f, 0.24f), P(0.31f, 0.08f), unit * 0.15f, tint);
                    DrawLine(vertexHelper, P(0.29f, 0.08f), P(0.4f, 0.06f), unit * 0.2f, tint);
                    DrawLine(vertexHelper, P(0.32f, -0.01f), P(0.4f, -0.36f), unit * 0.055f, tint);
                    DrawLine(vertexHelper, P(0.4f, -0.01f), P(0.48f, -0.33f), unit * 0.055f, tint);
                    DrawLine(vertexHelper, P(0.48f, 0f), P(0.55f, -0.29f), unit * 0.055f, tint);
                    break;
                case DiggingGlyphKind.BambooPick:
                    DrawLine(vertexHelper, P(-0.3f, 0.45f), P(0.18f, -0.37f), unit * 0.12f, tint);
                    DrawLine(vertexHelper, P(-0.4f, 0.34f), P(-0.21f, 0.48f), unit * 0.13f, tint);
                    DrawLine(vertexHelper, P(-0.12f, 0.1f), P(-0.03f, 0.04f), unit * 0.07f, new Color(0.82f, 0.72f, 0.5f, tint.a));
                    DrawPolygon(vertexHelper, tint, P(0.1f, -0.27f), P(0.28f, -0.43f), P(0.18f, -0.72f), P(0.1f, -0.49f));
                    break;
                case DiggingGlyphKind.Backpack:
                    DrawPolygon(vertexHelper, tint, P(-0.34f, 0.28f), P(-0.22f, 0.42f), P(0.22f, 0.42f), P(0.34f, 0.28f), P(0.38f, -0.42f), P(-0.38f, -0.42f));
                    DrawLine(vertexHelper, P(-0.2f, 0.32f), P(-0.2f, -0.26f), unit * 0.06f, new Color(0.1f, 0.14f, 0.13f, tint.a));
                    DrawLine(vertexHelper, P(0.2f, 0.32f), P(0.2f, -0.26f), unit * 0.06f, new Color(0.1f, 0.14f, 0.13f, tint.a));
                    DrawLine(vertexHelper, P(-0.16f, -0.1f), P(0.16f, -0.1f), unit * 0.07f, new Color(0.1f, 0.14f, 0.13f, tint.a));
                    break;
            }
        }

        void DrawLine(VertexHelper vh, Vector2 start, Vector2 end, float width, Color tint)
        {
            var direction = (end - start).normalized;
            var side = new Vector2(-direction.y, direction.x) * (width * 0.5f);
            DrawQuad(vh, start + side, start - side, end - side, end + side, tint);
        }

        void DrawPolygon(VertexHelper vh, Color tint, params Vector2[] points)
        {
            var first = vh.currentVertCount;
            var center = Vector2.zero;
            foreach (var point in points)
                center += point;
            center /= points.Length;

            vh.AddVert(center, tint, Vector2.zero);
            foreach (var point in points)
                vh.AddVert(point, tint, Vector2.zero);

            for (var i = 0; i < points.Length; i++)
                vh.AddTriangle(first, first + 1 + i, first + 1 + ((i + 1) % points.Length));
        }

        void DrawQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
        {
            var first = vh.currentVertCount;
            vh.AddVert(a, tint, Vector2.zero);
            vh.AddVert(b, tint, Vector2.zero);
            vh.AddVert(c, tint, Vector2.zero);
            vh.AddVert(d, tint, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
