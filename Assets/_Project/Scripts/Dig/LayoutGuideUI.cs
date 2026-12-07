using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 布方引导 UI：在视野下方显示「当前该做什么」。
    ///
    /// 为什么挂在相机上
    ///   挂在手柄上会跟着手抖，玩家看不清；
    ///   固定在视野下方偏左，像游戏里的任务栏，不挡视线中心。
    ///
    /// 视觉风格沿用 ArtifactFeedback 的提示条：
    ///   深色底 + 左侧强调色竖条 + 大字号文字，保证 VR 里读得清。
    ///
    /// 内容
    ///   标题行：当前步骤（如「② 打木桩 2/4」）
    ///   说明行：具体操作提示（如「把木桩砸进绿色虚影」）
    ///   底部小字：可选补充（如「可以跳过」）
    /// </summary>
    public class LayoutGuideUI : MonoBehaviour
    {
        [Header("关联")]
        [Tooltip("布方流程。UI 会跟随它的阶段自动更新")]
        public TrenchLayoutFlow flow;

        [Tooltip("打桩工具，用于显示「已钉 2/4」的进度")]
        public StakeTool stakes;

        [Header("布局")]
        [Tooltip("Canvas 相对相机的本地位置。\n" +
                 "放在视野正下方居中：两侧是手柄的常规位置，" +
                 "中间这一条不会被挡住，也不压视线中心。")]
        public Vector3 viewOffset = new Vector3(0f, -0.20f, 0.60f);

        [Tooltip("整体缩放。0.001 让 1 像素约 1mm")]
        public float scale = 0.0010f;

        [Tooltip("提示条尺寸（像素）。\n" +
                 "在 0.62m 处 330px@0.001 ≈ 26° 视野，占左下角一块，" +
                 "再大就会挡住视线中心。")]
        public Vector2 panelSize = new Vector2(330f, 150f);

        [Header("配色")]
        public Color bgColor = new Color(0.06f, 0.05f, 0.04f, 0.80f);
        public Color titleColor = new Color(1f, 0.85f, 0.45f);
        public Color bodyColor = new Color(0.92f, 0.92f, 0.88f);
        public Color accentColor = new Color(0.95f, 0.72f, 0.30f, 0.95f);

        [Header("行为")]
        [Tooltip("布方完成后是否隐藏面板")]
        public bool hideWhenCompleted = true;

        [Tooltip("完成后淡出时长（秒）")]
        public float fadeOutDuration = 0.8f;

        [Header("调试")]
        public bool logUpdates = false;

        // ---------- 运行时 ----------
        Canvas _canvas;
        Image _bg;
        Text _titleText;
        Text _bodyText;
        Text _hintText;
        CanvasGroup _group;

        bool _built;
        bool _hidden;
        TrenchLayoutFlow.Phase _lastPhase = (TrenchLayoutFlow.Phase)(-1);
        int _lastStakeCount = -1;

        void Start()
        {
            Build();
            HookEvents();
            Refresh(true);
        }

        void OnDestroy()
        {
            UnhookEvents();
        }

        void HookEvents()
        {
            if (flow != null)
            {
                flow.OnPhaseChanged += HandlePhaseChanged;
                flow.OnLayoutCompleted += HandleCompleted;
            }
            if (stakes != null)
            {
                stakes.OnStakePlaced += HandleStakePlaced;
                stakes.OnStakeFailed += HandleStakeFailed;
            }
        }

        void UnhookEvents()
        {
            if (flow != null)
            {
                flow.OnPhaseChanged -= HandlePhaseChanged;
                flow.OnLayoutCompleted -= HandleCompleted;
            }
            if (stakes != null)
            {
                stakes.OnStakePlaced -= HandleStakePlaced;
                stakes.OnStakeFailed -= HandleStakeFailed;
            }
        }

        void HandleStakeFailed(string reason) => ShowTemporary("钉不进去", reason, 2.2f);

        void HandlePhaseChanged(TrenchLayoutFlow.Phase p) => Refresh();

        /// <summary>
        /// 打桩成功：先刷新进度，再弹一条"已打 N/4"的提示。
        ///
        /// 为什么要弹，而不是只改标题
        ///   玩家打完一根通常还按着侧键，很容易马上被判定"离下一根太远"。
        ///   如果只把标题里的进度从 0/4 改成 1/4，玩家基本注意不到；
        ///   弹一条明确的提示，配合 StakeTool 那边的静默期，
        ///   才能让他确认这一根确实打好了。
        /// </summary>
        void HandleStakePlaced(int count)
        {
            Refresh();

            int total = stakes != null ? stakes.TotalCount : 4;

            if (count < total)
                ShowTemporary("打桩成功", $"已打 {count}/{total}　继续下一根", 1.5f);
            else
                ShowTemporary("四根木桩已全部打好", "接下来拉工程绳，把四角连起来", 1.8f);
        }

        void HandleCompleted()
        {
            if (!hideWhenCompleted) return;
            StartCoroutine(FadeOut());
        }

        IEnumerator FadeOut()
        {
            if (_group == null) yield break;

            float t = 0f;
            float start = _group.alpha;
            while (t < fadeOutDuration)
            {
                t += Time.deltaTime;
                _group.alpha = Mathf.Lerp(start, 0f, t / fadeOutDuration);
                yield return null;
            }
            _group.alpha = 0f;
            _hidden = true;
            if (_group != null) _group.gameObject.SetActive(false);
        }

        // ---------- 构建 ----------

        void Build()
        {
            if (_built) return;
            _built = true;

            // 相机找到哪算哪：编辑器里没跑 VR 时 Camera.main 可能就是普通相机
            Transform cam = null;
            if (Camera.main != null) cam = Camera.main.transform;
            else
            {
                foreach (var c in Camera.allCameras)
                    if (c != null && c.enabled) { cam = c.transform; break; }
            }
            if (cam == null) cam = transform;

            var cgo = new GameObject("LayoutGuideCanvas");
            cgo.transform.SetParent(cam, false);
            cgo.transform.localPosition = viewOffset;
            cgo.transform.localRotation = Quaternion.identity;
            cgo.transform.localScale = Vector3.one * scale;

            _canvas = cgo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.sortingOrder = 110;

            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 30f;

            _group = cgo.AddComponent<CanvasGroup>();
            _group.alpha = 1f;

            // ---- 背景板 ----
            var bgGo = new GameObject("Panel");
            bgGo.transform.SetParent(cgo.transform, false);
            _bg = bgGo.AddComponent<Image>();
            _bg.color = bgColor;
            _bg.raycastTarget = false;
            var bgRt = _bg.rectTransform;
            bgRt.sizeDelta = panelSize;
            bgRt.anchoredPosition = Vector2.zero;

            // ---- 左侧强调竖条 ----
            var barGo = new GameObject("Accent");
            barGo.transform.SetParent(bgGo.transform, false);
            var bar = barGo.AddComponent<Image>();
            bar.color = accentColor;
            bar.raycastTarget = false;
            var barRt = bar.rectTransform;
            barRt.sizeDelta = new Vector2(6f, panelSize.y);
            barRt.anchoredPosition = new Vector2(-panelSize.x * 0.5f + 3f, 0f);

            float innerW = panelSize.x - 40f;

            // ---- 标题 ----
            _titleText = MakeText(bgGo.transform, "Title", 26, FontStyle.Bold, titleColor);
            var tRt = _titleText.rectTransform;
            tRt.sizeDelta = new Vector2(innerW, 32f);
            tRt.anchoredPosition = new Vector2(6f, panelSize.y * 0.5f - 26f);
            _titleText.alignment = TextAnchor.MiddleLeft;

            // ---- 正文 ----
            _bodyText = MakeText(bgGo.transform, "Body", 19, FontStyle.Normal, bodyColor);
            var bRt = _bodyText.rectTransform;
            bRt.sizeDelta = new Vector2(innerW, 56f);
            bRt.anchoredPosition = new Vector2(6f, 2f);
            _bodyText.alignment = TextAnchor.UpperLeft;

            // ---- 底部小字 ----
            _hintText = MakeText(bgGo.transform, "Hint", 15, FontStyle.Normal,
                                 new Color(0.70f, 0.70f, 0.66f));
            var hRt = _hintText.rectTransform;
            hRt.sizeDelta = new Vector2(innerW, 24f);
            hRt.anchoredPosition = new Vector2(6f, -panelSize.y * 0.5f + 18f);
            _hintText.alignment = TextAnchor.MiddleLeft;
        }

        static Text MakeText(Transform parent, string name, int size,
                             FontStyle style, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);

            var t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (t.font == null) t.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.supportRichText = true;
            t.lineSpacing = 1.1f;
            t.raycastTarget = false;
            t.text = "";
            return t;
        }

        // ---------- 内容刷新 ----------

        /// <summary>按当前阶段更新文案。外部也可以直接调用强制刷新。</summary>
        public void Refresh(bool force = false)
        {
            if (!_built || _hidden) return;

            var phase = flow != null ? flow.CurrentPhase : TrenchLayoutFlow.Phase.Idle;
            int stakeDone = stakes != null ? stakes.DoneCount : 0;
            int stakeTotal = stakes != null ? stakes.TotalCount : 4;

            if (!force && phase == _lastPhase && stakeDone == _lastStakeCount) return;
            _lastPhase = phase;
            _lastStakeCount = stakeDone;

            string title, body, hint;
            GetText(phase, stakeDone, stakeTotal, out title, out body, out hint);

            if (_titleText != null) _titleText.text = title;
            if (_bodyText != null) _bodyText.text = body;
            if (_hintText != null) _hintText.text = hint;

            // 打桩阶段标题带进度，写成「② 打木桩 · 2/4」
            if (phase == TrenchLayoutFlow.Phase.Staking && stakeTotal > 0)
                _titleText.text = $"② 打木桩　{stakeDone}/{stakeTotal}";

            if (logUpdates) Debug.Log($"[引导] {phase}: {title} | {body}");
        }

        void GetText(TrenchLayoutFlow.Phase phase, int done, int total,
                     out string title, out string body, out string hint)
        {
            switch (phase)
            {
                case TrenchLayoutFlow.Phase.Compass:
                    title = "① 罗盘定位";
                    body = "把罗盘举到眼前，看清磁针指向";
                    hint = "按「扳机」确认正北";
                    break;

                case TrenchLayoutFlow.Phase.Staking:
                    title = "② 打木桩";
                    body = "走到绿色虚影旁，<b>按住侧键</b>把木桩按进土里";
                    hint = done >= total
                        ? "四根已全部钉入"
                        : $"还剩 {total - done} 根　·　四个角都要钉";
                    break;

                case TrenchLayoutFlow.Phase.Roping:
                    title = "③ 拉工程绳";
                    body = "连接四根木桩，围成闭合边框";
                    hint = "绳子要绷直，布方才标准";
                    break;

                case TrenchLayoutFlow.Phase.Completed:
                    title = "布方完成";
                    body = "探方已就位，开始发掘";
                    hint = "先清表土，再清文化层";
                    break;

                default:
                    title = "准备布方";
                    body = "确定探方的位置和朝向";
                    hint = "";
                    break;
            }
        }

        /// <summary>临时显示一条自定义提示（比如「位置不对，再来一次」）。</summary>
        public void ShowTemporary(string title, string body, float seconds = 2.5f)
        {
            if (!_built || _hidden) return;

            // 用 Coroutine 引用停，不能用 StopCoroutine(字符串)：
            // 那种方式只对 StartCoroutine("方法名") 启动的协程有效。
            // 停不掉的后果是多次提示的计时器叠在一起，
            // 先弹的那条结束时会提前把后弹的内容刷掉。
            if (_tempRoutine != null) StopCoroutine(_tempRoutine);
            _tempRoutine = StartCoroutine(TempRoutine(title, body, seconds));
        }

        Coroutine _tempRoutine;

        IEnumerator TempRoutine(string title, string body, float seconds)
        {
            if (_titleText != null) _titleText.text = title;
            if (_bodyText != null) _bodyText.text = body;
            if (_hintText != null) _hintText.text = "";

            yield return new WaitForSeconds(seconds);

            _tempRoutine = null;
            _lastPhase = (TrenchLayoutFlow.Phase)(-1);   // 强制刷新回正常文案
            Refresh(true);
        }
    }
}