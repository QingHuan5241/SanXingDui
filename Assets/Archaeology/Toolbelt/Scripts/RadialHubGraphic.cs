using UnityEngine;
using UnityEngine.UI;

namespace Archaeology.Toolbelt
{
    /// <summary>
    /// 绝区零风格中心金属环与暗色取消核心（含四角内凹缺口、方向槽位刻度与四向黄色指示三角）。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RadialHubGraphic : Graphic
    {
        [Header("Radii")]
        [SerializeField] float outerRimRadius = 114f;
        [SerializeField] float hubOuterRadius = 104f;
        [SerializeField] float hubInnerRadius = 70f;
        [SerializeField] float coreRadius = 68f;

        [Header("Colors")]
        [SerializeField] Color outerRimColor = new Color(0.015f, 0.018f, 0.024f, 0.97f);
        [SerializeField] Color metalRingColor = new Color(0.17f, 0.19f, 0.22f, 0.96f);
        [SerializeField] Color metalHighlightColor = new Color(0.28f, 0.30f, 0.34f, 0.95f);
        [SerializeField] Color notchColor = new Color(0.02f, 0.024f, 0.032f, 0.98f);
        [SerializeField] Color coreColor = new Color(0.02f, 0.025f, 0.035f, 0.94f);
        [SerializeField] Color arrowColor = new Color(0.98f, 0.87f, 0.06f, 1f);
        [SerializeField] Color cancelHighlightColor = new Color(0.98f, 0.87f, 0.06f, 0.25f);

        bool highlightCancelCore;

        public bool HighlightCancelCore
        {
            get => highlightCancelCore;
            set
            {
                if (highlightCancelCore == value)
                    return;
                highlightCancelCore = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var c = rectTransform.rect.center;
            var a = color.a;

            // 1. 外侧深色分隔圈
            DrawRing(vh, c, outerRimRadius, hubOuterRadius - 1f, 96, WithAlpha(outerRimColor, a));

            // 2. 标志性金属灰内环（带微亮外边缘）
            DrawRing(vh, c, hubOuterRadius, hubInnerRadius, 96, WithAlpha(metalRingColor, a));
            DrawRing(vh, c, hubOuterRadius, hubOuterRadius - 3f, 96, WithAlpha(metalHighlightColor, a));
            DrawRing(vh, c, hubInnerRadius + 3f, hubInnerRadius, 96, WithAlpha(outerRimColor, a));

            // 3. 中心深色取消圆盘
            DrawDisc(vh, c, coreRadius, 72, WithAlpha(coreColor, a));
            if (highlightCancelCore)
                DrawRing(vh, c, coreRadius - 1f, coreRadius - 5f, 72, WithAlpha(arrowColor, a * 0.85f));
            else
                DrawRing(vh, c, coreRadius - 1f, coreRadius - 3f, 72, WithAlpha(cancelHighlightColor, a));

            // 4. 四个 45° 内凹圆缺口（还原参考图金属环的工业卡扣造型）
            for (var i = 0; i < 4; i++)
            {
                var rad = (45f + i * 90f) * Mathf.Deg2Rad;
                var notchCenter = c + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (hubInnerRadius + 2f);
                DrawDisc(vh, notchCenter, 13.5f, 16, WithAlpha(notchColor, a));
            }

            // 5. 左右下 3 条工业凹槽刻度线（上方留白给 - TOOLBELT - 铭文，不重叠）
            var tickInner = hubInnerRadius + 7f;
            var tickOuter = hubInnerRadius + 21f;
            int[] tickAngles = { 0, 180, 270 };
            for (var i = 0; i < tickAngles.Length; i++)
            {
                var rad = tickAngles[i] * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                DrawSegment(vh, c + dir * tickInner, c + dir * tickOuter, 4.5f, WithAlpha(notchColor, a));
            }

            // 6. 中心四向小黄三角（上、下、左、右，还原参考图中心视觉锚点）
            var arrowDist = 52f;
            var arrowLen = 9f;
            var arrowHalfW = 5.5f;
            var yellow = WithAlpha(arrowColor, a);
            for (var i = 0; i < 4; i++)
            {
                var rad = (i * 90f) * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                var perp = new Vector2(-dir.y, dir.x);
                var tip = c + dir * (arrowDist + arrowLen * 0.5f);
                var baseCenter = c + dir * (arrowDist - arrowLen * 0.5f);
                DrawTriangle(vh, tip, baseCenter + perp * arrowHalfW, baseCenter - perp * arrowHalfW, yellow);
            }
        }

        static Color WithAlpha(Color src, float mult) => new Color(src.r, src.g, src.b, src.a * mult);

        static void DrawRing(VertexHelper vh, Vector2 center, float outerR, float innerR, int segments, Color tint)
        {
            var step = (Mathf.PI * 2f) / segments;
            var baseIndex = vh.currentVertCount;
            for (var i = 0; i < segments; i++)
            {
                var angle = i * step;
                var cos = Mathf.Cos(angle);
                var sin = Mathf.Sin(angle);
                vh.AddVert(center + new Vector2(cos * outerR, sin * outerR), tint, Vector2.zero);
                vh.AddVert(center + new Vector2(cos * innerR, sin * innerR), tint, Vector2.zero);
            }
            for (var i = 0; i < segments; i++)
            {
                var next = (i + 1) % segments;
                var o0 = baseIndex + i * 2;
                var i0 = o0 + 1;
                var o1 = baseIndex + next * 2;
                var i1 = o1 + 1;
                vh.AddTriangle(o0, o1, i1);
                vh.AddTriangle(o0, i1, i0);
            }
        }

        static void DrawDisc(VertexHelper vh, Vector2 center, float radius, int segments, Color tint)
        {
            var step = (Mathf.PI * 2f) / segments;
            var centerIndex = vh.currentVertCount;
            vh.AddVert(center, tint, Vector2.zero);
            for (var i = 0; i < segments; i++)
            {
                var angle = i * step;
                vh.AddVert(center + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius), tint, Vector2.zero);
            }
            for (var i = 0; i < segments; i++)
            {
                var next = (i + 1) % segments;
                vh.AddTriangle(centerIndex, centerIndex + 1 + i, centerIndex + 1 + next);
            }
        }

        static void DrawSegment(VertexHelper vh, Vector2 start, Vector2 end, float width, Color tint)
        {
            var dir = (end - start).normalized;
            var side = new Vector2(-dir.y, dir.x) * (width * 0.5f);
            var first = vh.currentVertCount;
            vh.AddVert(start + side, tint, Vector2.zero);
            vh.AddVert(start - side, tint, Vector2.zero);
            vh.AddVert(end - side, tint, Vector2.zero);
            vh.AddVert(end + side, tint, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first, first + 2, first + 3);
        }

        static void DrawTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color tint)
        {
            var first = vh.currentVertCount;
            vh.AddVert(a, tint, Vector2.zero);
            vh.AddVert(b, tint, Vector2.zero);
            vh.AddVert(c, tint, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
        }
    }
}
