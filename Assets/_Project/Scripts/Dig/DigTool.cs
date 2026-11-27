using System;
using UnityEngine;

namespace SanXingDui.Dig
{
    public enum ToolKind
    {
        Shovel,
        Trowel,
        Brush,
        Pick
    }

    /// <summary>
    /// 工具的通用参数。
    /// </summary>
    public interface IToolBehaviour
    {
        ToolKind Kind { get; }
        float Radius { get; }
        float DigStrength { get; }
        bool CanScrape { get; }
        Vector3 TipLocalOffset { get; }
    }

    /// <summary>
    /// 铲斗状态：记录「铲子握在手里」这件事本身（扳机、装土、倒土）。
    ///
    /// 注意职责划分
    ///   DigTool      —— 只管「手上有没有铲子、铲斗装了多少土」，不做切削判定
    ///   ShovelBlade  —— 只管「铲面在哪、朝哪、削多深」，真正的切削在这里
    ///
    /// 为什么不把两者合成一个
    ///   长铲和小铲共用同一套铲土逻辑（ShovelBlade），
    ///   只有「装多少、装满了要不要倒」是手上工具的属性。
    ///   拆开后换工具只换 ShovelBlade 的参数，状态部分不用动。
    /// </summary>
    public class DigTool : MonoBehaviour
    {
        [Header("工具")]
        public MonoBehaviour toolBehaviourSource;
        public ToolKind defaultKind = ToolKind.Shovel;

        [Header("铲斗容量")]
        [Tooltip("容量（立方米）。装满后必须先倒土。设为 0 表示无限容量")]
        public float capacity = 0.004f;

        [Header("倒土")]
        public KeyCode dumpKey = KeyCode.B;

        [Tooltip("倒土耗时（秒）")]
        public float dumpDuration = 0.3f;

        [Header("输入")]
        public bool triggerHeld;

        // ---------- 状态 ----------
        IToolBehaviour _tool;
        float _load;
        float _dumping;

        public float LoadRatio => capacity <= 0f ? 0f : Mathf.Clamp01(_load / capacity);
        public bool IsFull => capacity > 0f && _load >= capacity * 0.999f;
        public bool IsDumping => _dumping > 0f;
        public float LoadVolume => _load;

        public event Action<float> OnLoadChanged;
        public event Action OnBecameFull;
        public event Action OnDumped;

        IToolBehaviour Tool => toolBehaviourSource as IToolBehaviour;
        public ToolKind CurrentKind => _tool != null ? _tool.Kind : defaultKind;

        void Awake() { _tool = Tool; }

        void Update()
        {
            _tool = Tool;

            if (_dumping > 0f)
            {
                _dumping -= Time.deltaTime;
                if (_dumping <= 0f)
                {
                    _load = 0f;
                    _dumping = 0f;
                    OnLoadChanged?.Invoke(LoadRatio);
                    OnDumped?.Invoke();
                }
            }

            if (Input.GetKeyDown(dumpKey))
                TryDump();
        }

        /// <summary>由 ShovelBlade 在成功铲到土后调用。</summary>
        public void AddLoad(float volume)
        {
            if (volume <= 0f) return;

            bool wasFull = IsFull;
            _load += volume;

            if (capacity > 0f && _load > capacity) _load = capacity;

            OnLoadChanged?.Invoke(LoadRatio);

            if (!wasFull && IsFull) OnBecameFull?.Invoke();
        }

        public void TryDump()
        {
            if (_load <= 0f || IsDumping) return;
            _dumping = dumpDuration;
            OnLoadChanged?.Invoke(LoadRatio);
        }

        public void SetTrigger(bool held) => triggerHeld = held;

        public void ClearLoad()
        {
            _load = 0f;
            _dumping = 0f;
            OnLoadChanged?.Invoke(0f);
        }

        public void SetTool(MonoBehaviour behaviour)
        {
            toolBehaviourSource = behaviour;
            _tool = Tool;
        }
    }
}
