using System.Text;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子调试探针：挂到场景里任意物体，进 Play 后定期打印刷子状态。
    ///
    /// 排查「刷不掉」时看这几个数：
    ///   该处浮土=0   -> 刷头位置没有浮土标记（位置不对，或已经刷干净了）
    ///   浮土总数不变 -> 清土没生效
    ///
    /// 正式运行保持 enabled = false。
    /// </summary>
    public class AimBrushVerify : MonoBehaviour
    {
        [Tooltip("报告间隔（秒）")]
        public float interval = 1f;

        BrushTool _brush;
        SoilLayer _soil;
        float _timer;
        readonly StringBuilder _sb = new StringBuilder();

        void Start()
        {
            var right = GameObject.Find("XR Origin (XR Rig)/Camera Offset/Right Controller");
            if (right != null) _brush = right.GetComponent<BrushTool>();
            _soil = FindObjectOfType<SoilLayer>();
        }

        void Update()
        {
            if (_brush == null || _soil == null) return;

            _timer += Time.deltaTime;
            if (_timer < interval) return;
            _timer = 0f;

            Vector3 head = _brush.BrushWorldCenter;
            Vector3 headXZ = new Vector3(head.x, 0f, head.z);
            float r = _brush.EffectiveRadius;

            _sb.Clear();
            _sb.Append("[刷子探针] 启用=").Append(_brush.enabled);
            _sb.Append(" 刷头=").Append(head.ToString("F2"));
            _sb.Append(" 半径=").Append(r.ToString("F3"));
            _sb.Append(" 该处浮土=").Append(_soil.LooseCountInArea(headXZ, new Vector2(r * 2f, r * 2f)));
            _sb.Append(" 本帧清掉=").Append(_brush.LastFrameCleared);
            _sb.Append(" 浮土总数=").Append(_soil.LooseCount);

            Debug.Log(_sb.ToString());
        }
    }
}
