using System.Text;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 刷子调试探针：挂到场景里任意物体上，进 Play 后每秒往 Console 打一次状态。
    ///
    /// 排查「刷不掉」时用它确认卡在哪一步：
    ///   瞄到=False            -> 手柄没对准土面（射线没打到高度场）
    ///   瞄到=True 但命中=False -> 对准了，但那块不是浮土，或者已经刷到器物表面了
    ///   looseTotal 不变        -> 浮土根本没被标记（Artifact 没能成功标浮土）
    ///
    /// 正式运行请保持 enabled = false，用完即禁用。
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

            _sb.Clear();
            _sb.Append("[刷子探针] ");
            _sb.Append("启用=").Append(_brush.enabled);
            _sb.Append(" 瞄到=").Append(_brush.HasAimPoint);
            if (_brush.HasAimPoint) _sb.Append(" 落点=").Append(_brush.AimPoint.ToString("F2"));
            _sb.Append(" 本帧刷到=").Append(_brush.LastFrameBrushed);
            _sb.Append(" 手柄朝向=").Append(_brush.transform.forward.ToString("F2"));
            _sb.Append(" 浮土总数=").Append(_soil.LooseCount);
            if (_brush.HasAimPoint)
                _sb.Append(" 落点浮土=").Append(_soil.IsLooseAt(_brush.AimPoint));

            Debug.Log(_sb.ToString());
        }
    }
}
