// rev-dfbd4e
using System;
using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 布方流程总控：罗盘定位 -> 打木桩 -> 拉工程绳 -> 生成探方。
    ///
    /// 为什么需要它
    ///   原来 TrenchGenerator 在 Awake 里直接生成，玩家一进场景探方就已经摆好了，
    ///   跳过了真实考古里最前面的布方环节。
    ///   这个组件负责把「探方」推迟到玩家真正布完方之后再生成。
    ///
    /// 阶段
    ///   Idle        未开始（开场空地）
    ///   Compass     罗盘定位：确定正北
    ///   Staking     打木桩：四角虚影引导
    ///   Roping      拉工程绳：连成闭合矩形
    ///   Completed   布方完成，探方已生成
    ///
    /// 跳过
    ///   skipLayout 打开时直接进入 Completed 并生成探方，
    ///   用于演示时间紧或调试挖掘时不想每次都布方。
    /// </summary>
    public class TrenchLayoutFlow : MonoBehaviour
    {
        public enum Phase
        {
            Idle = 0,
            Compass = 1,
            Staking = 2,
            Roping = 3,
            Completed = 4,
        }

        [Header("关联对象")]
        [Tooltip("探方根物体（挂着 TrenchGenerator）。布方完成后由它生成隔梁与网格")]
        public TrenchGenerator trenchGenerator;

        [Tooltip("三层土的根物体（Trench 本身）。布方阶段整棵隐藏，完成后显示")]
        public Transform trenchRoot;

        [Tooltip("需要跟随探方一起显隐的土层（SoilLayer_Top / Cultural / Subsoil）")]
        public SoilLayer[] soilLayers;

        [Tooltip("文物根物体（Artifacts）。它们埋在文化层里，\n" +
                 "布方阶段必须一起隐藏，否则会浮在空地上被玩家看到。")]
        public Transform artifactsRoot;

        [Tooltip("布方阶段的临时地面。\n" +
                 "GroundFrame 在探方位置留了 5×5 的洞，" +
                 "布方时探方还没生成，玩家走进洞里会一路掉下去。" +
                 "留空则自动在洞口位置生成一块临时板，布方完成后移除。")]
        public Transform tempGround;

        [Tooltip("临时地面的材质。留空用深色纯色，和 GroundFrame 接近即可")]
        public Material tempGroundMaterial;

        [Tooltip("布方用的三个工具根物体：罗盘、木桩、工程绳")]
        public Transform compassTool;
        public Transform stakeTool;
        public Transform ropeTool;

        [Tooltip("罗盘工具组件。布方第一阶段显示它，确认后进入打桩")]
        public CompassTool compass;

        [Tooltip("打木桩工具组件。第二阶段显示它，四根钉完后进入拉绳")]
        public StakeTool stakes;

        [Tooltip("拉工程绳工具组件。第三阶段使用，四边闭合后生成探方")]
        public RopeTool ropes;

        [Tooltip("挖掘工具的模型：铲杆、铲头、手铲、刷子。\n" +
                 "布方阶段隐藏，布方完成后才显示")]
        public Transform[] digToolVisuals;

        [Header("流程选项")]
        [Tooltip("跳过布方：直接生成探方并进入挖掘。演示时可以临时打开")]
        public bool skipLayout = false;

        [Tooltip("进入 Play 后自动开始布方。关掉则需要外部调用 BeginFlow()")]
        public bool autoStart = true;

        [Header("探方位置")]
        [Tooltip("探方外框左下角的世界坐标（布方固定在这里）")]
        public Vector3 trenchOrigin = Vector3.zero;

        [Tooltip("探方正北朝向（绕 Y 轴角度）。0 表示正 Z 方向为北")]
        public float northYaw = 0f;

        [Header("调试")]
        public bool logPhaseChange = true;

        // ---------- 运行时状态 ----------
        Phase _phase = Phase.Idle;
        bool _initialized;

        /// <summary>当前阶段。</summary>
        public Phase CurrentPhase => _phase;

        /// <summary>是否已经布完方（可以挖掘）。</summary>
        public bool IsTrenchReady => _phase == Phase.Completed;

        /// <summary>阶段变化事件。参数是新阶段。</summary>
        public event Action<Phase> OnPhaseChanged;

        /// <summary>布方完成事件（探方已生成完毕）。</summary>
        public event Action OnLayoutCompleted;

        // ---------- 各阶段的完成标志 ----------
        int _stakesDone;
        int _ropesDone;

        void Awake()
        {
            // 布方阶段：探方整棵隐藏
            SetTrenchVisible(false);
        }

        void Start()
        {
            // 罗盘确认后自动进入打桩阶段
            if (compass != null) compass.OnConfirmed += HandleCompassConfirmed;
            if (stakes != null) stakes.OnAllStakesPlaced += HandleAllStakesPlaced;
            if (ropes != null) ropes.OnRopeCompleted += HandleRopeCompleted;

            if (!autoStart) return;

            if (skipLayout)
            {
                if (logPhaseChange) Debug.Log("[布方] skipLayout 打开，直接生成探方");
                CompleteLayout();
            }
            else
            {
                BeginFlow();
            }
        }

        void OnDestroy()
        {
            if (compass != null) compass.OnConfirmed -= HandleCompassConfirmed;
            if (stakes != null) stakes.OnAllStakesPlaced -= HandleAllStakesPlaced;
            if (ropes != null) ropes.OnRopeCompleted -= HandleRopeCompleted;
        }

        void HandleRopeCompleted()
        {
            // 绳子四边闭合，布方结束
            if (_phase != Phase.Roping) return;
            _ropesDone = ropes != null ? ropes.TotalSegments : 4;
            CompleteLayout();
        }

        void HandleCompassConfirmed(Vector3 north)
        {
            NotifyCompassDone(north);
        }

        void HandleAllStakesPlaced(int count)
        {
            // StakeTool 已经确认四根全部钉完，这里直接把阶段推进到拉绳。
            // 不再走 NotifyStakePlaced 的逐根计数：那条路是给「每钉一根上报一次」用的，
            // 这里一次性收到「全部完成」，重复累加会让计数超过上限。
            if (_phase != Phase.Staking) return;

            _stakesDone = count;
            if (logPhaseChange) Debug.Log($"[布方] 木桩全部完成（{count} 根），进入拉绳");
            EnterPhase(Phase.Roping);
        }

        /// <summary>从头开始布方流程。</summary>
        public void BeginFlow()
        {
            if (_initialized) return;
            _initialized = true;

            _stakesDone = 0;
            _ropesDone = 0;

            EnterPhase(Phase.Compass);
        }

        /// <summary>跳过布方，直接生成探方并解锁挖掘。</summary>
        public void SkipLayout()
        {
            skipLayout = true;
            CompleteLayout();
        }

        // ---------- 阶段推进 ----------

        void EnterPhase(Phase next)
        {
            if (_phase == next) return;
            _phase = next;

            // 进入打桩阶段时，把探方外框尺寸告给木桩工具，
            // 让它据此算出四个角的位置（探方尺寸改了也能跟上）。
            if (next == Phase.Staking && stakes != null && trenchGenerator != null)
            {
                float s = trenchGenerator.digSize + trenchGenerator.ridgeWidth;
                stakes.SetTrenchSize(s);
            }

            // 进入拉绳阶段：先让木桩把四角确定下来，再让绳子按这四个点取坐标
            if (next == Phase.Roping && ropes != null)
            {
                if (ropes.stakes == null) ropes.stakes = stakes;
                if (ropes.trenchRoot == null) ropes.trenchRoot = trenchRoot;
                ropes.BeginRoping();
            }

            SetToolsForPhase(next);

            if (logPhaseChange) Debug.Log($"[布方] 进入阶段：{NameOf(next)}");
            OnPhaseChanged?.Invoke(next);
        }

        /// <summary>罗盘定位完成（由 CompassTool 调用）。</summary>
        public void NotifyCompassDone(Vector3 northDirection)
        {
            if (_phase != Phase.Compass) return;

            if (logPhaseChange) Debug.Log($"[布方] 罗盘定位完成，正北 = {northDirection}");
            EnterPhase(Phase.Staking);
        }

        /// <summary>钉入一根木桩（由 StakeTool 调用）。四人角都完成即进入拉绳。</summary>
        public void NotifyStakePlaced(int totalRequired)
        {
            if (_phase != Phase.Staking) return;
            _stakesDone = Mathf.Min(_stakesDone + 1, Mathf.Max(1, totalRequired));

            if (logPhaseChange) Debug.Log($"[布方] 木桩 {_stakesDone}/{totalRequired}");

            if (_stakesDone >= totalRequired)
                EnterPhase(Phase.Roping);
        }

        /// <summary>完成一根工程绳（由 RopeTool 调用）。四根都完成即生成探方。</summary>
        public void NotifyRopeConnected(int totalRequired)
        {
            if (_phase != Phase.Roping) return;
            _ropesDone = Mathf.Min(_ropesDone + 1, Mathf.Max(1, totalRequired));

            if (logPhaseChange) Debug.Log($"[布方] 工程绳 {_ropesDone}/{totalRequired}");

            if (_ropesDone >= totalRequired)
                CompleteLayout();
        }

        /// <summary>布方完成：生成探方并解锁挖掘。</summary>
        public void CompleteLayout()
        {
            _phase = Phase.Completed;

            SetToolsForPhase(Phase.Completed);
            SetTrenchVisible(true);      // 里面会同时撤掉临时地面
            GenerateTrench();

            if (logPhaseChange) Debug.Log("[布方] 完成，探方已生成，可以开始发掘");
            OnPhaseChanged?.Invoke(Phase.Completed);
            OnLayoutCompleted?.Invoke();
        }

        // ---------- 内部 ----------

        void GenerateTrench()
        {
            if (trenchRoot != null)
            {
                Vector3 p = trenchOrigin;
                p.y = trenchRoot.position.y;      // 高度沿用原值，只挪水平位置
                trenchRoot.position = p;
                trenchRoot.rotation = Quaternion.Euler(0f, northYaw, 0f);
            }

            if (trenchGenerator != null)
            {
                trenchGenerator.Generate();
            }
            else
            {
                Debug.LogWarning("[布方] 没有绑定 trenchGenerator，隔梁和网格不会生成");
            }

            // 土层重新构建：SoilLayer.Build() 会初始化高度场，
            // 必须先定位再 Build，否则挖出来的坑会偏。
            if (soilLayers != null)
            {
                foreach (var l in soilLayers)
                {
                    if (l == null) continue;

                    // 重新激活时走一次 OnEnable，高度场和网格才会按当前尺寸重建，
                    // 否则会沿用布方前那套已经作废的数据。
                    if (!l.gameObject.activeSelf) l.gameObject.SetActive(true);

                    l.Build();
                }
            }
        }

        void SetTrenchVisible(bool visible)
        {
            // 探方根物体（隔梁、网格）跟着开关走
            if (trenchRoot != null && trenchRoot.gameObject.activeSelf != visible)
                trenchRoot.gameObject.SetActive(visible);

            // 土层是独立的根物体，不在 Trench 下面，必须单独开关。
            //
            // 之前这里是 if (!visible && ...)，只在隐藏时生效，
            // 导致布方完成后再也打不开 —— 玩家看得到文物却踩在空气上。
            // 开关必须两个方向都做。
            if (soilLayers != null)
            {
                foreach (var l in soilLayers)
                {
                    if (l == null) continue;
                    if (l.gameObject.activeSelf != visible)
                        l.gameObject.SetActive(visible);
                }
            }

            // 文物埋在文化层里（y 约 -0.34），不跟着隐藏就会浮在空地上——
            // 布方阶段玩家还没开挖，不应该看见它们。
            if (artifactsRoot != null && artifactsRoot.gameObject.activeSelf != visible)
                artifactsRoot.gameObject.SetActive(visible);

            // 临时地面和土层正好相反：布方阶段要有，探方生成后必须撤掉，
            // 否则它会把刚挖出来的坑口盖住。
            SetTempGround(!visible);
        }

        // ---------- 布方阶段的临时地面 ----------

        /// <summary>
        /// 盖住 GroundFrame 中间那个洞。
        ///
        /// 为什么需要
        ///   GroundFrame 是「回」字形地面，中间 5×5 是留给探方的开口。
        ///   布方阶段探方还没生成，这个洞是空的，
        ///   玩家为了打桩、拉绳会走到洞的范围里，然后一直往下掉。
        ///
        /// 尺寸从 GroundFrame 读，保证和洞一样大；稍微放大 2cm，
        /// 避免和 GroundFrame 边缘出现细缝。
        /// </summary>
        void SetTempGround(bool on)
        {
            if (!on)
            {
                if (tempGround != null)
                {
                    // 布方结束后洞要被探方的土填上，这块板必须撤掉
                    if (Application.isPlaying) Destroy(tempGround.gameObject);
                    else DestroyImmediate(tempGround.gameObject);
                    tempGround = null;
                }
                return;
            }

            if (tempGround != null) return;   // 已经有了

            // 从 GroundFrame 取洞的位置和尺寸
            Vector2 holeMin = new Vector2(0f, 0f);
            Vector2 holeSize = new Vector2(5f, 5f);

            var frame = FindObjectOfType<GroundFrame>();
            if (frame != null)
            {
                holeMin = frame.holeMin;
                holeSize = frame.holeSize;
            }

            const float pad = 0.02f;      // 各边多出 2cm，防止接缝漏光/漏人
            const float thickness = 0.05f;

            var go = new GameObject("TempGround_LayoutPhase");
            go.transform.SetParent(null, false);

            // 板顶和地面齐平：GroundFrame 在 y=0，板子中心略低一点
            float cx = holeMin.x + holeSize.x * 0.5f;
            float cz = holeMin.y + holeSize.y * 0.5f;
            go.transform.position = new Vector3(cx, -thickness * 0.5f, cz);

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            var mc = go.AddComponent<MeshCollider>();

            mf.sharedMesh = BuildQuadMesh(holeSize.x + pad * 2f, holeSize.y + pad * 2f);
            mc.sharedMesh = mf.sharedMesh;

            mr.sharedMaterial = tempGroundMaterial != null
                ? tempGroundMaterial
                : MakeTempGroundMaterial();

            tempGround = go.transform;
        }

        static Mesh BuildQuadMesh(float w, float d)
        {
            var mesh = new Mesh { name = "TempGroundQuad" };

            float hw = w * 0.5f;
            float hd = d * 0.5f;

            mesh.vertices = new[]
            {
                new Vector3(-hw, 0f, -hd),
                new Vector3( hw, 0f, -hd),
                new Vector3( hw, 0f,  hd),
                new Vector3(-hw, 0f,  hd),
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(1f, 1f), new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 布方阶段的临时地面材质。
        ///
        /// 这块板是防止玩家掉进探方那个洞的，必须和周围地面看起来一样，
        /// 否则中间会突兀地出现一块灰板。
        ///
        /// 做法：直接复用场景里 GroundFrame 的材质。
        /// 地面可能换过贴图（现在用的是 grass_soil PBR），
        /// 写死颜色永远跟不上，取现成的材质最稳。
        /// 找不到再退回纯色。
        /// </summary>
        static Material MakeTempGroundMaterial()
        {
            var ground = GameObject.Find("GroundFrame");
            if (ground != null)
            {
                var gr = ground.GetComponent<Renderer>();
                if (gr != null && gr.sharedMaterial != null)
                    return gr.sharedMaterial;
            }

            var sh = Shader.Find("Standard");
            var m = new Material(sh) { name = "TempGroundMat" };
            m.color = new Color(0.42f, 0.38f, 0.30f);
            return m;
        }

        void SetToolsForPhase(Phase phase)
        {
            // 布方阶段自动切工具，玩家不用手动按 X。
            bool layoutPhase = phase == Phase.Compass
                            || phase == Phase.Staking
                            || phase == Phase.Roping;

            // 罗盘挂在右手柄上，本身没有需要常驻的逻辑，可以直接开关。
            SetActiveSafe(compassTool, phase == Phase.Compass);

            // 木桩和工程绳不能整棵关掉：
            //   - StakeTool 的桩模型就挂在它自己身下，关掉连桩一起消失；
            //   - RopeTool 需要 Update 才能做吸附，关掉就不跑了。
            // 所以这两个始终激活，由它们自己判断该不该干活/该不该显示。
            if (stakes != null) stakes.SetPhaseActive(phase == Phase.Staking);
            if (ropes != null) ropes.SetPhaseActive(phase == Phase.Roping);

            // 挖掘工具（铲子/手铲/刷子）在布方阶段不该出现在手里。
            // 它们的模型是 Right Controller 的子物体，这里统一开关。
            SetDigToolsVisible(!layoutPhase && phase == Phase.Completed);
        }

        void SetDigToolsVisible(bool visible)
        {
            if (digToolVisuals == null) return;
            foreach (var t in digToolVisuals)
            {
                if (t == null) continue;
                if (t.gameObject.activeSelf != visible) t.gameObject.SetActive(visible);
            }
        }

        /// <summary>
        /// 布方阶段的工具显隐协调。
        ///
        /// 为什么不能每帧强制关
        ///   ToolSwitcher 现在负责「选中哪个工具就显示哪个」，
        ///   如果这里每帧把所有挖掘工具关掉，玩家在布方阶段选了铲子也看不到。
        ///   两边同时管同一批物体就必然打架，所以这里改成：
        ///   只处理「罗盘阶段以外」的情况，罗盘阶段完全交给 ToolSwitcher。
        ///
        /// 原来的问题是铲杆穿过罗盘，
        /// 解法放在 ToolSwitcher 里：选中罗盘时把挖掘工具全藏起来，
        /// 选中挖掘工具时把罗盘藏起来，两者永远不同时出现。
        /// </summary>
        void LateUpdate()
        {
            // 布方完成后不再干预，挖掘阶段完全交给 ToolSwitcher
            if (_phase == Phase.Completed) return;

            // 打桩 / 拉绳阶段：不允许任何工具出现在手上，
            // 罗盘除外（可能要再看一次方向）。这一段保留强制关闭。
            if (_phase == Phase.Staking || _phase == Phase.Roping)
            {
                if (digToolVisuals == null) return;
                foreach (var t in digToolVisuals)
                {
                    if (t == null) continue;
                    if (t.gameObject.activeSelf) t.gameObject.SetActive(false);
                }
                return;
            }

            // 罗盘阶段（以及 Idle）：完全不干预工具的显隐，
            // 全部交给 ToolSwitcher 按玩家选中的工具决定。
            //
            // 这里原来有一句「罗盘阶段强制打开罗盘物体」，
            // 会和 ToolSwitcher 的互斥逻辑打架（选铲子时罗盘又被强行打开），
            // 所以去掉。CompassTool 组件本身始终保持 enabled，
            // 磁针照常转，不依赖物体显隐。
        }

        static void SetActiveSafe(Transform t, bool active)
        {
            if (t == null) return;
            if (t.gameObject.activeSelf != active) t.gameObject.SetActive(active);
        }

        static string NameOf(Phase p)
        {
            switch (p)
            {
                case Phase.Compass: return "罗盘定位";
                case Phase.Staking: return "打木桩";
                case Phase.Roping: return "拉工程绳";
                case Phase.Completed: return "布方完成";
                default: return "未开始";
            }
        }
    }
}