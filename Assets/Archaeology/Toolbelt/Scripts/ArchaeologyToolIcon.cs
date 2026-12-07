using UnityEngine;
using UnityEngine.UI;

namespace Archaeology.Toolbelt
{
    /// <summary>
    /// 零 GC 程序化矢量工具图标绘制组件（支持指南针、洛阳铲，VR 中清晰无锯齿贴图拉伸）。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArchaeologyToolIcon : Graphic
    {
        [SerializeField] ArchaeologyToolType toolType = ArchaeologyToolType.Compass;
        [SerializeField] Color accentColor = new Color(0.88f, 0.31f, 0.25f, 1f);

        public ArchaeologyToolType ToolType
        {
            get => toolType;
            set
            {
                if (toolType == value)
                    return;
                toolType = value;
                SetVerticesDirty();
            }
        }

        public Color AccentColor
        {
            get => accentColor;
            set
            {
                if (accentColor == value)
                    return;
                accentColor = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = rectTransform.rect;
            var unit = Mathf.Min(rect.width, rect.height) * 0.44f;
            if (unit <= 0.01f)
                return;

            var center = rect.center;
            switch (toolType)
            {
                case ArchaeologyToolType.Compass:
                    DrawCompass(vh, center, unit);
                    break;
                case ArchaeologyToolType.LuoyangShovel:
                    DrawLuoyangShovel(vh, center, unit);
                    break;
                case ArchaeologyToolType.Trowel:
                    DrawTrowel(vh, center, unit);
                    break;
                case ArchaeologyToolType.Brush:
                    DrawBrush(vh, center, unit);
                    break;
            }
        }

        void DrawCompass(VertexHelper vh, Vector2 c, float u)
        {
            var mainTint = color;
            var northTint = new Color(accentColor.r, accentColor.g, accentColor.b, mainTint.a);
            var subtleTint = new Color(mainTint.r * 0.72f, mainTint.g * 0.72f, mainTint.b * 0.72f, mainTint.a * 0.85f);

            // 外圈罗盘环 & 内细环
            DrawRing(vh, c, u * 0.88f, u * 0.76f, 36, mainTint);
            DrawRing(vh, c, u * 0.66f, u * 0.62f, 32, subtleTint);

            // 顶部挂环
            DrawRing(vh, c + new Vector2(0f, u * 0.98f), u * 0.14f, u * 0.08f, 16, mainTint);

            // 东西南北四向刻度
            DrawSegment(vh, c + new Vector2(0f, u * 0.75f), c + new Vector2(0f, u * 0.56f), u * 0.065f, northTint);
            DrawSegment(vh, c + new Vector2(0f, -u * 0.75f), c + new Vector2(0f, -u * 0.58f), u * 0.055f, subtleTint);
            DrawSegment(vh, c + new Vector2(u * 0.75f, 0f), c + new Vector2(u * 0.58f, 0f), u * 0.055f, subtleTint);
            DrawSegment(vh, c + new Vector2(-u * 0.75f, 0f), c + new Vector2(-u * 0.58f, 0f), u * 0.055f, subtleTint);

            // 倾斜磁针（右上指北红针 + 左下指南淡金/银针）
            var dir = new Vector2(0.55f, 0.835f).normalized;
            var perp = new Vector2(-dir.y, dir.x);
            var tipNorth = c + dir * (u * 0.58f);
            var tipSouth = c - dir * (u * 0.54f);
            var sideA = c + perp * (u * 0.14f);
            var sideB = c - perp * (u * 0.14f);

            DrawTriangle(vh, tipNorth, sideA, sideB, northTint);
            DrawTriangle(vh, tipSouth, sideB, sideA, mainTint);

            // 中心轴帽
            DrawDisc(vh, c, u * 0.095f, 16, mainTint);
        }

        void DrawLuoyangShovel(VertexHelper vh, Vector2 c, float u)
        {
            var mainTint = color;
            var shaftTint = new Color(mainTint.r * 0.86f, mainTint.g * 0.82f, mainTint.b * 0.72f, mainTint.a);
            var cavityTint = new Color(mainTint.r * 0.45f, mainTint.g * 0.52f, mainTint.b * 0.5f, mainTint.a * 0.9f);
            var collarTint = new Color(accentColor.r, accentColor.g, accentColor.b, mainTint.a);

            // 45° 斜置洛阳铲：右上方为细长木柄，左下方为标志性半圆筒形凹槽铲头
            var axis = new Vector2(0.62f, 0.785f).normalized; // 从铲尖指向手柄顶
            var perp = new Vector2(-axis.y, axis.x);

            Vector2 Pt(float along, float across) => c + axis * (along * u) + perp * (across * u);

            // 长柄（顶部带小横节）
            DrawSegment(vh, Pt(0.88f, 0f), Pt(-0.08f, 0f), u * 0.09f, shaftTint);
            DrawSegment(vh, Pt(0.88f, -0.14f), Pt(0.88f, 0.14f), u * 0.07f, shaftTint);

            // 金属接箍（套管环）
            DrawSegment(vh, Pt(0.02f, 0f), Pt(-0.16f, 0f), u * 0.17f, collarTint);

            // 洛阳铲半圆筒形主体（瓦状弧形铲身 + 底部弧刃）
            var bladeTopL = Pt(-0.14f, -0.17f);
            var bladeTopR = Pt(-0.14f, 0.17f);
            var bladeMidL = Pt(-0.70f, -0.20f);
            var bladeMidR = Pt(-0.70f, 0.20f);
            var bladeTipL = Pt(-0.84f, -0.12f);
            var bladeTipC = Pt(-0.90f, 0.0f);
            var bladeTipR = Pt(-0.84f, 0.12f);

            // 铲身主体
            DrawQuad(vh, bladeTopL, bladeTopR, bladeMidR, bladeMidL, mainTint);
            // 底部半圆弧形铲刃
            DrawQuad(vh, bladeMidL, bladeMidR, bladeTipR, bladeTipL, mainTint);
            DrawTriangle(vh, bladeTipL, bladeTipR, bladeTipC, mainTint);

            // 中央半圆筒凹槽阴影（突出“半圆筒取土”辨识度）
            var innerTopL = Pt(-0.20f, -0.09f);
            var innerTopR = Pt(-0.20f, 0.09f);
            var innerBotL = Pt(-0.74f, -0.10f);
            var innerBotR = Pt(-0.74f, 0.10f);
            var innerTip = Pt(-0.81f, 0.0f);
            DrawQuad(vh, innerTopL, innerTopR, innerBotR, innerBotL, cavityTint);
            DrawTriangle(vh, innerBotL, innerBotR, innerTip, cavityTint);
        }

        void DrawTrowel(VertexHelper vh, Vector2 c, float u)
        {
            var mainTint = color;
            var handleTint = new Color(accentColor.r, accentColor.g, accentColor.b, mainTint.a);
            var ridgeTint = new Color(mainTint.r * 0.62f, mainTint.g * 0.65f, mainTint.b * 0.68f, mainTint.a * 0.92f);

            // 45° 斜置考古尖头手铲：右上方木柄 + 弯折金属颈 + 左下方尖三角形宽铲面
            var axis = new Vector2(0.68f, 0.73f).normalized;
            var perp = new Vector2(-axis.y, axis.x);

            Vector2 Pt(float along, float across) => c + axis * (along * u) + perp * (across * u);

            // 粗木柄（带圆润末端）
            DrawSegment(vh, Pt(0.84f, 0.06f), Pt(0.32f, 0.06f), u * 0.18f, handleTint);
            DrawDisc(vh, Pt(0.84f, 0.06f), u * 0.095f, 12, handleTint);

            // 金属套环 + 曲颈连接杆
            DrawSegment(vh, Pt(0.34f, 0.06f), Pt(0.24f, 0.06f), u * 0.21f, mainTint);
            DrawSegment(vh, Pt(0.26f, 0.06f), Pt(0.08f, -0.03f), u * 0.085f, mainTint);

            // 标志性考古尖头三角形铲面（宽肩收尖）
            var shoulderL = Pt(0.08f, -0.34f);
            var shoulderR = Pt(0.08f, 0.28f);
            var midL = Pt(-0.32f, -0.30f);
            var midR = Pt(-0.32f, 0.24f);
            var tip = Pt(-0.88f, -0.03f);

            DrawQuad(vh, shoulderL, shoulderR, midR, midL, mainTint);
            DrawTriangle(vh, midL, midR, tip, mainTint);

            // 铲面中央脊线（增强立体金属质感）
            DrawSegment(vh, Pt(0.04f, -0.03f), Pt(-0.72f, -0.03f), u * 0.045f, ridgeTint);
        }

        void DrawBrush(VertexHelper vh, Vector2 c, float u)
        {
            var mainTint = color;
            var ferruleTint = new Color(accentColor.r, accentColor.g, accentColor.b, mainTint.a);
            var handleTint = new Color(mainTint.r * 0.85f, mainTint.g * 0.82f, mainTint.b * 0.76f, mainTint.a);
            var grooveTint = new Color(mainTint.r * 0.28f, mainTint.g * 0.30f, mainTint.b * 0.34f, mainTint.a * 0.92f);

            // 45° 斜置考古清理刷：右上方扁平木柄 + 金属束毛箍 + 左下方微张宽毛刷头
            var axis = new Vector2(0.66f, 0.75f).normalized;
            var perp = new Vector2(-axis.y, axis.x);

            Vector2 Pt(float along, float across) => c + axis * (along * u) + perp * (across * u);

            // 锥形刷柄（由尾端向束箍略宽）
            DrawQuad(vh, Pt(0.86f, -0.08f), Pt(0.86f, 0.08f), Pt(0.14f, 0.17f), Pt(0.14f, -0.17f), handleTint);
            DrawDisc(vh, Pt(0.86f, 0f), u * 0.085f, 12, handleTint);

            // 金属束箍（亮色区分）
            DrawQuad(vh, Pt(0.16f, -0.22f), Pt(0.16f, 0.22f), Pt(-0.04f, 0.24f), Pt(-0.04f, -0.24f), ferruleTint);

            // 宽毛刷头部（略向外散开）
            DrawQuad(vh, Pt(-0.05f, -0.24f), Pt(-0.05f, 0.24f), Pt(-0.76f, 0.32f), Pt(-0.76f, -0.32f), mainTint);

            // 刷毛纹理分缝（清晰表达软毛质感）
            DrawSegment(vh, Pt(-0.14f, -0.13f), Pt(-0.75f, -0.18f), u * 0.04f, grooveTint);
            DrawSegment(vh, Pt(-0.14f, 0.0f), Pt(-0.75f, 0.0f), u * 0.04f, grooveTint);
            DrawSegment(vh, Pt(-0.14f, 0.13f), Pt(-0.75f, 0.18f), u * 0.04f, grooveTint);
        }

        static void DrawSegment(VertexHelper vh, Vector2 start, Vector2 end, float width, Color tint)
        {
            var delta = end - start;
            if (delta.sqrMagnitude < 0.00001f)
                return;

            var dir = delta.normalized;
            var side = new Vector2(-dir.y, dir.x) * (width * 0.5f);
            DrawQuad(vh, start + side, start - side, end - side, end + side, tint);
        }

        static void DrawRing(VertexHelper vh, Vector2 center, float outerRadius, float innerRadius, int segments, Color tint)
        {
            var step = (Mathf.PI * 2f) / segments;
            var baseIndex = vh.currentVertCount;

            for (var i = 0; i < segments; i++)
            {
                var angle = i * step;
                var cos = Mathf.Cos(angle);
                var sin = Mathf.Sin(angle);
                vh.AddVert(center + new Vector2(cos * outerRadius, sin * outerRadius), tint, Vector2.zero);
                vh.AddVert(center + new Vector2(cos * innerRadius, sin * innerRadius), tint, Vector2.zero);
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

        static void DrawTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color tint)
        {
            var first = vh.currentVertCount;
            vh.AddVert(a, tint, Vector2.zero);
            vh.AddVert(b, tint, Vector2.zero);
            vh.AddVert(c, tint, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
        }

        static void DrawQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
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
