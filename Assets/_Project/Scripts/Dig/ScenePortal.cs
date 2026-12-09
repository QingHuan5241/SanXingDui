using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 场景传送门：玩家走进 Trigger 区域后，淡出黑屏并加载目标场景。
    ///
    /// 为什么用触发器而不是按钮
    ///   VR 里走路进门是最自然的交互，不需要转头去找按钮。
    ///   用 BoxCollider(isTrigger) 检测头部是否进入即可。
    ///
    /// 为什么要淡入淡出
    ///   加载场景在 PCVR 上会卡 1-2 秒，画面直接跳会让玩家严重眩晕。
    ///   用一层黑幕遮住加载过程，玩家只觉得「眼前一黑又亮」，不会不适。
    ///
    /// 为什么用 SceneManager.LoadSceneAsync 而不是 LoadScene
    ///   异步加载可以在加载完成后、真正切换前让黑幕完全盖严，
    ///   切换瞬间不会露出半帧新旧混杂的画面。
    /// </summary>
    public class ScenePortal : MonoBehaviour
    {
        [Header("目标场景")]
        [Tooltip("要传送到的场景名。必须已经加进 File > Build Settings 列表。")]
        public string targetSceneName = "05_Hall";

        [Header("触发方式")]
        [Tooltip("玩家头显进入这个触发区就传送")]
        public bool triggerOnEnter = true;

        [Tooltip("进入触发区后延迟多少秒传送（给玩家一点反应时间）")]
        public float enterDelay = 0.35f;

        [Tooltip("触发区的尺寸（宽 x 高 x 深，米）")]
        public Vector3 triggerSize = new Vector3(1.6f, 2.4f, 1.0f);

        [Header("淡入淡出")]
        [Tooltip("黑屏淡出用了多少秒")]
        public float fadeOutDuration = 0.45f;

        [Tooltip("加载完成后黑屏淡入用了多少秒")]
        public float fadeInDuration = 0.6f;

        [Tooltip("黑幕放在相机前方多少米。太近会穿透 near clip，0.1~0.2 比较合适。")]
        public float fadeDistance = 0.12f;

        [Header("门的提示")]
        [Tooltip("门框发光颜色")]
        public Color glowColor = new Color(0.45f, 0.85f, 1.00f);

        [Tooltip("发光脉动速度，0 表示不闪")]
        public float glowPulseSpeed = 1.6f;

        [Header("玩家")]
        [Tooltip("用什么判定玩家进入。留空则自动找 Main Camera。")]
        public Transform playerHead;

        [Header("调试")]
        public bool logState = true;

        // ---------- 运行时 ----------
        bool _busy;                 // 正在传送，避免重复触发
        BoxCollider _trigger;
        Camera _fadeCam;
        Renderer[] _glowRenderers;

        void Awake()
        {
            BuildTrigger();
            CollectGlowRenderers();
        }

        void Start()
        {
            if (playerHead == null)
            {
                var cam = Camera.main;
                if (cam != null) playerHead = cam.transform;
            }

            if (string.IsNullOrEmpty(targetSceneName))
                Debug.LogWarning($"[传送门] {name} 没有设置目标场景名");
        }

        void Update()
        {
            // 门框发光脉动，提示玩家这里可以走
            AnimateGlow();

            if (_busy || !triggerOnEnter) return;
            if (playerHead == null) return;

            // 判定玩家头部是否在触发区内
            if (IsHeadInside()) StartCoroutine(EnterRoutine());
        }

        bool IsHeadInside()
        {
            if (_trigger == null) return false;

            // 先把头部位置转到门的本地坐标，再和触发区尺寸比
            Vector3 local = transform.InverseTransformPoint(playerHead.position);
            Vector3 half = triggerSize * 0.5f;

            return Mathf.Abs(local.x) <= half.x
                && Mathf.Abs(local.z) <= half.z
                && local.y >= -0.2f && local.y <= triggerSize.y;
        }

        IEnumerator EnterRoutine()
        {
            _busy = true;
            if (logState) Debug.Log($"[传送门] 玩家进入，准备传送到 {targetSceneName}");

            // 等一小会儿，避免玩家刚抬脚就被传走
            if (enterDelay > 0f) yield return new WaitForSeconds(enterDelay);

            // 1) 黑屏
            yield return Fade(0f, 1f, fadeOutDuration);

            // 2) 异步加载目标场景
            if (logState) Debug.Log($"[传送门] 开始加载 {targetSceneName}");

            var op = SceneManager.LoadSceneAsync(targetSceneName);
            if (op == null)
            {
                Debug.LogError($"[传送门] 加载失败：{targetSceneName} 可能没加进 Build Settings");
                yield return Fade(1f, 0f, fadeInDuration);
                _busy = false;
                yield break;
            }

            // 允许激活前先让黑幕盖住，场景切换不会露出画面
            op.allowSceneActivation = true;

            while (!op.isDone) yield return null;

            // 3) 新场景里黑幕已经随旧场景销毁了，这里让玩家看到新场景
            if (logState) Debug.Log($"[传送门] 已进入 {targetSceneName}");
        }

        /// <summary>把屏幕淡到指定亮度。1 = 全黑，0 = 透明。</summary>
        IEnumerator Fade(float from, float to, float duration)
        {
            EnsureFadeCam();

            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / duration);
                SetFadeAlpha(Mathf.Lerp(from, to, k));
                yield return null;
            }
            SetFadeAlpha(to);
        }

        void EnsureFadeCam()
        {
            if (_fadeCam != null) return;

            // 黑幕用一块贴在相机前的 Quad，比 Canvas 轻，也不用管 UI 排序
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "PortalFade";
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            var mat = new Material(sh);
            mat.color = new Color(0f, 0f, 0f, 0f);

            var r = go.GetComponent<Renderer>();
            r.material = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            _fadeCam = gameObject.AddComponent<Camera>();
            _fadeCam.clearFlags = CameraClearFlags.Depth;
            _fadeCam.cullingMask = 0;
            _fadeCam.depth = 100f;      // 画在所有东西之上
            _fadeCam.enabled = false;   // 只用它挂 Quad，不实际渲染

            // Quad 挂到相机前，跟随头部
            go.transform.SetParent(playerHead != null ? playerHead : Camera.main.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, fadeDistance);
            go.transform.localRotation = Quaternion.identity;

            // 缩放到刚好盖满视野
            float h = 2f * fadeDistance * Mathf.Tan(40f * 0.5f * Mathf.Deg2Rad);
            go.transform.localScale = new Vector3(h * 2.0f, h * 1.3f, 1f);

            _fadeMaterial = mat;
        }

        Material _fadeMaterial;

        void SetFadeAlpha(float a)
        {
            if (_fadeMaterial == null) return;
            var c = _fadeMaterial.color;
            c.a = Mathf.Clamp01(a);
            _fadeMaterial.color = c;
        }

        // ---------- 门框发光 ----------

        void CollectGlowRenderers()
        {
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r == null) continue;
                // 跳过触发器和黑幕
                if (r.GetComponent<BoxCollider>() != null) continue;
                list.Add(r);
            }
            _glowRenderers = list.ToArray();
        }

        void AnimateGlow()
        {
            if (glowPulseSpeed <= 0f || _glowRenderers == null) return;

            float k = (Mathf.Sin(Time.time * glowPulseSpeed) + 1f) * 0.5f;
            Color c = Color.Lerp(glowColor * 0.55f, glowColor, k);

            foreach (var r in _glowRenderers)
            {
                if (r == null || r.sharedMaterial == null) continue;
                r.sharedMaterial.color = c;
            }
        }

        // ---------- 触发器 ----------

        void BuildTrigger()
        {
            _trigger = GetComponent<BoxCollider>();
            if (_trigger == null) _trigger = gameObject.AddComponent<BoxCollider>();

            _trigger.isTrigger = true;
            _trigger.size = triggerSize;
            _trigger.center = new Vector3(0f, triggerSize.y * 0.5f, 0f);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = glowColor;
            var m = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Gizmos.DrawWireCube(new Vector3(0f, triggerSize.y * 0.5f, 0f), triggerSize);
            Gizmos.matrix = m;
        }
    }
}