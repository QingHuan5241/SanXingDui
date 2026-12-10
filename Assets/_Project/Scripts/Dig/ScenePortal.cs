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
        [Tooltip("眼前变暗用了多少秒")]
        public float fadeOutDuration = 1f;

        [Tooltip("加载完成后眼前变亮用了多少秒")]
        public float fadeInDuration = 1f;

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
        Transform _fadeRoot;        // 黑幕 Quad（跨场景存活）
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

            // 1) 眼前逐渐变暗
            yield return Fade(0f, 1f, fadeOutDuration);

            // 2) 异步加载目标场景
            if (logState) Debug.Log($"[传送门] 开始加载 {targetSceneName}");

            var op = SceneManager.LoadSceneAsync(targetSceneName);
            if (op == null)
            {
                Debug.LogError($"[传送门] 加载失败：{targetSceneName} 可能没加进 Build Settings");
                yield return Fade(1f, 0f, fadeInDuration);
                DestroyFade();
                _busy = false;
                yield break;
            }

            // 黑幕要跨场景活下来，否则新场景黑幕消失，淡入无从开始
            DontDestroyOnLoad(_fadeRoot);

            // 场景切换放在黑幕完全盖住之后
            op.allowSceneActivation = true;

            while (!op.isDone) yield return null;

            // 3) 新场景加载完，等一帧让新场景的相机就位
            yield return null;
            yield return null;

            // 4) 眼前逐渐变亮
            if (logState) Debug.Log($"[传送门] 已进入 {targetSceneName}，开始淡入");

            // 新场景里玩家出生点可能变了，黑幕重新挂到新相机上
            RebindFadeToCamera();

            yield return Fade(1f, 0f, fadeInDuration);

            DestroyFade();
            if (logState) Debug.Log($"[传送门] 完成");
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
            if (_fadeRoot != null) return;

            // 黑幕用一块贴在相机前的 Quad。
            //
            // 必须用支持透明的着色器。
            // 原来用的是 Unlit/Color —— 那是不透明的，
            // alpha 设成多少都照样是实心黑，于是表现为「眼前一块黑色面片」。
            // 这里改用 Unlit/Transparent，它是内置的透明着色器，只认顶点色 / 贴图 alpha，
            // 所以直接给材质颜色设 alpha 是不行的，要用 SetColor 写进 _Color
            // 并配合顶点色，最省事的做法是 Sprites/Default（支持 _Color 的 alpha）。
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "PortalFade";
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var mat = MakeTransparentBlack();
            var r = go.GetComponent<Renderer>();
            r.material = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingOrder = 32767;      // 尽量画在最上层

            _fadeMaterial = mat;
            _fadeRoot = go.transform;

            RebindFadeToCamera();
        }

        /// <summary>
        /// 做一份「可调透明度的纯黑」材质。
        ///
        /// 用 Sprites/Default：它读 _Color.a 做混合，改颜色就能改透明度。
        /// Unlit/Color 不做混合，alpha 无效，这就是之前那块黑面片的来源。
        /// </summary>
        static Material MakeTransparentBlack()
        {
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Unlit/Transparent");
            if (sh == null) sh = Shader.Find("Legacy Shaders/Transparent/Diffuse");

            var m = new Material(sh) { name = "PortalFadeMat" };
            m.color = new Color(0f, 0f, 0f, 0f);

            // 确保走透明队列
            m.renderQueue = 4000;
            return m;
        }

        /// <summary>
        /// 把黑幕贴到当前生效的相机前面。
        ///
        /// 跨场景之后旧相机被销毁，黑幕必须重新挂到新相机上，
        /// 否则它会留在世界原点、玩家转头就看不到了。
        /// </summary>
        void RebindFadeToCamera()
        {
            if (_fadeRoot == null) return;

            var cam = ResolveCurrentCamera();
            if (cam == null) return;

            _fadeRoot.SetParent(cam.transform, false);
            _fadeRoot.localPosition = new Vector3(0f, 0f, fadeDistance);
            _fadeRoot.localRotation = Quaternion.identity;

            // 缩放到刚好盖满视野。
            // 按相机 FOV 和宽高比算，竖屏 / 横屏都不会露边。
            float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float h = 2f * fadeDistance * Mathf.Tan(halfFovRad);
            float w = h * Mathf.Max(1f, cam.aspect);
            _fadeRoot.localScale = new Vector3(w * 1.15f, h * 1.15f, 1f);
        }

        static Camera ResolveCurrentCamera()
        {
            // 优先 Camera.main，跨场景后它会指向新场景的主相机
            var main = Camera.main;
            if (main != null) return main;

            foreach (var c in Camera.allCameras)
                if (c != null && c.enabled && c.gameObject.activeInHierarchy) return c;

            return null;
        }

        void DestroyFade()
        {
            if (_fadeRoot != null)
            {
                Destroy(_fadeRoot.gameObject);
                _fadeRoot = null;
            }
            _fadeMaterial = null;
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