using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 桌面调试：用鼠标模拟铲子，验证铲面判定。
    ///
    /// 操作
    ///   按住左键 + 移动鼠标 = 移动铲子（只有朝正面推才铲）
    ///   滚轮 = 抬起/压下铲子（控制铲多深）
    ///   右键 = 倒土
    ///
    /// 说明
    ///   本脚本只负责「把鼠标动作翻译成铲子的移动」，
    ///   铲土判定完全由 ShovelBlade 处理，与真机走同一条代码路径。
    /// </summary>
    [RequireComponent(typeof(ShovelBlade))]
    public class ShovelDesktopInput : MonoBehaviour
    {
        [Header("绑定")]
        public Camera cam;

        [Header("铲子位置")]
        [Tooltip("铲子离相机的距离（米）")]
        public float distance = 1.2f;

        [Tooltip("铲子的基础高度偏移（相对视线）")]
        public float heightOffset = -0.45f;

        [Header("操作")]
        public KeyCode pushKey = KeyCode.Mouse0;
        public KeyCode dumpKey = KeyCode.Mouse1;

        [Tooltip("滚轮每格调整的高度（米）")]
        public float wheelStep = 0.03f;

        ShovelBlade _blade;
        float _extraHeight;

        void Awake()
        {
            _blade = GetComponent<ShovelBlade>();
            if (cam == null) cam = Camera.main;
        }

        void Update()
        {
            if (cam == null || _blade == null) return;

            // 滚轮调整铲子高度，用来控制挖多深
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
                _extraHeight += wheel * wheelStep;
            _extraHeight = Mathf.Clamp(_extraHeight, -0.6f, 0.6f);

            // 铲子位置：相机视线前方 distance 处，再往下压
            Vector3 basePos = cam.transform.position
                            + cam.transform.forward * distance
                            + Vector3.down * (0.45f - heightOffset)
                            + Vector3.up * _extraHeight;

            // 铲子朝向：水平指向相机前方（保证「往前推」= 沿法线）
            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();

            transform.position = basePos;
            transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);

            if (Input.GetKeyDown(dumpKey))
            {
                var dig = GetComponent<DigTool>();
                if (dig != null) dig.TryDump();
            }
        }

        void OnDrawGizmos()
        {
            if (cam == null) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(cam.transform.position, transform.position);
        }
    }
}
