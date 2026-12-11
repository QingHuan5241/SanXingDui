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

    /// <summary>
    /// 用项目自带的 SanXingDui/VertexColorLit 做材质。
    /// 这个 shader 会把顶点色乘到贴图上，用来做「同一片地形上
    /// 不同区域换色调」这类过渡，Standard 做不到。
    /// </summary>
    static Material MatTexturedVC(string key, Color tint, string albedoPath, string normalPath,
                                  float smooth = 0.05f, float tiling = 1f)
    {
        if (_mats.TryGetValue(key, out var m)) return m;

        var path = MatDir + "/" + key + ".mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            var sh = Shader.Find("SanXingDui/VertexColorLit");
            if (sh == null) sh = Shader.Find("Standard");
            m = new Material(sh);
            AssetDatabase.CreateAsset(m, path);
        }

        if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        // 顶点色要完整生效，别让 AO 之类的把它压掉
        if (m.HasProperty("_AoStrength")) m.SetFloat("_AoStrength", 0f);

        var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
        if (albedo != null)
        {
            m.SetTexture("_MainTex", albedo);
            m.SetTextureScale("_MainTex", new Vector2(tiling, tiling));
        }

        var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        if (nrm != null && m.HasProperty("_BumpMap"))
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

        // 树干：用 heather 贴图（带树皮质感），压暗成褐色
        var trunkMat = MatTextured("Tree_Trunk", new Color(0.42f, 0.32f, 0.24f),
            SoilTexDir + "heather_albedo.jpg", SoilTexDir + "heather_normal.png",
            0.06f, 2.0f);

        // 树冠：用 mossy cliff 贴图，绿色带细节，比纯色球自然
        var crownMat = MatTextured("Tree_Crown", new Color(0.52f, 0.66f, 0.40f),
            SoilTexDir + "cliff_mossy_albedo.jpg", SoilTexDir + "cliff_mossy_normal.png",
            0.04f, 2.0f);

        // 远景丘陵：用 mossy cliff 贴图，但要走项目的顶点色着色器 ——
        // 地形环用顶点色做「近处褐土 → 远处青绿」的过渡，
        // Standard 不读顶点色，只有 SanXingDui/VertexColorLit 会读。
        var hillMat = MatTexturedVC("Hill_Terrain_VC", new Color(1f, 1f, 1f),
            SoilTexDir + "cliff_mossy_albedo.jpg", SoilTexDir + "cliff_mossy_normal.png",
            0.03f, 2.0f);

        sb.AppendLine("材质就绪: " + _mats.Count + " 个（其中 6 个带 PBR 贴图）");

        // ---- 地面：GroundFrame 原本是纯色 Standard，像一块灰板 ----
        ExpandGround(sb);

        // ---- 各部分 ----
        BuildBoundary(sb, woodDark, ropeMat);
        BuildSpoilPiles(sb, soilPile);
        BuildToolArea(sb, woodLight, woodDark, metal);
        BuildSieveStation(sb, woodLight, woodDark, metal);
        BuildCanopy(sb, woodLight, canvasMat);
        BuildSignboard(sb, woodDark, boardMat, sb0 => { });
        BuildScatter(sb, rock);
        BuildTrees(sb, trunkMat, crownMat);
        BuildHills(sb, hillMat);
        BuildLighting(sb);

        // ---- 收尾 ----
        EditorSceneManager.MarkAllScenesDirty();
        EditorSceneManager.SaveOpenScenes();
        sb.AppendLine();
        sb.AppendLine("环境构建完成，场景已保存");
        sb.AppendLine("Environment 下子物体数: " + _root.childCount);
    }

    /// <summary>
    /// 把 GroundFrame 的网格放大。
    ///
    /// 原来 GroundFrame 是 80x80，从中心到边缘只有 40 米。
    /// 但远景地形环要铺到 68 米、山脊在 95 米 ——
    /// 原来的地面根本兜不住，会露出一圈空白。
    ///
    /// 这里直接替换成 240x240 的平板（中心不变），
    /// 远到远超最外层的山脊，玩家怎么走都不会看到边界。
    /// 地面本身仍然用 grass_soil 贴图，按 8 米一铺。
    /// </summary>
    static void ExpandGround(StringBuilder sb)
    {
        var ground = GameObject.Find("GroundFrame");
        if (ground == null) { sb.AppendLine("  ✗ 找不到 GroundFrame"); return; }

        const float size = 240f;

        // 造一个只有顶面的平板（4 个顶点，2 个三角形）
        var verts = new List<Vector3>
        {
            new Vector3(-size * 0.5f, 0f, -size * 0.5f),
            new Vector3( size * 0.5f, 0f, -size * 0.5f),
            new Vector3( size * 0.5f, 0f,  size * 0.5f),
            new Vector3(-size * 0.5f, 0f,  size * 0.5f),
        };

        // UV 按米展开，tiling 在材质里控制
        var uvs = new List<Vector2>
        {
            new Vector2(0f, 0f), new Vector2(size, 0f),
            new Vector2(size, size), new Vector2(0f, size),
        };

        var tris = new List<int> { 0, 2, 1, 0, 3, 2 };

        // 关键：Mesh 必须存成资源文件！
        //
        // 直接 new Mesh() 赋给 MeshFilter.sharedMesh 只在内存里有效，
        // 保存场景时引用指向一个「无资产」的对象，重开工程后失效，
        // 网格退回原来的 80x80。之前地面一直没变大就是这个原因。
        var mesh = new Mesh();
        mesh.name = "GroundPlane_240";
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        mesh = SaveMeshAsset(mesh, "GroundPlane_240");

        var mf = ground.GetComponent<MeshFilter>();
        if (mf != null)
        {
            mf.sharedMesh = mesh;
            // 必须标脏，否则场景保存时不会把新的网格引用写进 .scene
            EditorUtility.SetDirty(mf);
        }

        // 网格已经换成 240x240，物体的 transform 缩放要归位，
        // 否则会和原来的缩放叠乘。
        ground.transform.position = new Vector3(2.5f, 0f, 2.5f);
        ground.transform.localScale = Vector3.one;

        var mc = ground.GetComponent<MeshCollider>();
        if (mc != null) mc.sharedMesh = mesh;

        // 地面材质：tiling 按米数算，240/8 = 30
        var groundMat = MatTextured("Ground_GrassSoil", new Color(0.90f, 0.84f, 0.74f),
            SoilTexDir + "grass_soil_albedo.jpg", SoilTexDir + "grass_soil_normal.png",
            0.02f, 30f);

        var r = ground.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = groundMat;

        sb.AppendLine($"地面: 扩大到 {size}x{size}，grass_soil 贴图 30 铺");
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

    /// <summary>
    /// 堆土。
    ///
    /// 原来用两个压扁的 Unity 球体叠加 —— 球面完全光滑、贴图被拉伸，
    /// 看起来像几个扁平的褐色甜甜圈，非常假。
    /// 真实挖出来的土是不规则的丘，边缘参差不齐。
    ///
    /// 这里改成程序化生成网格：
    ///   - 径向网格 + 多层噪声位移，轮廓不规则
    ///   - 高度用 pow 曲线，中间圆滑、边缘落到地面
    ///   - UV 按世界米数展开，贴图不会被拉伸
    ///   - 底部再散一些土块，打破过于干净的形状
    /// </summary>
    static void BuildSpoilPiles(StringBuilder sb, Material soil)
    {
        var g = new GameObject("SpoilPiles");
        g.transform.SetParent(_root, false);

        // 主土堆在探方西南侧，做成几个交叠的丘连成一片，
        // 比孤零零一个圆包更像「堆出来的土」。
        MakeSpoilMound(g.transform, "Heap_Main", new Vector3(-2.9f, 0f, 3.2f), 2.15f, 0.95f, 1101);
        MakeSpoilMound(g.transform, "Heap_B", new Vector3(-3.9f, 0f, 1.9f), 1.55f, 0.70f, 2203);
        MakeSpoilMound(g.transform, "Heap_C", new Vector3(-2.1f, 0f, 5.0f), 1.35f, 0.58f, 3307);

        // 一小堆单独的，位置偏一点，避免看起来排成一行
        MakeSpoilMound(g.transform, "Heap_Small", new Vector3(-4.3f, 0f, 4.9f), 0.92f, 0.36f, 4409);

        // 底部散落的小土块
        ScatterClods(g.transform, soil);

        sb.AppendLine("堆土: 4 座不规则土丘 + 底部碎土块");
    }

    static void MakeSpoilMound(Transform parent, string name, Vector3 pos, float radius, float height, int seed)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;

        var mesh = BuildMoundMesh(radius, height, seed, 44, 14);

        // Mesh 存成资源，否则场景保存后引用失效、土丘会消失
        mesh = SaveMeshAsset(mesh, "SpoilMound_" + name);

        go.AddComponent<MeshFilter>().sharedMesh = mesh;

        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = _mats["Soil_Spoil_Tex"];
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        mr.receiveShadows = true;

        // 土丘有碰撞，玩家走近不会穿进去
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
    }

    /// <summary>
    /// 把运行时生成的 Mesh 存成资源文件，并返回「资源上的那一个」。
    ///
    /// 不存成资源的话，场景里记录的只是一个内存对象的引用，
    /// 重开工程或重新导入后变成 null，物体直接不可见 ——
    /// 之前地面一直没变大、地形环会消失，都是这个原因。
    ///
    /// 注意不能先 DeleteAsset 再 CreateAsset：
    /// 删资源会让场景里已有的 MeshFilter 指向已销毁对象，
    /// 之后即使重新建同名资源也接不回去。
    /// 资源已存在时改成原地覆写顶点数据。
    /// </summary>
    static Mesh SaveMeshAsset(Mesh mesh, string assetName)
    {
        var path = "Assets/_Project/Art/Environment/" + assetName + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);

        if (existing == null)
        {
            mesh.name = assetName;
            AssetDatabase.CreateAsset(mesh, path);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        // 原地覆写：保留同一个资源对象和它的 GUID，
        // 场景里的引用才不会断。
        existing.Clear();
        existing.name = assetName;
        existing.SetVertices(mesh.vertices);
        existing.SetUVs(0, mesh.uv);
        if (mesh.colors != null && mesh.colors.Length == mesh.vertexCount)
            existing.SetColors(mesh.colors);
        if (mesh.normals != null && mesh.normals.Length == mesh.vertexCount)
            existing.SetNormals(mesh.normals);
        existing.SetTriangles(mesh.triangles, 0);
        existing.RecalculateNormals();
        existing.RecalculateTangents();
        existing.RecalculateBounds();
        EditorUtility.SetDirty(existing);
        AssetDatabase.SaveAssets();

        Object.DestroyImmediate(mesh);
        return existing;
    }

    /// <summary>
    /// 生成一个不规则土丘网格。
    ///
    /// 结构：中心点 + 若干同心环。
    ///   ring 0 是中心（最高）
    ///   ring / rings 从 0 到 1，越外圈越低
    ///
    /// 三个噪声来源：
    ///   1. 半径抖动 —— 边缘不是完美圆
    ///   2. 高度抖动 —— 表面有起伏
    ///   3. 轮廓 pow 曲线 —— 中间浑圆、边缘平缓落地
    /// </summary>
    static Mesh BuildMoundMesh(float radius, float height, int seed, int segments, int rings)
    {
        var rng = new System.Random(seed);
        float ox = (float)rng.NextDouble() * 500f;
        float oy = (float)rng.NextDouble() * 500f;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        // ---- 中心点 ----
        // 中心略微起伏，不要是个尖
        float cH = height * (0.88f + 0.24f * Mathf.PerlinNoise(ox, oy));
        verts.Add(new Vector3(0f, cH, 0f));
        uvs.Add(new Vector2(0f, 0f));

        // ---- 同心环 ----
        for (int ring = 1; ring <= rings; ring++)
        {
            float t = ring / (float)rings;

            for (int seg = 0; seg < segments; seg++)
            {
                float ang = seg / (float)segments * Mathf.PI * 2f;
                float cx = Mathf.Cos(ang);
                float cz = Mathf.Sin(ang);

                // 1) 半径抖动：让边缘不规则
                //    用两个不同频率的噪声叠，避免出现规则的波浪
                float n1 = Mathf.PerlinNoise(cx * 1.7f + ox, cz * 1.7f + oy);
                float n2 = Mathf.PerlinNoise(cx * 4.3f + ox + 31f, cz * 4.3f + oy + 17f);
                float rJitter = 0.80f + 0.30f * (n1 * 0.6f + n2 * 0.4f);

                float rr = radius * t * rJitter;

                // 2) 高度轮廓：pow 让顶部圆滑，边缘平缓
                float profile = Mathf.Pow(1f - t, 1.55f);
                float h = height * profile;

                // 3) 表面起伏：越靠外越明显（顶部已经很高，不需要太多）
                float n3 = Mathf.PerlinNoise(cx * 2.6f + ox + 91f, cz * 2.6f + oy + 53f);
                h += height * 0.22f * (n3 - 0.5f) * Mathf.Lerp(0.4f, 1.0f, t);

                // 最外圈压到地面以下一点，避免看到悬空的边
                if (ring == rings) h = -0.03f;

                float wx = cx * rr;
                float wz = cz * rr;
                verts.Add(new Vector3(wx, h, wz));

                // UV 用世界米数展开（每 2 米一铺），贴图不会拉伸
                uvs.Add(new Vector2(wx / 2.0f, wz / 2.0f));
            }
        }

        // ---- 三角形：中心扇形 ----
        for (int seg = 0; seg < segments; seg++)
        {
            int cur = 1 + seg;
            int next = 1 + (seg + 1) % segments;
            tris.Add(0); tris.Add(next); tris.Add(cur);
        }

        // ---- 三角形：环与环之间 ----
        for (int ring = 1; ring < rings; ring++)
        {
            int baseA = 1 + (ring - 1) * segments;
            int baseB = 1 + ring * segments;

            for (int seg = 0; seg < segments; seg++)
            {
                int s0 = seg;
                int s1 = (seg + 1) % segments;

                int a = baseA + s0;
                int b = baseA + s1;
                int c = baseB + s0;
                int d = baseB + s1;

                // 两个三角形拼一个四边形
                tris.Add(a); tris.Add(d); tris.Add(c);
                tris.Add(a); tris.Add(b); tris.Add(d);
            }
        }

        var mesh = new Mesh();
        mesh.name = "SpoilMound";
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);

        // 判断绕序：如果第一个三角形的法线朝下，整体反过来。
        // 这样不用手推缠绕方向，也不怕以后改顶点生成顺序。
        if (tris.Count >= 3)
        {
            var p0 = verts[tris[0]];
            var p1 = verts[tris[1]];
            var p2 = verts[tris[2]];
            var nrm = Vector3.Cross(p1 - p0, p2 - p0);
            if (nrm.y < 0f)
            {
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int tmp = tris[i + 1];
                    tris[i + 1] = tris[i + 2];
                    tris[i + 2] = tmp;
                }
                mesh.SetTriangles(tris, 0);
            }
        }

        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>土堆脚边散落的小土块，打破过于干净的轮廓。</summary>
    static void ScatterClods(Transform parent, Material soil)
    {
        var rng = new System.Random(7788);
        var g = new GameObject("Clods");
        g.transform.SetParent(parent, false);

        // 围着四个土丘的底边撒
        var centers = new[]
        {
            new { c = new Vector3(-2.9f, 0f, 3.2f), r = 2.0f },
            new { c = new Vector3(-3.9f, 0f, 1.9f), r = 1.5f },
            new { c = new Vector3(-2.1f, 0f, 5.0f), r = 1.3f },
            new { c = new Vector3(-4.3f, 0f, 4.9f), r = 0.9f },
        };

        foreach (var cc in centers)
        {
            int n = 7 + rng.Next(4);
            for (int i = 0; i < n; i++)
            {
                float ang = (float)(rng.NextDouble() * System.Math.PI * 2);
                float rad = cc.r * (0.82f + (float)rng.NextDouble() * 0.45f);
                float x = cc.c.x + Mathf.Cos(ang) * rad;
                float z = cc.c.z + Mathf.Sin(ang) * rad;

                float s = 0.10f + (float)rng.NextDouble() * 0.16f;

                // 土块用低多边形球，随机压扁 + 旋转，看起来像结块的土
                var clod = Sphere(g.transform, "Clod", new Vector3(x, s * 0.32f, z),
                                  new Vector3(s * 2f, s * 1.1f, s * 1.7f), soil);
                clod.transform.localRotation = Quaternion.Euler(
                    (float)(rng.NextDouble() * 40f) - 20f,
                    (float)(rng.NextDouble() * 360f),
                    (float)(rng.NextDouble() * 40f) - 20f);
                NoCollider(clod);
            }
        }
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

    // ---------------- 7. 散落的石头 ----------------

    /// <summary>
    /// 场地周围的散落物。
    ///
    /// 原来这里还会撒一些「草丛」球，现在草丛全部换成树了（见 BuildTrees）。
    /// 这里只留石头，并且石头可以撒在边界内外都行 ——
    /// 小石头出现在场地边缘很自然，不像树那样挡视线。
    /// </summary>
    static void BuildScatter(StringBuilder sb, Material rockMat)
    {
        var g = new GameObject("Scatter");
        g.transform.SetParent(_root, false);

        var rng = new System.Random(20260101);
        int rocks = 0;

        for (int i = 0; i < 90; i++)
        {
            float ang = (float)(rng.NextDouble() * System.Math.PI * 2);
            float rad = 8f + (float)(rng.NextDouble() * 22f);
            float x = 2.5f + Mathf.Cos(ang) * rad;
            float z = 2.5f + Mathf.Sin(ang) * rad;

            // 避开探方和工区
            if (x > 5f && x < 13f && z > -2f && z < 8f) continue;

            // 原来是隔一个出石头、隔一个出草丛，现在只要有石头的
            if (i % 2 != 0) continue;

            float s = 0.18f + (float)(rng.NextDouble() * 0.40f);
            var r = Sphere(g.transform, "Rock", new Vector3(x, s * 0.35f, z),
                           new Vector3(s, s * 0.62f, s * 0.85f), rockMat);
            r.transform.localRotation = Quaternion.Euler(
                (float)(rng.NextDouble() * 30), (float)(rng.NextDouble() * 360),
                (float)(rng.NextDouble() * 30));
            NoCollider(r);
            rocks++;
        }

        sb.AppendLine($"散落石头: {rocks} 块");
    }

    // ---------------- 7b. 场地周围的树 ----------------

    /// <summary>
    /// 场地周围的树。
    ///
    /// 原来的「草丛」是用压扁的绿色球体凑的，远看是一堆绿疙瘩。
    /// 换成真正有树干和树冠的树，场地才有「工地在一片林子边上」的感觉。
    ///
    /// 位置约束：必须落在 RopeLine 围出的矩形之外。
    /// 边界是以探方中心 (2.5, 2.5) 为心、半径 7.5 的方框，
    /// 也就是 x∈[-5, 10]、z∈[-5, 10]。树都种在这个框外面，
    /// 并且离绳线留出至少 1.5 米，避免树冠压到绳子上。
    ///
    /// 分布：按角度分扇区轮流放，保证四周都有树，
    /// 不会全挤在视线正前方那一侧。
    /// </summary>
    static void BuildTrees(StringBuilder sb, Material trunkMat, Material crownMat)
    {
        var g = new GameObject("Trees");
        g.transform.SetParent(_root, false);

        // 绳线围出的矩形
        const float cx = 2.5f, cz = 2.5f, half = 7.5f;
        const float margin = 1.5f;                 // 离绳子留的余量
        float bx0 = cx - half - margin, bx1 = cx + half + margin;
        float bz0 = cz - half - margin, bz1 = cz + half + margin;

        var rng = new System.Random(5150661);

        // 分 12 个扇区，每个扇区种 3 棵，
        // 这样四面八方都有树，不会都堆在一侧。
        const int sectors = 12;
        const int perSector = 3;
        int made = 0;

        for (int s = 0; s < sectors; s++)
        {
            float sectorCenter = s / (float)sectors * Mathf.PI * 2f;

            for (int k = 0; k < perSector; k++)
            {
                // 在扇区内抖动，避免排成规则的辐条
                float ang = sectorCenter + ((float)rng.NextDouble() - 0.5f) * (Mathf.PI * 2f / sectors) * 0.85f;

                bool placed = false;
                for (int tries = 0; tries < 40 && !placed; tries++)
                {
                    float rad = 12f + (float)(rng.NextDouble() * 21f);
                    float x = cx + Mathf.Cos(ang) * rad;
                    float z = cz + Mathf.Sin(ang) * rad;

                    // 必须在绳线矩形之外
                    if (x > bx0 && x < bx1 && z > bz0 && z < bz1) continue;

                    // 遮阳棚和工区那一侧留空，别挡视线
                    if (x > 5f && x < 15f && z > -3f && z < 9f) continue;

                    MakeTree(g.transform, new Vector3(x, 0f, z),
                             (float)rng.NextDouble(), trunkMat, crownMat, made);
                    made++;
                    placed = true;
                }
            }
        }

        sb.AppendLine($"树木: {made} 棵（12 个扇区均布，全部在 RopeLine 之外）");
    }

    /// <summary>
    /// 造一棵树：圆柱树干 + 多层错开的球冠。
    ///
    /// 单层球冠看起来像棒棒糖。这里用 4~5 个大小不一、
    /// 位置错开的球叠出树冠轮廓，再随机压扁，
    /// 远看就是不规则的树冠，而不是一个圆球。
    ///
    /// 树干略向内收（上细下粗），并做一点倾斜，避免全是笔直的杆子。
    /// </summary>
    static void MakeTree(Transform parent, Vector3 pos, float rnd, Material trunk, Material crown, int idx)
    {
        var t = new GameObject("Tree_" + idx);
        t.transform.SetParent(parent, false);
        t.transform.localPosition = pos;

        // 大小随机，但控制在一个合理区间，别出现巨树或蘑菇
        float h = 3.4f + rnd * 3.0f;             // 总高 3.4~6.4 米
        float trunkR = 0.12f + rnd * 0.11f;
        float trunkH = h * (0.40f + rnd * 0.12f);

        // 树干：两段，下粗上细
        var tk1 = Cyl(t.transform, "Trunk_Low",
            new Vector3(0f, trunkH * 0.28f, 0f),
            new Vector3(trunkR * 2f, trunkH * 0.28f, trunkR * 2f), trunk);
        NoCollider(tk1);

        var tk2 = Cyl(t.transform, "Trunk_High",
            new Vector3(0f, trunkH * 0.76f, 0f),
            new Vector3(trunkR * 1.5f, trunkH * 0.26f, trunkR * 1.5f), trunk);
        NoCollider(tk2);

        // 树冠：4~5 个球拼出不规则轮廓
        float crownR = 0.85f + rnd * 0.70f;
        float baseY = trunkH * 0.90f;

        int blobs = 4 + (rnd > 0.5f ? 1 : 0);
        for (int i = 0; i < blobs; i++)
        {
            // 用 rnd 派生出每颗球的参数，保证可复现
            float a = (i * 2.399963f + rnd * 6.28f);          // 黄金角，分布均匀
            float rr = crownR * (0.30f + 0.34f * ((i * 37 % 7) / 7f));

            float ox = Mathf.Cos(a) * rr;
            float oz = Mathf.Sin(a) * rr;
            float oy = crownR * (0.30f + 0.55f * ((i * 53 % 9) / 9f));

            float size = crownR * (1.05f + 0.55f * ((i * 29 % 6) / 6f));

            var b = Sphere(t.transform, "Crown_" + i,
                new Vector3(ox, baseY + oy, oz),
                new Vector3(size * (1.5f + 0.5f * rnd),
                            size * (1.1f + 0.3f * rnd),
                            size * (1.5f + 0.5f * rnd)),
                crown);
            b.transform.localRotation = Quaternion.Euler(
                (float)((i * 61) % 30) - 15f,
                (float)((i * 97) % 360),
                (float)((i * 43) % 30) - 15f);
            NoCollider(b);
        }

        // 树干半埋一点，避免悬空感
        t.transform.localPosition = pos + new Vector3(0f, -0.05f, 0f);
        t.transform.localRotation = Quaternion.Euler(
            ((rnd * 7f) % 3f) - 1.5f,          // 轻微前倾
            rnd * 360f,
            ((rnd * 13f) % 3f) - 1.5f);        // 轻微侧倾
    }

    // ---------------- 8. 远景地形 ----------------

    /// <summary>
    /// 远景。
    ///
    /// 之前是 6 个缩放球体排成半圈 —— 每个都是光溜溜的半球，
    /// 贴图被拉伸，看起来像绿色的肥皂泡。那不是「地形」，
    /// 只是把球拉扁了摆在那里。
    ///
    /// 真实场景的远景是两层：
    ///   1. 近处一圈地形环：连续升起的地面，把场地围起来，
    ///      有起伏但不是一个个独立物体
    ///   2. 远处山脊剪影：一条连续的、有高低起伏的长条，
    ///      配合雾看起来是远处的山
    ///
    /// 这里两层都程序化生成网格，不是图元拼的。
    /// </summary>
    static void BuildHills(StringBuilder sb, Material hillMat)
    {
        var g = new GameObject("FarTerrain");
        g.transform.SetParent(_root, false);

        BuildTerrainRing(g.transform, hillMat);
        BuildRidgeSilhouette(g.transform, hillMat);

        sb.AppendLine("远景: 地形环 + 山脊剪影（均为程序化网格）");
    }

    /// <summary>
    /// 地形环：一圈从地面缓慢升起的坡。
    ///
    /// 做法是从半径 inner 到 outer 的一圈环带网格，
    /// 高度随半径上升（越远越高），再叠两层噪声做出起伏。
    /// 关键点：
    ///   - 内圈高度为 0，和 GroundFrame 无缝衔接，不会看到接缝
    ///   - 高度用平滑曲线，不是直线上升，看起来像缓坡
    ///   - 噪声让坡面有起伏，不是完美的圆锥
    /// </summary>
    static void BuildTerrainRing(Transform parent, Material mat)
    {
        const float cx = 2.5f, cz = 2.5f;
        // 内圈从 24 米开始（场地边界才 7.5 米，留足缓冲），
        // 外圈 100 米 —— 配合 240x240 的地面完全兜得住。
        const float inner = 24f;
        const float outer = 100f;
        const int segs = 128;
        const int rings = 16;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var colors = new List<Color>();
        var tris = new List<int>();

        for (int ring = 0; ring <= rings; ring++)
        {
            float rt = ring / (float)rings;
            float radius = Mathf.Lerp(inner, outer, rt);

            // 高度曲线：从 0 平滑升到最大
            float baseH = Mathf.Pow(rt, 1.7f) * 15f;

            for (int seg = 0; seg <= segs; seg++)
            {
                float ang = seg / (float)segs * Mathf.PI * 2f;
                float cs = Mathf.Cos(ang);
                float sn = Mathf.Sin(ang);

                float n1 = Mathf.PerlinNoise(cs * 1.6f + 11.3f, sn * 1.6f + 7.9f);
                float n2 = Mathf.PerlinNoise(cs * 5.2f + 41.7f, sn * 5.2f + 23.1f);
                float n3 = Mathf.PerlinNoise(cs * 2.9f + 71.1f, sn * 2.9f + 83.7f);

                float relief = Mathf.Lerp(0f, 8f, rt);
                float h = baseH + (n1 - 0.5f) * relief * 1.5f
                                + (n2 - 0.5f) * relief * 0.45f;

                // 内圈强制贴地，和 GroundFrame 严丝合缝
                if (ring == 0) h = 0f;

                float x = cx + cs * radius;
                float z = cz + sn * radius;

                verts.Add(new Vector3(x, h, z));
                uvs.Add(new Vector2(x / 12f, z / 12f));

                // 顶点色：内圈和地面同色（褐土），
                // 往外逐渐过渡到带草的青绿，远处最绿。
                // 这样内圈接缝处颜色和 GroundFrame 一致，
                // 不会出现一条突兀的分界线。
                Color soilCol = new Color(0.90f, 0.84f, 0.74f);   // 和地面 tint 一致
                Color grassCol = new Color(0.62f, 0.74f, 0.52f);  // 带草的青绿
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rt / 0.45f));
                Color vc = Color.Lerp(soilCol, grassCol, blend);

                // 噪声再微调一下，避免整片颜色完全均匀
                float tint = 0.94f + 0.12f * n3;
                vc.r *= tint; vc.g *= tint; vc.b *= tint;
                vc.a = 1f;

                colors.Add(vc);
            }
        }

        int stride = segs + 1;
        for (int ring = 0; ring < rings; ring++)
        {
            for (int seg = 0; seg < segs; seg++)
            {
                int a = ring * stride + seg;
                int b = a + 1;
                int c = (ring + 1) * stride + seg;
                int d = c + 1;

                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }

        var mesh = new Mesh();
        mesh.name = "TerrainRing";
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colors);
        mesh.SetTriangles(tris, 0);
        FixWinding(mesh, verts, tris);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        var go = new GameObject("TerrainRing");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = SaveMeshAsset(mesh, "TerrainRing_Mesh");
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    /// <summary>
    /// 山脊剪影：在地形环之外再放一圈更远的、更高的起伏带。
    ///
    /// 只有正面朝向场地的那一面（不做背面），
    /// 配合雾就能看出「远处有山」的层次。
    /// 高度比地形环更高，但因为没有背面，
    /// 玩家不会走到它后面看到穿帮。
    /// </summary>
    static void BuildRidgeSilhouette(Transform parent, Material mat)
    {
        const float cx = 2.5f, cz = 2.5f;
        const float radius = 95f;
        const int segs = 120;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        // 一条竖带：底边在地上，顶边是起伏的山脊线
        for (int seg = 0; seg <= segs; seg++)
        {
            float ang = seg / (float)segs * Mathf.PI * 2f;
            float cs = Mathf.Cos(ang);
            float sn = Mathf.Sin(ang);

            float x = cx + cs * radius;
            float z = cz + sn * radius;

            // 山脊高度：三层噪声叠加，做出连绵起伏
            float n1 = Mathf.PerlinNoise(cs * 2.1f + 3.3f, sn * 2.1f + 8.7f);
            float n2 = Mathf.PerlinNoise(cs * 4.7f + 19.1f, sn * 4.7f + 27.3f);
            float n3 = Mathf.PerlinNoise(cs * 0.9f + 51.7f, sn * 0.9f + 61.1f);

            float ridgeH = 22f + n1 * 26f + n2 * 9f + n3 * 14f;

            // 底边
            verts.Add(new Vector3(x, -2f, z));
            uvs.Add(new Vector2(seg / (float)segs * 18f, 0f));

            // 顶边
            verts.Add(new Vector3(x, ridgeH, z));
            uvs.Add(new Vector2(seg / (float)segs * 18f, 1f));
        }

        for (int seg = 0; seg < segs; seg++)
        {
            int b0 = seg * 2;
            int t0 = b0 + 1;
            int b1 = b0 + 2;
            int t1 = b0 + 3;

            // 只朝内（朝向场地中心），按顺序给出三角形
            tris.Add(b0); tris.Add(t0); tris.Add(b1);
            tris.Add(b1); tris.Add(t0); tris.Add(t1);
        }

        var mesh = new Mesh();
        mesh.name = "RidgeSilhouette";
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var go = new GameObject("RidgeSilhouette");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = SaveMeshAsset(mesh, "RidgeSilhouette_Mesh");

        var mr = go.AddComponent<MeshRenderer>();
        // 山脊用偏蓝的暗色，配合雾色，让远处显得更远
        var ridgeMat = Mat("Ridge_Far", new Color(0.42f, 0.50f, 0.56f), 0.02f);
        mr.sharedMaterial = ridgeMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    /// <summary>
    /// 修正三角形绕序，保证法线朝上。
    /// 手写面索引很容易搞反，这里用第一个面的法线自动判断并统一翻转。
    /// </summary>
    static void FixWinding(Mesh mesh, List<Vector3> verts, List<int> tris)
    {
        if (tris.Count < 3) return;

        var p0 = verts[tris[0]];
        var p1 = verts[tris[1]];
        var p2 = verts[tris[2]];
        var nrm = Vector3.Cross(p1 - p0, p2 - p0);

        if (nrm.y < 0f)
        {
            for (int i = 0; i < tris.Count; i += 3)
            {
                int tmp = tris[i + 1];
                tris[i + 1] = tris[i + 2];
                tris[i + 2] = tmp;
            }
            mesh.SetTriangles(tris, 0);
        }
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
