using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 把 XRI 输入桥接到 DigTool。
    ///
    /// 职责
    ///   1. 扳机 → DigTool.SetTrigger（装土状态用）
    ///   2. 倒土键 → DigTool.TryDump
    ///
    /// 铲面的位置和朝向直接取本物体（控制器）的 transform，
    /// ShovelBlade 自己读，所以这里不用转接。
    ///
    /// 本脚本是唯一知道 XRI 存在的地方；
    /// DigTool / ShovelBlade 都不引用 XRI 类型，换框架时它们不用改。
    /// </summary>
    [RequireComponent(typeof(DigTool))]
    public class XRDigInputBridge : MonoBehaviour
    {
        [Header("绑定")]
        [Tooltip("控制器上的 Interactor。留空则自动在子物体里找")]
        public XRBaseInputInteractor interactor;

        [Header("备用输入（没接 XRI 时用键鼠）")]
        public bool fallbackToMouse = true;

        [Tooltip("键鼠模式下鼠标右键 = 倒土")]
        public KeyCode fallbackDumpKey = KeyCode.Mouse1;

        DigTool _digTool;

        void Awake()
        {
            _digTool = GetComponent<DigTool>();
            if (interactor == null)
                interactor = GetComponentInChildren<XRBaseInputInteractor>();
        }

        void Update()
        {
            if (_digTool == null) return;

            _digTool.SetTrigger(ReadTrigger());

            if (fallbackToMouse && Input.GetKeyDown(fallbackDumpKey))
                _digTool.TryDump();
        }

        bool ReadTrigger()
        {
            if (interactor != null && interactor.activateInput != null)
            {
                if (interactor.activateInput.TryReadValue(out float v))
                    return v > 0.5f;
            }

            if (fallbackToMouse) return Input.GetMouseButton(0);
            return false;
        }

        public void SetTrigger(bool held)
        {
            if (_digTool != null) _digTool.SetTrigger(held);
        }
    }
}
