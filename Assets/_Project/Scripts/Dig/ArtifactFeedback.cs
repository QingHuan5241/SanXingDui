using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 文物发现反馈：高亮 + 提示文字 + 震动 + 音效。
    ///
    /// 为什么需要它
    ///   文物保护会把土层钳在浮土表面，玩家推铲子会「推不动」。
    ///   如果没有任何提示，玩家只会以为卡住了，而不是「挖到东西了」。
    ///   所以必须在碰到文物的瞬间给一个明确反馈。
    ///
    /// 订阅 ShovelBlade.OnTouchedArtifact，不改动任何切削逻辑。
    /// </summary>
    public class ArtifactFeedback : MonoBehaviour
    {
        [Header("绑定")]
        public ShovelBlade blade;

        [Tooltip("震动用。一般就是本物体或右手上的 HapticImpulsePlayer")]
        public HapticImpulsePlayer haptic;

        [Header("提示面板")]
        [Tooltip("留空则运行时自动创建一块屏幕文字")]
        public Canvas canvas;
        public Text tipText;
        public Image tipBackground;

        [Tooltip("提示停留时间（秒）")]
        public float tipDuration = 2.6f;

        [Tooltip("副标题字号。主标题固定 76，副标题用这个值缩小一档")]
        public int subtitleFontSize = 26;

        [Header("文字")]
        public string tipFormat = "发现文物：{0}";
        public string tipSubtitle = "此处土层已受保护，请改用小工具清理";

        [Tooltip("浮土清理完成时的提示")]
        public string clearedTipFormat = "已清理：{0}";
        public string clearedTipSubtitle = "浮土已清除，可以继续清理文物表面";

        [Header("高亮")]
        [Tooltip("碰到文物时把它提亮一点，方便玩家看到")]
        public float highlightBoost = 1.6f;

        [Header("震动")]
        [Range(0f, 1f)] public float hapticAmplitude = 0.45f;
        public float hapticDuration = 0.16f;

        [Tooltip("两次震动的最小间隔（秒），避免连续接触时手一直麻")]
        public float hapticCooldown = 0.35f;

        [Header("音效")]
        public AudioSource audioSource;
        public AudioClip discoverClip;

        // ---------- 运行时 ----------
        float _lastHapticTime = -10f;
        float _tipUntil;
        GameObject _tipRoot;
        readonly List<RendererState> _highlighted = new List<RendererState>();

        struct RendererState
        {
            public Renderer renderer;
            public Material original;
            public Material instance;
            public float until;
        }

        void Reset()
        {
            blade = GetComponent<ShovelBlade>();
            haptic = GetComponent<HapticImpulsePlayer>();
        }

        void Awake()
        {
            if (blade == null) blade = GetComponent<ShovelBlade>();
            if (haptic == null) haptic = GetComponent<HapticImpulsePlayer>();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            if (tipText == null) BuildTipUI();
        }

        void OnEnable()
        {
            // 只做初始化，不订阅事件。
            // 原因：右手控制器在没接真机时会被 XR Toolkit 设为 inactive，
            // OnDisable 会取消订阅，事件就永远没人接。
            // 改为由 ShovelBlade 在碰到文物时调用静态 Dispatch()，
            // 在调用当下才去找实例，跟组件是否 active 无关。
            if (blade == null) blade = GetComponentInParent<ShovelBlade>();
            if (blade == null) blade = FindObjectOfType<ShovelBlade>();
            if (haptic == null) haptic = GetComponentInParent<HapticImpulsePlayer>();
            if (tipText == null) BuildTipUI();
        }

        /// <summary>
        /// 静态派发入口。ShovelBlade 碰到文物时调这里，
        /// 不依赖任何事件订阅，也不要求本组件当前处于 active。
        /// </summary>
        public static void Dispatch(Artifact artifact, Vector3 point)
        {
            if (artifact == null) return;

            var all = Resources.FindObjectsOfTypeAll<ArtifactFeedback>();
            for (int i = 0; i < all.Length; i++)
            {
                var fb = all[i];
                if (fb == null) continue;
                if (fb.gameObject.scene.name == null) continue;   // 排除预制体资产
                fb.HandleTouched(artifact, point);
            }
        }

        /// <summary>
        /// 浮土被刷干净时的提示。由 BrushTool 调用。
        /// 用不同文案区分「刚发现」和「已清理干净」两种状态。
        /// </summary>
        public static void ShowClearedTip(Artifact artifact)
        {
            if (artifact == null) return;

            var all = Resources.FindObjectsOfTypeAll<ArtifactFeedback>();
            for (int i = 0; i < all.Length; i++)
            {
                var fb = all[i];
                if (fb == null) continue;
                if (fb.gameObject.scene.name == null) continue;
                fb.HandleCleared(artifact);
            }
        }

        void HandleCleared(Artifact artifact)
        {
            ShowTipText(clearedTipFormat, clearedTipSubtitle, artifact.displayName);
            DoHaptic();
            PlayDiscoverSound(artifact.transform.position);
        }

        void Update()
        {
            // 整个提示面板到时隐藏
            if (_tipRoot != null && _tipRoot.activeSelf && Time.time > _tipUntil)
                _tipRoot.SetActive(false);

            // 高亮到时还原
            for (int i = _highlighted.Count - 1; i >= 0; i--)
            {
                var h = _highlighted[i];
                if (h.renderer == null) { _highlighted.RemoveAt(i); continue; }
                if (Time.time < h.until) continue;

                if (h.instance != null)
                {
                    if (h.original != null) h.renderer.sharedMaterial = h.original;
                    Destroy(h.instance);
                }
                _highlighted.RemoveAt(i);
            }
        }

        void HandleTouched(Artifact artifact, Vector3 point)
        {
            if (artifact == null) return;

            ShowTip(artifact.displayName);
            DoHaptic();
            PlayDiscoverSound(point);
            Highlight(artifact);
        }

        // ---------- 提示 ----------
        void ShowTip(string artifactName)
        {
            ShowTipText(tipFormat, tipSubtitle, artifactName);
        }

        /// <summary>统一的提示展示入口，发现和清理完成共用。</summary>
        void ShowTipText(string format, string subtitle, string artifactName)
        {
            if (tipText == null) return;

            // 主标题用大字号，副标题用 <size> 缩小一档
            tipText.text = string.Format(format, artifactName) +
                           "\n<size=" + subtitleFontSize + ">" + subtitle + "</size>";

            // 面板根就是 TipBackground 所在的物体（不是 canvas）
            if (_tipRoot == null && tipBackground != null) _tipRoot = tipBackground.gameObject;
            if (_tipRoot != null) _tipRoot.SetActive(true);
            else tipText.gameObject.SetActive(true);

            _tipUntil = Time.time + tipDuration;
        }

        // ---------- 震动 ----------
        void DoHaptic()
        {
            if (haptic == null) return;
            if (Time.time - _lastHapticTime < hapticCooldown) return;

            _lastHapticTime = Time.time;
            haptic.SendHapticImpulse(hapticAmplitude, hapticDuration);
        }

        // ---------- 音效 ----------
        void PlayDiscoverSound(Vector3 point)
        {
            if (audioSource == null || discoverClip == null) return;
            audioSource.transform.position = point;
            audioSource.PlayOneShot(discoverClip, 0.8f);
        }

        // ---------- 高亮 ----------
        void Highlight(Artifact artifact)
        {
            if (highlightBoost <= 1.001f) return;

            foreach (var r in artifact.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;

                // 已经在高亮了就别叠
                bool already = false;
                for (int i = 0; i < _highlighted.Count; i++)
                    if (_highlighted[i].renderer == r) { already = true; break; }

                Material inst;
                Material orig = r.sharedMaterial;

                if (already)
                {
                    // 刷新时间即可
                    for (int i = 0; i < _highlighted.Count; i++)
                    {
                        if (_highlighted[i].renderer != r) continue;
                        var h = _highlighted[i];
                        h.until = Time.time + tipDuration;
                        _highlighted[i] = h;
                    }
                    continue;
                }

                if (orig == null) continue;

                inst = new Material(orig);
                Color c = inst.color;
                inst.color = new Color(
                    Mathf.Min(1f, c.r * highlightBoost),
                    Mathf.Min(1f, c.g * highlightBoost),
                    Mathf.Min(1f, c.b * highlightBoost),
                    c.a);

                r.sharedMaterial = inst;

                _highlighted.Add(new RendererState
                {
                    renderer = r,
                    original = orig,
                    instance = inst,
                    until = Time.time + tipDuration
                });
            }
        }

        // ---------- 自动建 UI ----------
        void BuildTipUI()
        {
            if (canvas == null)
            {
                var cgo = new GameObject("DigTipCanvas");

                // 挂在相机上，文字才会固定在视野前方。
                // 挂在控制器上会跟着手晃，玩家根本看不清。
                Transform parent = Camera.main != null ? Camera.main.transform : transform;
                cgo.transform.SetParent(parent, false);

                canvas = cgo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 100;

                var scaler = cgo.AddComponent<CanvasScaler>();
                scaler.dynamicPixelsPerUnit = 30f;

                // 整体放在视野下方，不挡视线中心。
                // 0.0006 的缩放让 1 像素约等于 0.6mm，大字号在 0.7m 处正好占视场一角。
                // 放到视野左前方，不挡视线中心（像游戏里的任务栏）
                canvas.transform.localPosition = new Vector3(-0.25f, -0.06f, 0.72f);
                canvas.transform.localRotation = Quaternion.identity;
                canvas.transform.localScale = Vector3.one * 0.0010f;
            }

            if (tipText != null) return;

            // ---- 背景板 ----
            var bgGo = new GameObject("TipBackground");
            bgGo.transform.SetParent(canvas.transform, false);

            tipBackground = bgGo.AddComponent<Image>();
            tipBackground.color = new Color(0.06f, 0.05f, 0.04f, 0.78f);
            tipBackground.raycastTarget = false;

            var bgRt = tipBackground.rectTransform;
            bgRt.sizeDelta = new Vector2(500f, 150f);
            bgRt.anchoredPosition = Vector2.zero;

            // ---- 左边一条强调色 ----
            var barGo = new GameObject("TipAccent");
            barGo.transform.SetParent(bgGo.transform, false);
            var bar = barGo.AddComponent<Image>();
            bar.color = new Color(0.95f, 0.72f, 0.30f, 0.95f);
            bar.raycastTarget = false;
            var barRt = bar.rectTransform;
            barRt.sizeDelta = new Vector2(7f, 150f);
            barRt.anchoredPosition = new Vector2(-246f, 0f);

            // ---- 主文字 ----
            var go = new GameObject("TipText");
            go.transform.SetParent(bgGo.transform, false);

            tipText = go.AddComponent<Text>();
            tipText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (tipText.font == null) tipText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            tipText.fontSize = 40;                       // 大字号，VR 里看得清
            tipText.fontStyle = FontStyle.Bold;
            tipText.alignment = TextAnchor.MiddleLeft;
            tipText.color = new Color(1f, 0.93f, 0.70f);
            tipText.horizontalOverflow = HorizontalWrapMode.Overflow;
            tipText.verticalOverflow = VerticalWrapMode.Overflow;
            tipText.supportRichText = true;
            tipText.lineSpacing = 1.15f;
            tipText.raycastTarget = false;
            tipText.text = "";

            var rt = tipText.rectTransform;
            rt.sizeDelta = new Vector2(460f, 130f);
            rt.anchoredPosition = new Vector2(6f, 0f);

            // ---- 整个面板初始隐藏 ----
            _tipRoot = bgGo;
            bgGo.SetActive(false);
        }
    }
}
