using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SanXingDui.Dig;

namespace SanXingDui.EditorTools
{
    /// <summary>
    /// 生成三层土：表土 / 文化层 / 生土。
    ///
    /// 分层
    ///   表土     0     ~ -0.2    grass_soil   灰褐
    ///   文化层  -0.2   ~ -0.8    sand_rocks   黄褐（文物埋在这层）
    ///   生土    -0.8   ~ -1.5    pebbles      浅灰褐
    ///
    /// 生土为什么不用 rock_jagged
    ///   那张图带大片绿色苔藓。0.8 米以下的生土出现绿色不合理，
    ///   学生会读成植被。pebbles 是均匀的灰褐细砂含小石子，
    ///   没有植被、颗粒一致，才是「未扰动的原生土」该有的样子。
    ///
    /// 为什么每层一个 SoilLayer 对象
    ///   挖掘就是「压低高度场」。一个 SoilLayer 只有一张高度场，
    ///   没法在同一块地里表现「上面已经挖到 -0.3、旁边还没动」的多层状态。
    ///   叠三个 SoilLayer，挖穿一层后不生成三角形，自然露出下一层。
    ///
    /// 贴图通过 layerMaterial 之外的 albedoTexture / normalTexture 传，
    /// 材质由 SoilLayer 自己生成（因为它要按顶点色染保护土）。
    ///
    /// 菜单：工具/考古/重建三层土
    /// </summary>
    public static class BuildSoilLayers
    {
        const string TexDir = "Assets/_Project/Art/Textures/Soil/";

        // 各层配置
        static readonly (string name, string albedo, string normal, float top, float bottom, Color color)[] Layers =
        {
            ("SoilLayer_Top",       "grass_soil",  "grass_soil_normal",   0.0f, -0.2f, new Color(1.35f, 1.15f, 0.88f)),
            ("SoilLayer_Cultural",  "sand_rocks",  "sand_rocks_normal",  -0.2f, -0.8f, new Color(1.10f, 0.92f, 0.66f)),
            ("SoilLayer_Subsoil",   "pebbles",     "pebbles_normal",     -0.8f, -1.5f, new Color(1.70f, 1.55f, 1.28f)),
        };

        [MenuItem("工具/考古/重建三层土")]
        public static void Build()
        {
            var scene = SceneManager.GetActiveScene();

            var trench = GameObject.Find("Trench");
            if (trench == null) { Debug.LogWarning("[三层土] 没找到 Trench"); return; }

            // 旧的三层先清掉（保留 TrenchGenerator 自己生成的东西）
            foreach (var n in new[] { "SoilLayer_Top", "SoilLayer_Cultural", "SoilLayer_Subsoil" })
            {
                var t = trench.transform.Find(n);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }

            foreach (var cfg in Layers)
            {
                var go = new GameObject(cfg.name);
                go.transform.SetParent(trench.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                go.AddComponent<MeshFilter>();
                go.AddComponent<MeshRenderer>();

                var soil = go.AddComponent<SoilLayer>();
                soil.resolution = 81;
                soil.worldSize = 4f;
                soil.topY = cfg.top;
                soil.bottomY = cfg.bottom;
                soil.layerColor = cfg.color;
                soil.sideWallColor = cfg.color * 0.78f;
                soil.protectSoilColor = new Color(0.16f, 0.10f, 0.07f);
                soil.generateSkirt = true;
                soil.generateCollider = true;
                soil.textureTiling = 2f;

                // 贴图
                // 命名规则：<名字>_albedo.jpg / <名字>_normal.png
                soil.albedoTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + cfg.albedo + "_albedo.jpg");
                soil.normalTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + cfg.normal + "_normal.png");

                if (soil.albedoTexture == null)
                    Debug.LogWarning($"[三层土] 找不到底色图 {cfg.albedo}");
                if (soil.normalTexture == null)
                    Debug.LogWarning($"[三层土] 找不到法线图 {cfg.normal}");

                soil.Build();

                Debug.Log($"[三层土] {cfg.name}  {cfg.top:F2} ~ {cfg.bottom:F2}  " +
                          $"颜色={cfg.color}  贴图={(soil.albedoTexture != null ? cfg.albedo : "无")}");
            }

            // 文物放进文化层范围：当前 -0.16 ~ -0.26，比文化层顶 -0.2 略高一点，
            // 往下压到 -0.30 ~ -0.45 之间，保证整件都在文化层里
            AdjustArtifacts();

            // 收掉旧的两块填充物（生土底座和隔梁仍是整块实体，见下方说明）
            var gen = trench.GetComponent<TrenchGenerator>();
            if (gen != null)
            {
                // 有 SoilLayer 之后可挖层由土层负责，占位块要关掉
                gen.generateDigAreaPlaceholder = false;
                gen.generateSubsoilBase = false;
            }

            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scene.path);
        }

        static void AdjustArtifacts()
        {
            var arts = Object.FindObjectsOfType<Artifact>();
            foreach (var a in arts)
            {
                var p = a.transform.position;
                // 统一压到文化层中部（-0.30 ~ -0.45），保留原有 XZ 分布
                if (p.y > -0.28f) p.y = -0.34f;
                a.transform.position = p;
            }
            Debug.Log($"[三层土] 已把 {arts.Length} 件文物放入文化层");
        }
    }
}
