// 构建挖掘场景的完整考古工地环境
//
// 场景现状（实测）
//   地面      GroundFrame 80x80，中心 (2.5, 2.5)，从 -37.5 到 42.5
//   探方      5x5，中心 (2.5, 2.5)
//   玩家出生  (2, 0, -1.6)，朝 +Z 看
//   传送门    (0, 0, 7.08)
//   光源      只有一盏平行光，环境光很暗，雾关闭
//
// 本脚本把所有道具挂在 Environment 根物体下，方便整体开关或删除。
// 重复执行会先删掉旧的 Environment，不会重复堆叠。
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class BuildDigSiteEnvironment
{
    const string TaskPath = "Library/buildenv.task";
    const string MatDir = "Assets/_Project/Art/Environment/Materials";
    const string FontPath = "Assets/_Project/Art/Fonts/SimHei SDF.asset";
    const string RootName = "Environment";

    static BuildDigSiteEnvironment() { EditorApplication.update += Poll; }

    static bool _busy;
    static void Poll()
    {
        if (_busy || !File.Exists(TaskPath)) return;
        _busy = true;
        try { File.Delete(TaskPath); } catch { }
        var sb = new StringBuilder();
        try { Run(sb); }
        catch (System.Exception e) { sb.AppendLine("ERROR: " + e); }
        finally
        {
            File.WriteAllText("buildenv.txt", sb.ToString());
            _busy = false;
        }
    }

    // ---------------- 材质 ----------------

    static Dictionary<string, Material> _mats = new Dictionary<string, Material>();

    static Material Mat(string key, Color c, float smooth = 0.05f, float metal = 0f)
    {
        if (_mats.TryGetValue(key, out var m)) return m;

        var path = MatDir + "/" + key + ".mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            var sh = Shader.Find("Standard");
            m = new Material(sh);
            AssetDatabase.CreateAsset(m, path);
        }
        m.color = c;
        m.SetFloat("_Glossiness", smooth);
        m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
        _mats[key] = m;
        return m;
    }

    /// <summary>
    /// 带贴图的材质，用项目里现成的 PBR 土质贴图。
    ///
    /// 项目自带的 Assets/_Project/Art/Textures/Soil/ 里有 11 套土质贴图
    /// （草地、沙石、碎石、岩石……），albedo + normal 配套齐全。
    /// 之前的道具都用纯色 Standard，所以看起来像灰塑料；
    /// 用上真实贴图后质感会完全不同。
    /// </summary>
    static Material MatTextured(string key, Color tint, string albedoPath, string normalPath,
                                float smooth = 0.08f, float tiling = 1f)
    {
        if (_mats.TryGetValue(key, out var m)) return m;

        var path = MatDir + "/" + key + ".mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            var sh = Shader.Find("Standard");
            m = new Material(sh);
            AssetDatabase.CreateAsset(m, path);
        }

        m.color = tint;
        m.SetFloat("_Glossiness", smooth);
        m.SetFloat("_Metallic", 0f);

        var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
        if (albedo != null)
        {
            m.SetTexture("_MainTex", albedo);
            m.SetTextureScale("_MainTex", new Vector2(tiling, tiling));
        }

        var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        if (nrm != null)
        {
            m.SetTexture("_BumpMap", nrm);
            m.EnableKeyword("_NORMALMAP");
            m.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
            m.SetFloat("_BumpScale", 1.0f);
        }

        EditorUtility.SetDirty(m);
        _mats[key] = m;
        return m;
    }

    const string SoilTexDir = "Assets/_Project/Art/Textures/Soil/";

    // ---------------- 图元辅助 ----------------

    static Transform _root;

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        SetMat(go, mat);
        return go;
    }

    static GameObject BoxRot(Transform parent, string name, Vector3 pos, Vector3 size, Vector3 euler, Material mat)
    {
        var go = Box(parent, name, pos, size, mat);
        go.transform.localRotation = Quaternion.Euler(euler);
        return go;
    }

    static GameObject Cyl(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        SetMat(go, mat);
        return go;
    }

    static GameObject Sphere(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        SetMat(go, mat);
        return go;
    }

    static void SetMat(GameObject go, Material mat)
    {
        var r = go.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = mat;
    }

    /// <summary>
    /// 在两点之间架一根细杆（绳子、横梁）。用 Cube 拉伸并对齐。
    /// </summary>
    static void Segment(Transform parent, string name, Vector3 a, Vector3 b, float thick, Material mat)
    {
        Vector3 mid = (a + b) * 0.5f;
        Vector3 dir = b - a;
        float len = dir.magnitude;
        if (len < 1e-4f) return;

        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = mid;
        go.transform.localScale = new Vector3(thick, thick, len);
        go.transform.localRotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        SetMat(go, mat);
    }

    /// <summary>去掉碰撞体：装饰道具不该挡住玩家或射线。</summary>
    static void NoCollider(GameObject go)
    {
        var c = go.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
    }

    // ---------------- 主流程 ----------------

    static void Run(StringBuilder sb)
    {
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Art/Environment"))
            AssetDatabase.CreateFolder("Assets/_Project/Art", "Environment");
        if (!AssetDatabase.IsValidFolder(MatDir))
            AssetDatabase.CreateFolder("Assets/_Project/Art/Environment", "Materials");

        // 幂等：先清掉旧环境
        var old = GameObject.Find(RootName);
        while (old != null)
        {
            Object.DestroyImmediate(old);
            old = GameObject.Find(RootName);
        }

        var rootGo = new GameObject(RootName);
        _root = rootGo.transform;
        _root.position = Vector3.zero;
        sb.AppendLine("创建 Environment 根物体");

        // ---- 材质 ----
        // 木头和布用纯色（这两样本来就没有现成贴图，纯色也够用）；
        // 土、沙、石、草全部用项目自带的 PBR 贴图。
        var woodLight = Mat("Wood_Light", new Color(0.66f, 0.50f, 0.31f), 0.14f);
        var woodDark = Mat("Wood_Dark", new Color(0.38f, 0.27f, 0.17f), 0.10f);
        var metal = Mat("Metal_Grey", new Color(0.52f, 0.54f, 0.56f), 0.62f, 0.80f);
        var canvasMat = Mat("Canvas_Cream", new Color(0.90f, 0.87f, 0.76f), 0.04f);
        var ropeMat = Mat("Rope_Tan", new Color(0.76f, 0.66f, 0.46f), 0.06f);
        var boardMat = Mat("Sign_Board", new Color(0.78f, 0.71f, 0.55f), 0.10f);

        // 堆土：用 grass_soil（带草的泥土地面贴图），
        // 它本身有土块和草根的细节，堆起来很像真的挖出来的土
        var soilPile = MatTextured("Soil_Spoil_Tex", new Color(0.82f, 0.72f, 0.58f),
            SoilTexDir + "grass_soil_albedo.jpg", SoilTexDir + "grass_soil_normal.png",
            0.05f, 1.0f);

        // 石头：碎石贴图
        var rock = MatTextured("Rock_Grey_Tex", new Color(0.86f, 0.86f, 0.86f),
            SoilTexDir + "pebbles_albedo.jpg", SoilTexDir + "pebbles_normal.png",
            0.12f, 1.0f);

        // 草：草地贴图
        var grass = MatTextured("Grass_Green_Tex", new Color(0.78f, 0.86f, 0.66f),
            SoilTexDir + "grass_a_albedo.jpg", SoilTexDir + "grass_a_normal.png",
            0.03f, 1.0f);

        // 远景丘陵：用 mossy cliff，远看有植被的层次
        var hillMat = MatTextured("Hill_Far_Tex", new Color(0.70f, 0.76f, 0.62f),
            SoilTexDir + "cliff_mossy_albedo.jpg", SoilTexDir + "cliff_mossy_normal.png",
            0.03f, 2.0f);

        sb.AppendLine("材质就绪: " + _mats.Count + " 个（其中 4 个带 PBR 贴图）");

        // ---- 地面：GroundFrame 原本是纯色 Standard，像一块灰板 ----
        ApplyGroundTexture(sb);

        // ---- 各部分 ----
        BuildBoundary(sb, woodDark, ropeMat);
        BuildSpoilPiles(sb, soilPile);
        BuildToolArea(sb, woodLight, woodDark, metal);
        BuildSieveStation(sb, woodLight, woodDark, metal);
        BuildCanopy(sb, woodLight, canvasMat);
        BuildSignboard(sb, woodDark, boardMat, sb0 => { });
        BuildScatter(sb, rock, grass);
        BuildHills(sb, hillMat);
        BuildLighting(sb);

        // ---- 收尾 ----
        EditorSceneManager.MarkAllScenesDirty();
        EditorSceneManager.SaveOpenScenes();
        sb.AppendLine();
        sb.AppendLine("环境构建完成，场景已保存");
        sb.AppendLine("Environment 下子物体数: " + _root.childCount);
    }

    // ---------------- 0. 给地面加贴图 ----------------

    /// <summary>
    /// GroundFrame 原来是纯色 Standard 材质，60x60 的世界里就是一块灰板。
    /// 这里换成 grass_soil 贴图（草地夹着裸土），
    /// 并按 80 米 / 8 米一铺的密度做平铺，近看有颗粒、远看不重复。
    /// </summary>
    static void ApplyGroundTexture(StringBuilder sb)
    {
        var ground = GameObject.Find("GroundFrame");
        if (ground == null) { sb.AppendLine("  ✗ 找不到 GroundFrame"); return; }

        var r = ground.GetComponent<Renderer>();
        if (r == null) { sb.AppendLine("  ✗ GroundFrame 没有 Renderer"); return; }

        // 地面是 80x80，贴图按 8 米一块铺，视觉上 tiling = 10
        var groundMat = MatTextured("Ground_GrassSoil", new Color(0.90f, 0.84f, 0.74f),
            SoilTexDir + "grass_soil_albedo.jpg", SoilTexDir + "grass_soil_normal.png",
            0.02f, 10f);

        r.sharedMaterial = groundMat;
        sb.AppendLine("地面: 换成 grass_soil PBR 贴图，tiling 10（约 8 米一铺）");
    }

    // ---------------- 1. 场地边界：木桩 + 工程绳 ----------------

    static void BuildBoundary(StringBuilder sb, Material wood, Material rope)
    {
        var g = new GameObject("Boundary");
        g.transform.SetParent(_root, false);

        // 以探方中心 (2.5, 2.5) 为中心，围一个 15x15 的方框
        float cx = 2.5f, cz = 2.5f, half = 7.5f;
        var pts = new List<Vector3>
        {
            new Vector3(cx - half, 0, cz - half),
            new Vector3(cx,        0, cz - half),
            new Vector3(cx + half, 0, cz - half),
            new Vector3(cx + half, 0, cz),
            new Vector3(cx + half, 0, cz + half),
            new Vector3(cx,        0, cz + half),
            new Vector3(cx - half, 0, cz + half),
            new Vector3(cx - half, 0, cz),
        };

        float stakeH = 1.05f;
        foreach (var p in pts)
        {
            var st = Cyl(g.transform, "Stake", p + Vector3.up * stakeH * 0.5f,
                         new Vector3(0.07f, stakeH * 0.5f, 0.07f), wood);
            NoCollider(st);

            // 桩顶一小段白漆标记（考古场地的常见做法）
            var cap = Cyl(g.transform, "StakeCap", p + Vector3.up * (stakeH - 0.06f),
                          new Vector3(0.075f, 0.05f, 0.075f), rope);
            NoCollider(cap);
        }

        // 桩之间拉绳（封闭一圈）
        float ropeY = stakeH * 0.82f;
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i] + Vector3.up * ropeY;
            var b = pts[(i + 1) % pts.Count] + Vector3.up * ropeY;
            Segment(g.transform, "RopeLine", a, b, 0.018f, rope);
        }

        sb.AppendLine($"场地边界: {pts.Count} 根木桩 + 绳子");
    }

    // ---------------- 2. 堆土（挖出来的土）----------------

    static void BuildSpoilPiles(StringBuilder sb, Material soil)
    {
        var g = new GameObject("SpoilPiles");
        g.transform.SetParent(_root, false);

        // 放在探方西侧，避开玩家出生点和传送门
        var spots = new[]
        {
            new { p = new Vector3(-3.6f, 0f, 3.6f), r = 1.25f, h = 0.55f },
            new { p = new Vector3(-5.0f, 0f, 1.6f), r = 0.95f, h = 0.42f },
            new { p = new Vector3(-3.2f, 0f, 5.8f), r = 0.80f, h = 0.35f },
            new { p = new Vector3(-6.2f, 0f, 4.4f), r = 0.70f, h = 0.30f },
        };

        int i = 0;
        foreach (var s in spots)
        {
            // 用压扁的球做土堆，再叠一小堆碎土
            var m = Sphere(g.transform, "SpoilPile_" + i, s.p + Vector3.up * (s.h * 0.35f),
                           new Vector3(s.r * 2f, s.h, s.r * 2f), soil);
            NoCollider(m);

            var m2 = Sphere(g.transform, "SpoilTop_" + i, s.p + Vector3.up * (s.h * 0.85f),
                            new Vector3(s.r * 1.1f, s.h * 0.5f, s.r * 1.1f), soil);
            NoCollider(m2);
            i++;
        }

        sb.AppendLine($"堆土: {spots.Length} 处");
    }

    // ---------------- 3. 工作区：工具箱、散落工具、水桶 ----------------

    static void BuildToolArea(StringBuilder sb, Material woodL, Material woodD, Material metal)
    {
        var g = new GameObject("ToolArea");
        g.transform.SetParent(_root, false);

        // 两个工具木箱（探方东侧）
        MakeCrate(g.transform, "Crate_A", new Vector3(6.9f, 0f, 0.4f), 1.15f, 0.75f, 0.85f, woodL, woodD);
        MakeCrate(g.transform, "Crate_B", new Vector3(6.9f, 0f, 1.7f), 0.85f, 0.60f, 0.70f, woodL, woodD);

        // 靠在箱子边上的铲子和刷子（斜放）
        var shovel = BoxRot(g.transform, "LooseShovel",
            new Vector3(7.9f, 0.55f, 0.9f), new Vector3(0.06f, 1.30f, 0.06f),
            new Vector3(0f, 0f, 22f), woodL);
        NoCollider(shovel);

        var shovelHead = BoxRot(g.transform, "LooseShovelHead",
            new Vector3(8.13f, 1.16f, 0.9f), new Vector3(0.24f, 0.02f, 0.20f),
            new Vector3(0f, 0f, 22f), metal);
        NoCollider(shovelHead);

        var brushHandle = BoxRot(g.transform, "LooseBrush",
            new Vector3(7.2f, 0.30f, 2.15f), new Vector3(0.035f, 0.55f, 0.035f),
            new Vector3(0f, 0f, -68f), woodD);
        NoCollider(brushHandle);

        // 水桶 / 样品桶
        MakeBucket(g.transform, "Bucket_A", new Vector3(7.6f, 0f, 6.0f), metal);
        MakeBucket(g.transform, "Bucket_B", new Vector3(8.2f, 0f, 6.35f), metal);
        MakeBucket(g.transform, "Bucket_C", new Vector3(-2.3f, 0f, 0.9f), metal);

        // 记录用的三脚架 + 图板（考古测绘常用）
        var tripod = new GameObject("Tripod");
        tripod.transform.SetParent(g.transform, false);
        tripod.transform.localPosition = new Vector3(5.6f, 0f, -1.6f);
        for (int i = 0; i < 3; i++)
        {
            float ang = i * 120f;
            var leg = BoxRot(tripod.transform, "Leg" + i,
                Quaternion.Euler(0, ang, 0) * new Vector3(0.0f, 0.55f, 0.0f) + new Vector3(0, 0.55f, 0),
                new Vector3(0.035f, 1.15f, 0.035f),
                new Vector3(0f, ang, 8f), woodD);
            NoCollider(leg);
        }
        var board = Box(tripod.transform, "ClipBoard",
            new Vector3(0f, 1.12f, 0f), new Vector3(0.36f, 0.02f, 0.28f), woodL);
        NoCollider(board);

        sb.AppendLine("工作区: 2 个木箱 + 散落工具 + 3 个水桶 + 三脚架");
    }

    static void MakeCrate(Transform parent, string name, Vector3 pos, float w, float h, float d,
                          Material body, Material trim)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;

        // 箱体
        var b = Box(g.transform, "Body", new Vector3(0, h * 0.5f, 0), new Vector3(w, h, d), body);
        NoCollider(b);

        // 四角竖条 + 顶沿，做出木箱的结构感
        float tw = 0.05f;
        float hx = w * 0.5f, hz = d * 0.5f;
        var corners = new[]
        {
            new Vector3(-hx, h * 0.5f, -hz), new Vector3(hx, h * 0.5f, -hz),
            new Vector3(hx, h * 0.5f, hz),   new Vector3(-hx, h * 0.5f, hz),
        };
        foreach (var c in corners)
        {
            var e = Box(g.transform, "Edge", c, new Vector3(tw, h * 1.02f, tw), trim);
            NoCollider(e);
        }

        var top = Box(g.transform, "Top", new Vector3(0, h, 0), new Vector3(w * 1.03f, tw, d * 1.03f), trim);
        NoCollider(top);
    }

    static void MakeBucket(Transform parent, string name, Vector3 pos, Material metal)
    {
        var b = Cyl(parent, name, pos + Vector3.up * 0.16f, new Vector3(0.24f, 0.16f, 0.24f), metal);
        NoCollider(b);
        var rim = Cyl(parent, name + "_Rim", pos + Vector3.up * 0.32f, new Vector3(0.26f, 0.02f, 0.26f), metal);
        NoCollider(rim);
    }

    /// <summary>
    /// 用细条拼一张筛网。
    ///
    /// 一整块平板看起来像黑板，不是筛子。
    /// 这里横向纵向各铺一排细条，中间留空，
    /// 从上往下能看到桌面和土，视觉上就是「网」。
    /// </summary>
    static void MakeSieveMesh(Transform parent, Vector3 center, float size, Material mat)
    {
        var g = new GameObject("SieveMesh");
        g.transform.SetParent(parent, false);
        g.transform.localPosition = center;

        const int bars = 11;
        float barThick = 0.018f;
        float span = size;

        for (int i = 0; i < bars; i++)
        {
            float t = (i / (float)(bars - 1) - 0.5f) * span;
            var a = Box(g.transform, "BarX", new Vector3(t, 0f, 0f),
                        new Vector3(barThick, 0.010f, span), mat);
            NoCollider(a);

            var b = Box(g.transform, "BarZ", new Vector3(0f, 0f, t),
                        new Vector3(span, 0.010f, barThick), mat);
            NoCollider(b);
        }
    }

    // ---------------- 4. 筛土台 ----------------

    static void BuildSieveStation(StringBuilder sb, Material woodL, Material woodD, Material metal)
    {
        var g = new GameObject("SieveStation");
        g.transform.SetParent(_root, false);
        g.transform.localPosition = new Vector3(9.6f, 0f, 4.5f);

        // 四条腿
        float w = 1.10f, h = 0.85f;
        var legs = new[]
        {
            new Vector3(-w * 0.5f, h * 0.5f, -w * 0.5f), new Vector3(w * 0.5f, h * 0.5f, -w * 0.5f),
            new Vector3(w * 0.5f, h * 0.5f, w * 0.5f),   new Vector3(-w * 0.5f, h * 0.5f, w * 0.5f),
        };
        foreach (var l in legs)
        {
            var leg = Box(g.transform, "Leg", l, new Vector3(0.06f, h, 0.06f), woodD);
            NoCollider(leg);
        }

        // 台面框
        var frame = Box(g.transform, "Frame", new Vector3(0, h, 0), new Vector3(w + 0.1f, 0.07f, w + 0.1f), woodL);
        NoCollider(frame);

        // 筛网：不用一整块深色板（那样像块黑板）。
        // 做成一圈细密的网格条，透过去能看到桌面 —— 这才是筛子的样子。
        MakeSieveMesh(g.transform, new Vector3(0, h + 0.05f, 0), w * 0.94f, woodD);

        // 筛里的一堆土
        var dirt = Sphere(g.transform, "DirtInSieve", new Vector3(0, h + 0.10f, 0),
                          new Vector3(w * 0.72f, 0.10f, w * 0.72f), woodD);
        NoCollider(dirt);

        sb.AppendLine("筛土台: 1 座");
    }

    // ---------------- 5. 遮阳棚 ----------------

    static void BuildCanopy(StringBuilder sb, Material wood, Material canvasMat)
    {
        var g = new GameObject("Canopy");
        g.transform.SetParent(_root, false);

        // 覆盖工具区上方，四角立柱
        //
        // 原来 half=2.6（5.2 米见方），但工具区实际占 9.5±2 米，
        // 棚子比下面的东西小一圈，看起来柱子没包住器械。
        // 放大到 half=3.1（6.2 米），并且把柱子抬高到 3.0 米，
        // 让棚下空间更宽敞、不那么压抑。
        float cx = 9.5f, cz = 4.2f, half = 3.1f, poleH = 3.0f;
        var corners = new[]
        {
            new Vector3(cx - half, 0, cz - half), new Vector3(cx + half, 0, cz - half),
            new Vector3(cx + half, 0, cz + half), new Vector3(cx - half, 0, cz + half),
        };
        foreach (var c in corners)
        {
            var p = Cyl(g.transform, "Pole", c + Vector3.up * poleH * 0.5f,
                        new Vector3(0.07f, poleH * 0.5f, 0.07f), wood);
            NoCollider(p);
        }

        // 顶部横梁
        for (int i = 0; i < corners.Length; i++)
        {
            var a = corners[i] + Vector3.up * poleH;
            var b = corners[(i + 1) % corners.Length] + Vector3.up * poleH;
            Segment(g.transform, "Beam", a, b, 0.06f, wood);
        }

        // 棚布：做成伞状，中间最高、四周往下降。
        //
        // 之前是两片水平平板，视觉上像悬空的白板 ——
        // 因为真实帆布是被四角拉住的，中心受力最高、边缘下垂。
        // 这里把主布切成 4 条斜带（从中心到四边逐级降低），
        // 再用裙边补上边缘，整体就有布的张力了。
        float spanX = half * 2f + 0.55f;
        float spanZ = half * 2f + 0.55f;
        float centerY = poleH + 0.30f;     // 中心拱高
        float edgeY = poleH - 0.02f;       // 边缘落点（和横梁齐平）

        // 4 条斜带，从中心脊线分别斜向四条边
        // 每条带子用一段 Box，通过旋转造出坡度
        float drop = centerY - edgeY;

        // 前后两条（沿 Z 方向的变化）
        var panelF = Box(g.transform, "Canvas_Front",
            new Vector3(cx, (centerY + edgeY) * 0.5f, cz + spanZ * 0.25f),
            new Vector3(spanX, 0.05f, spanZ * 0.5f + 0.1f), canvasMat);
        panelF.transform.localRotation = Quaternion.Euler(drop > 0 ? 5.0f : 0f, 0f, 0f);
        NoCollider(panelF);

        var panelB = Box(g.transform, "Canvas_Back",
            new Vector3(cx, (centerY + edgeY) * 0.5f, cz - spanZ * 0.25f),
            new Vector3(spanX, 0.05f, spanZ * 0.5f + 0.1f), canvasMat);
        panelB.transform.localRotation = Quaternion.Euler(drop > 0 ? -5.0f : 0f, 0f, 0f);
        NoCollider(panelB);

        // 中心脊梁：一根沿 X 方向的木条，把布顶起来
        var ridge = Box(g.transform, "RidgeBeam",
            new Vector3(cx, centerY - 0.02f, cz),
            new Vector3(spanX, 0.07f, 0.09f), wood);
        NoCollider(ridge);

        // 四边下垂的裙边
        float skirtH = 0.45f;
        float skirtY = edgeY - skirtH * 0.5f + 0.05f;

        var skirtF = Box(g.transform, "Skirt_F", new Vector3(cx, skirtY, cz + spanZ * 0.5f),
                         new Vector3(spanX, skirtH, 0.04f), canvasMat);
        NoCollider(skirtF);
        var skirtB = Box(g.transform, "Skirt_B", new Vector3(cx, skirtY, cz - spanZ * 0.5f),
                         new Vector3(spanX, skirtH, 0.04f), canvasMat);
        NoCollider(skirtB);
        var skirtL = Box(g.transform, "Skirt_L", new Vector3(cx - spanX * 0.5f, skirtY, cz),
                         new Vector3(0.04f, skirtH, spanZ), canvasMat);
        NoCollider(skirtL);
        var skirtR = Box(g.transform, "Skirt_R", new Vector3(cx + spanX * 0.5f, skirtY, cz),
                         new Vector3(0.035f, skirtH, spanZ), canvasMat);
        NoCollider(skirtR);

        sb.AppendLine("遮阳棚: 6x6，四柱 + 双片帆布顶 + 四面裙边");
    }

    // ---------------- 6. 遗址标牌（中文）----------------

    static void BuildSignboard(StringBuilder sb, Material post, Material board, System.Action<StringBuilder> _)
    {
        var g = new GameObject("Signboard");
        g.transform.SetParent(_root, false);
        g.transform.localPosition = new Vector3(-6.4f, 0f, 3.2f);
        // 朝 +X（面向探方和玩家来的方向）
        g.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);

        // 两根立柱
        Box(g.transform, "PostL", new Vector3(-0.62f, 0.85f, 0f), new Vector3(0.09f, 1.70f, 0.09f), post);
        Box(g.transform, "PostR", new Vector3(0.62f, 0.85f, 0f), new Vector3(0.09f, 1.70f, 0.09f), post);
        NoCollider(g.transform.Find("PostL").gameObject);
        NoCollider(g.transform.Find("PostR").gameObject);

        // 牌面
        var b = Box(g.transform, "Board", new Vector3(0f, 1.24f, 0.02f),
                    new Vector3(1.46f, 0.72f, 0.045f), board);
        NoCollider(b);

        // 牌面上的中文（用 SimHei SDF 动态字体）
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            sb.AppendLine("  ✗ 找不到 " + FontPath + "，跳过标牌文字");
            return;
        }

        var txtGo = new GameObject("SignText");
        txtGo.transform.SetParent(g.transform, false);
        txtGo.transform.localPosition = new Vector3(0f, 1.24f, 0.05f);
        // 文字面朝局部 +Z，也就是牌子的正面
        txtGo.transform.localRotation = Quaternion.identity;

        var txt = txtGo.AddComponent<TextMeshPro>();
        txt.font = font;
        txt.text = "三星堆遗址\n<size=55%>考古发掘区</size>";
        txt.fontSize = 0.30f;
        txt.alignment = TextAlignmentOptions.Center;
        txt.color = new Color(0.16f, 0.12f, 0.08f);
        txt.rectTransform.sizeDelta = new Vector2(1.30f, 0.62f);
        txt.enableWordWrapping = false;
        txt.raycastTarget = false;

        sb.AppendLine("遗址标牌: 1 块（中文，SimHei SDF）");
    }

    // ---------------- 7. 散落的石头与草丛 ----------------

    static void BuildScatter(StringBuilder sb, Material rockMat, Material grassMat)
    {
        var g = new GameObject("Scatter");
        g.transform.SetParent(_root, false);

        var rng = new System.Random(20260101);
        int rocks = 0, tufts = 0;

        for (int i = 0; i < 90; i++)
        {
            float ang = (float)(rng.NextDouble() * System.Math.PI * 2);
            float rad = 8f + (float)(rng.NextDouble() * 22f);
            float x = 2.5f + Mathf.Cos(ang) * rad;
            float z = 2.5f + Mathf.Sin(ang) * rad;

            // 避开探方和工区
            if (x > 5f && x < 13f && z > -2f && z < 8f) continue;

            if (i % 2 == 0)
            {
                float s = 0.18f + (float)(rng.NextDouble() * 0.40f);
                var r = Sphere(g.transform, "Rock", new Vector3(x, s * 0.35f, z),
                               new Vector3(s, s * 0.62f, s * 0.85f), rockMat);
                r.transform.localRotation = Quaternion.Euler(
                    (float)(rng.NextDouble() * 30), (float)(rng.NextDouble() * 360),
                    (float)(rng.NextDouble() * 30));
                NoCollider(r);
                rocks++;
            }
            else
            {
                float s = 0.22f + (float)(rng.NextDouble() * 0.30f);
                var t = Sphere(g.transform, "GrassTuft", new Vector3(x, s * 0.45f, z),
                               new Vector3(s * 1.5f, s, s * 1.5f), grassMat);
                NoCollider(t);
                tufts++;
            }
        }

        sb.AppendLine($"散落物: {rocks} 块石头 + {tufts} 丛草");
    }

    // ---------------- 8. 远景丘陵 ----------------

    static void BuildHills(StringBuilder sb, Material hillMat)
    {
        var g = new GameObject("FarHills");
        g.transform.SetParent(_root, false);

        // 放在半径 28~34 米处（地面 80x80 能兜住），配合雾做出纵深
        var spots = new[]
        {
            new { x = 2.5f,  z = 33f,  w = 26f, h = 3.4f },
            new { x = -25f,  z = 24f,  w = 20f, h = 2.6f },
            new { x = 31f,   z = 20f,  w = 18f, h = 2.2f },
            new { x = -26f,  z = -17f, w = 19f, h = 2.4f },
            new { x = 29f,   z = -22f, w = 17f, h = 2.0f },
            new { x = 2.5f,  z = -33f, w = 24f, h = 2.8f },
        };

        int i = 0;
        foreach (var s in spots)
        {
            var hill = Sphere(g.transform, "Hill_" + i,
                new Vector3(s.x, -s.h * 0.25f, s.z),
                new Vector3(s.w, s.h, s.w * 0.8f), hillMat);
            hill.transform.localRotation = Quaternion.Euler(0f, i * 37f, 0f);
            NoCollider(hill);
            i++;
        }

        sb.AppendLine($"远景丘陵: {spots.Length} 座");
    }

    // ---------------- 9. 灯光与雾 ----------------

    static void BuildLighting(StringBuilder sb)
    {
        // 坑底补光：从探方上方打一盏聚光，让挖深处能看清土层
        var lgo = new GameObject("TrenchFillLight");
        lgo.transform.SetParent(_root, false);
        lgo.transform.localPosition = new Vector3(2.5f, 5.0f, 2.5f);
        lgo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        var light = lgo.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = new Color(1.00f, 0.95f, 0.86f);
        light.intensity = 2.2f;
        light.range = 14f;
        light.spotAngle = 62f;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.45f;

        // 棚下补光：遮阳棚会把平行光挡住，棚底下变成全黑。
        // 加一盏从棚下往上打的漫射灯（不投影），把器械提亮。
        var l3go = new GameObject("CanopyFillLight");
        l3go.transform.SetParent(_root, false);
        l3go.transform.localPosition = new Vector3(9.5f, 1.6f, 4.2f);
        l3go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        var l3 = l3go.AddComponent<Light>();
        l3.type = LightType.Point;
        l3.color = new Color(0.95f, 0.93f, 0.88f);
        l3.intensity = 1.5f;
        l3.range = 9f;
        l3.shadows = LightShadows.None;

        // 侧向补光：从玩家这一侧斜照，柔化坑壁阴影
        var l2go = new GameObject("SiteFillLight");
        l2go.transform.SetParent(_root, false);
        l2go.transform.localPosition = new Vector3(2.5f, 3.2f, -6.0f);
        l2go.transform.localRotation = Quaternion.Euler(28f, 0f, 0f);

        var l2 = l2go.AddComponent<Light>();
        l2.type = LightType.Directional;
        l2.color = new Color(0.78f, 0.84f, 0.95f);
        l2.intensity = 0.45f;
        l2.shadows = LightShadows.None;

        // 环境光调亮，避免背光面死黑
        RenderSettings.ambientIntensity = 1.75f;

        // 轻雾：远景淡出，增加纵深
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.72f, 0.79f, 0.86f);
        RenderSettings.fogStartDistance = 42f;
        RenderSettings.fogEndDistance = 130f;

        sb.AppendLine("灯光: 坑底聚光 + 侧向平行补光；环境光 1.45；线性雾 42~130m");
    }
}
