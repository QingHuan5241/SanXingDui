using System;
using UnityEngine;

namespace SanXingDui.Dig
{

    /// <summary>
    /// 铲子状态：记录「铲子握在手里」这件事。
    ///
    /// 注意职责划分
    ///   DigTool      —— 只管「手上有没有铲子」，不做切削判定
    ///   ShovelBlade  —— 只管「铲面在哪、朝哪、削多深」，真正的切削在这里
    ///
    /// 为什么不再有「装土 / 倒土」
    ///   早期版本做过铲斗容量：装满 4L 就必须倒土才能继续铲。
    ///   但一次切削的土量就接近满容量，实际表现为「铲一下就卡住」，
    ///   手感很差，所以容量限制先被移除（CanDigNow 恒为 true）。
    ///   移除容量后，倒土就没有任何意义了，这里把相关状态一并删掉，
    ///   只保留「扳机是否按住」这一个输入标记。
    /// </summary>
    public class DigTool : MonoBehaviour
    {
        [Header("输入")]
        [Tooltip("扳机是否按住。由 XRDigInputBridge 每帧写入")]
        public bool triggerHeld;

        public void SetTrigger(bool held) => triggerHeld = held;
    }
}
