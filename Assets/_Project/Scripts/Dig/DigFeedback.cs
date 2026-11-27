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
        public float particlesPerCC = 0.6f;

        public int maxParticlesPerHit = 24;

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
                2, maxParticlesPerHit);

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

        /// <summary>没有美术资源时，程序化生成一个能用的土屑粒子。</summary>
        ParticleSystem CreateDefaultParticles()
        {
            var go = new GameObject("DirtParticles");
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.03f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 1.8f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 500;

            var emission = ps.emission;
            emission.enabled = false;      // 只靠 Emit() 手动喷

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 45f;
            shape.radius = 0.03f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            var sh = Shader.Find("Sprites/Default");
            if (sh != null) r.material = new Material(sh);
            r.renderMode = ParticleSystemRenderMode.Billboard;

            return ps;
        }
    }
}
