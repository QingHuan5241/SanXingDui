using UnityEngine;
using UnityEngine.UI;

namespace Archaeology.Toolbelt
{
    /// <summary>
    /// 零 GC 扇形环形块绘制组件（用于绝区零风格转盘外圈的独立扇区与已装备高亮弧）。
    /// 角度约定：0° = 右侧(3点钟)，90° = 上方(12点钟)，逆时针递增。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RadialWedgeGraphic : Graphic
    {
        [SerializeField] float innerRadius = 118f;
        [SerializeField] float outerRadius = 248f;
        [SerializeField] float startAngleDeg = -20.5f;
        [SerializeField] float endAngleDeg = 20.5f;
        [SerializeField, Range(6, 48)] int arcSegments = 20;

        public float InnerRadius
        {
            get => innerRadius;
            set { innerRadius = value; SetVerticesDirty(); }
        }

        public float OuterRadius
        {
            get => outerRadius;
            set { outerRadius = value; SetVerticesDirty(); }
        }

        public float StartAngleDeg
        {
            get => startAngleDeg;
            set { startAngleDeg = value; SetVerticesDirty(); }
        }

        public float EndAngleDeg
        {
            get => endAngleDeg;
            set { endAngleDeg = value; SetVerticesDirty(); }
        }

        public void Configure(float inner, float outer, float startDeg, float endDeg, int segments = 20)
        {
            innerRadius = inner;
            outerRadius = outer;
            startAngleDeg = startDeg;
            endAngleDeg = endDeg;
            arcSegments = Mathf.Clamp(segments, 6, 48);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (outerRadius <= innerRadius || arcSegments < 2)
                return;

            var tint = color;
            var totalRad = (endAngleDeg - startAngleDeg) * Mathf.Deg2Rad;
            var startRad = startAngleDeg * Mathf.Deg2Rad;
            var center = rectTransform.rect.center;

            for (var i = 0; i <= arcSegments; i++)
            {
                var t = (float)i / arcSegments;
                var angle = startRad + totalRad * t;
                var cos = Mathf.Cos(angle);
                var sin = Mathf.Sin(angle);

                var innerPt = center + new Vector2(cos * innerRadius, sin * innerRadius);
                var outerPt = center + new Vector2(cos * outerRadius, sin * outerRadius);

                vh.AddVert(innerPt, tint, new Vector2(t, 0f));
                vh.AddVert(outerPt, tint, new Vector2(t, 1f));
            }

            for (var i = 0; i < arcSegments; i++)
            {
                var i0 = i * 2;
                var o0 = i0 + 1;
                var i1 = i0 + 2;
                var o1 = i0 + 3;

                vh.AddTriangle(i0, o0, o1);
                vh.AddTriangle(i0, o1, i1);
            }
        }
    }
}
