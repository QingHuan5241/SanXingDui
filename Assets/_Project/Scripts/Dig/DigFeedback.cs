using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 铲土反馈：土屑粒子 + 音效 + 装满提示。
    /// 订阅 ShovelBlade.OnScooped 与 DigTool.OnBecameFull，不改动切削逻辑。
    /// </summary>
    public class DigFeedback : MonoBehaviour
    {
        [Header("绑定")]
        public ShovelBlade blade;
        public DigTool digTool;

        [Header("粒子")]
        public ParticleSystem dirtParticles;

        public Color fallbackDirtColor = new Color(0.42f, 0.34f, 0.24f);

        [Tooltip("每立方厘米喷几个粒子")]
        public float particlesPerCC = 0.12f;

        [Tooltip("单次最多喷几团雾。雾是大而少的，不需要几十个粒子")]
        public int maxParticlesPerHit = 8;

        [Tooltip("单次最少喷几团雾")]
        public int minParticlesPerHit = 2;

        [Header("音效")]
        public AudioSource audioSource;
        public AudioClip[] digClips;
        public float minSoundInterval = 0.05f;

        float _lastSoundTime;

        void Reset()
        {
            blade = GetComponent<ShovelBlade>();
            digTool = GetComponent<DigTool>();
        }

        void Awake()
        {
            if (blade == null) blade = GetComponent<ShovelBlade>();
            if (digTool == null) digTool = GetComponent<DigTool>();
            if (dirtParticles == null) dirtParticles = CreateDefaultParticles();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
        }

        void OnEnable()
        {
            if (blade != null) blade.OnScooped += HandleScooped;
            if (digTool != null) digTool.OnBecameFull += HandleFull;
        }

        void OnDisable()
        {
            if (blade != null) blade.OnScooped -= HandleScooped;
            if (digTool != null) digTool.OnBecameFull -= HandleFull;
        }

        void HandleScooped(Vector3 point, float volume)
        {
            int count = Mathf.Clamp(
                Mathf.RoundToInt(volume * 1_000_000f * particlesPerCC),
                minParticlesPerHit, maxParticlesPerHit);

            Emit(point, count);
            PlaySound(point);
        }

        void HandleFull()
        {
            if (audioSource != null && digClips != null && digClips.Length > 0)
            {
                audioSource.pitch = 0.7f;
                audioSource.PlayOneShot(digClips[Random.Range(0, digClips.Length)], 0.45f);
            }
        }

        void Emit(Vector3 point, int count)
        {
            if (dirtParticles == null) return;
            dirtParticles.transform.position = point;

            var main = dirtParticles.main;
            main.startColor = GetDirtColor(point);
            dirtParticles.Emit(count);
        }

        Color GetDirtColor(Vector3 point)
        {
            var hits = Physics.OverlapSphere(point + Vector3.up * 0.05f, 0.15f);
            foreach (var h in hits)
            {
                var s = h.GetComponentInParent<SoilLayer>();
                if (s != null) return s.layerColor;
            }
            return fallbackDirtColor;
        }

        void PlaySound(Vector3 point)
        {
            if (audioSource == null || digClips == null || digClips.Length == 0) return;
            if (Time.time - _lastSoundTime < minSoundInterval) return;

            _lastSoundTime = Time.time;
            audioSource.transform.position = point;
            audioSource.pitch = Random.Range(0.9f, 1.1f);
            audioSource.PlayOneShot(digClips[Random.Range(0, digClips.Length)],
                                    Random.Range(0.55f, 0.85f));
        }

        /// <summary>没有美术资源时，程序化生成一团土雾粒子。</summary>
        ParticleSystem CreateDefaultParticles()
        {
            var go = new GameObject("DirtParticles");
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;

            // 雾的四个要点，和「土屑」正好相反：
            //   1. 寿命长——雾气要散一会儿才消失，土屑是瞬间落地
            //   2. 速度慢——雾是被扬起来的，不是被甩出去的
            //   3. 重力小——雾几乎不往下掉，土屑重力 1.8 会直接砸地
            //   4. 尺寸大、还会越变越大——这是「雾」最关键的视觉特征
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;

            // 越飘越大：size over lifetime 从小到大线性放大
            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f,
                AnimationCurve.Linear(0f, 0.45f, 1f, 1.6f));

            // 从半透明逐渐淡出到完全消失，避免雾团突然断开
            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f,    0f),      // 生成时透明，逐渐显现
                    new GradientAlphaKey(0.55f, 0.12f),
                    new GradientAlphaKey(0.40f, 0.5f),
                    new GradientAlphaKey(0f,    1f)      // 完全散去
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            // 轻微旋转，让雾团看起来在翻滚
            var rotOverLife = ps.rotationOverLifetime;
            rotOverLife.enabled = true;
            rotOverLife.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

            var emission = ps.emission;
            emission.enabled = false;      // 只靠 Emit() 手动喷

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.06f;

            var r = go.GetComponent<ParticleSystemRenderer>();

            // 雾必须有一张「圆形柔边」贴图。
            // 没有贴图时 ParticleSystem 默认画实心方块，
            // 叠几层就是一片黑色板子，完全不像雾。
            // 这里程序化生成一张径向渐变的软圆点，中心不透明、边缘全透明。
            var sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            if (sh != null)
            {
                var mat = new Material(sh) { name = "FogParticleMat" };
                mat.mainTexture = MakeSoftCircleTexture(64);
                r.material = mat;
            }

            // 雾必须能叠色（Alpha Blended），用 SortByDistance 让远处先画、近处后画
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.alignment = ParticleSystemRenderSpace.View;

            return ps;
        }

        /// <summary>
        /// 生成一张圆形柔边贴图，给雾粒子用。
        ///
        /// 用平方衰减而不是线性，边缘更软，
        /// 叠起来才像一团晕开的尘土，而不是一堆圆片。
        /// </summary>
        static Texture2D MakeSoftCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "FogSoftCircle";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var px = new Color32[size * size];
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);

                // d=0 中心全不透明，d>=1 完全透明，中间是平滑衰减
                float a = Mathf.Clamp01(1f - d);
                a = a * a;                        // 平方让边缘更柔

                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }
    }
}
