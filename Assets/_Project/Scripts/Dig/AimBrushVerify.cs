using System.Text;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子调试探针：挂到场景里任意物体上，进 Play 后定期往 Console 打状态。
    ///
    /// 排查「刷不掉」时看这几个数：
    ///   刷毛面 >= 土面  -> 刷头没压到土（要继续往下压）
    ///   该处浮土=0       -> 位置对了，但那块不是浮土
    ///   浮土总数不变     -> 浮土根本没被标记（Artifact 标记失败）
    ///
    /// 正式运行时保持 enabled = false。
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
            float surface = _soil.GetHeightAt(headXZ);
            Vector2 fp = _brush.EffectiveFootprintSize;

            _sb.Clear();
            _sb.Append("[刷子探针] 启用=").Append(_brush.enabled);
            _sb.Append(" 刷头=").Append(head.ToString("F2"));
            _sb.Append(" 刷毛面=").Append(_brush.BrushBottomY.ToString("F3"));
            _sb.Append(" 土面=").Append(surface.ToString("F3"));
            _sb.Append(" 压下=").Append((surface - _brush.BrushBottomY).ToString("F3"));
            _sb.Append(" 覆盖=").Append(fp.x.ToString("F2")).Append("x").Append(fp.y.ToString("F2"));
            _sb.Append(" 该处浮土=").Append(_soil.LooseCountInArea(headXZ, fp));
            _sb.Append(" 本帧刷到=").Append(_brush.LastFrameBrushed);
            _sb.Append(" 浮土总数=").Append(_soil.LooseCount);

            Debug.Log(_sb.ToString());
        }
    }
}
