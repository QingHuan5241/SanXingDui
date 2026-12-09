#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using ArchaeologyMuseum;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ArchaeologyMuseum.Editor
{
    public static class MuseumSceneBuilder
    {
        const string Root = "Assets/_Project";
        const string DataRoot = Root + "/Data/Hall";
        const string MaterialRoot = Root + "/Art/Hall/Materials";
        const string ModelRoot = Root + "/Art/Hall/Models";
        const string FloorTextureRoot = Root + "/Art/Hall/Textures/old_wooden_floor_01_4k/textures";
        const string EnvTextureRoot = Root + "/Art/Hall/Textures/Environment";
        const string ScenePath = Root + "/Scenes/05_Hall.unity";

        const float GalleryWallHeight = 5f;
        const float GalleryWallThickness = 0.3f;

        const float PedestalWidth = 1.3f;
        const float PedestalHeight = 0.9f;
        const float PedestalDepth = 1.3f;
        const float DefaultCoverWidth = 1.12f;
        const float DefaultCoverDepth = 1.12f;
        const float DefaultCoverHeight = 1.05f;
        const float GlassThickness = 0.018f;
        const float FrameThickness = 0.028f;

        readonly struct ExhibitSpec
        {
            public readonly string ObjectName;
            public readonly string DataFileName;
            public readonly string ExhibitId;
            public readonly string DisplayName;
            public readonly string Period;
            public readonly string Description;
            public readonly string ModelAssetPath;
            public readonly Vector3 PedestalXZ;
            public readonly float MaxDisplayHeight;
            public readonly float MaxFootprint;
            public readonly float YawOffset;

            public ExhibitSpec(
                string objectName,
                string dataFileName,
                string exhibitId,
                string displayName,
                string period,
                string description,
                string modelAssetPath,
                Vector3 pedestalXZ,
                float maxDisplayHeight,
                float maxFootprint,
                float yawOffset = 180f)
            {
                ObjectName = objectName;
                DataFileName = dataFileName;
                ExhibitId = exhibitId;
                DisplayName = displayName;
                Period = period;
                Description = description;
                ModelAssetPath = modelAssetPath;
                PedestalXZ = pedestalXZ;
                MaxDisplayHeight = maxDisplayHeight;
                MaxFootprint = maxFootprint;
                YawOffset = yawOffset;
            }
        }

        static readonly ExhibitSpec[] GalleryExhibits =
        {
            new ExhibitSpec(
                "Exhibit Pottery Bottle",
                "PotteryBottle",
                "EXH-BOTTLE-001",
                "古蜀陶瓶",
                "三星堆文化",
                "三星堆遗址出土典型陶器器型，器身线条古朴规整，展现了古蜀先民成熟的制陶技艺与日常礼俗文化。",
                ModelRoot + "/bottle.fbx",
                new Vector3(-3.8f, 0f, 4.2f),
                0.68f,
                0.68f),
            new ExhibitSpec(
                "Exhibit Bronze Mask",
                "BronzeMask",
                "EXH-MASK-001",
                "青铜纵目面具",
                "三星堆文化",
                "三星堆最具代表性的青铜祭祀面具之一，双目突出、双耳外展，体现古蜀先民独特的神权崇拜与高超铸造工艺。",
                ModelRoot + "/mask(1).fbx",
                new Vector3(0f, 0f, 4.2f),
                0.70f,
                0.80f),
            new ExhibitSpec(
                "Exhibit Golden Mask",
                "GoldenMask",
                "EXH-GOLDMASK-001",
                "金面具",
                "三星堆文化",
                "采用黄金锤揲工艺制成的面具，通常覆于青铜人头像面部，象征三星堆祭祀体系中至高尊贵的礼制地位。",
                ModelRoot + "/golden mask(1).fbx",
                new Vector3(3.8f, 0f, 4.2f),
                0.68f,
                0.75f),
            new ExhibitSpec(
                "Exhibit Bronze Figure",
                "BronzeFigure",
                "EXH-FIGURE-001",
                "青铜人像",
                "三星堆文化",
                "造型庄严肃穆的古蜀青铜人物造像，面部与服饰特征鲜明，反映了三星堆时期独特的宗教仪式与雕塑艺术。",
                ModelRoot + "/people(1).fbx",
                new Vector3(-3.8f, 0f, 9.0f),
                0.82f,
                0.72f),
            new ExhibitSpec(
                "Exhibit Standing Figure",
                "StandingFigure",
                "EXH-TALLFIGURE-001",
                "青铜大立人像",
                "三星堆文化",
                "戴冠着华服的立姿青铜人物像，体态修长威严，双手作环握状，被视为古蜀大祭司或王者形象的杰出代表。",
                ModelRoot + "/tall people(1).fbx",
                new Vector3(0f, 0f, 9.0f),
                0.96f,
                0.75f),
            new ExhibitSpec(
                "Exhibit Sacred Tree",
                "SacredTree",
                "EXH-TREE-001",
                "青铜神树",
                "三星堆文化",
                "古蜀神话中沟通天地的神圣之树，枝干舒展、造型奇谲宏伟，展现了三星堆先民瑰丽的宇宙观与冶铸巅峰。",
                ModelRoot + "/tree.fbx",
                new Vector3(3.8f, 0f, 9.0f),
                0.98f,
                0.85f)
        };

        [MenuItem("Archaeology Museum/Add Glass Covers To Current Scene")]
        public static void AddGlassCoversToCurrentScene()
        {
            EnsureFolder(Root);
            EnsureFolder(MaterialRoot);

            var activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                Debug.LogWarning("[Museum] No valid active scene found.");
                return;
            }

            EnsureXRInteractionManager();

            var exhibits = Object.FindObjectsOfType<MuseumExhibit>(true);
            if (exhibits == null || exhibits.Length == 0)
            {
                Debug.LogWarning("[Museum] No MuseumExhibit found in the active scene.");
                return;
            }

            var glassMaterial = CreateGlassMaterial("Museum Glass Cover");
            var frameMaterial = CreateFrameMaterial("Museum Glass Frame");

            var createdCount = 0;
            foreach (var exhibit in exhibits)
            {
                if (exhibit == null)
                    continue;

                var pedestal = FindPedestalForExhibit(exhibit);
                var cover = CreateOrReplaceDisplayCaseCover(
                    exhibit.name,
                    pedestal,
                    exhibit,
                    glassMaterial,
                    frameMaterial);

                if (cover != null)
                    createdCount++;
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(activeScene.path))
                EditorSceneManager.SaveScene(activeScene);

            Debug.Log($"[Museum] Added/updated {createdCount} grabbable glass display cover(s) in {activeScene.name}.");
        }

        [MenuItem("Archaeology Museum/Upgrade Exhibits For Grab & Rotate")]
        public static void UpgradeExhibitsForGrabAndRotateInCurrentScene()
        {
            var activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                Debug.LogWarning("[Museum] No valid active scene found.");
                return;
            }

            EnsureXRInteractionManager();

            var exhibits = Object.FindObjectsOfType<MuseumExhibit>(true);
            if (exhibits == null || exhibits.Length == 0)
            {
                Debug.LogWarning("[Museum] No MuseumExhibit found in the active scene.");
                return;
            }

            var upgradedCount = 0;
            foreach (var exhibit in exhibits)
            {
                if (exhibit == null)
                    continue;

                var pedestal = FindPedestalForExhibit(exhibit);
                UpgradeExhibitForGrabAndRotate(exhibit, pedestal);
                upgradedCount++;
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(activeScene.path))
                EditorSceneManager.SaveScene(activeScene);

            Debug.Log($"[Museum] Upgraded {upgradedCount} exhibit(s) for VR grab & 360° inspect rotation in {activeScene.name}.");
        }

        [MenuItem("Archaeology Museum/Enclose Gallery & Apply Surface Textures")]
        public static void EncloseGalleryAndApplyTexturesMenu()
        {
            EnsureFolder(Root);
            EnsureFolder(MaterialRoot);

            var activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                Debug.LogWarning("[Museum] No valid active scene found.");
                return;
            }

            CreateOrUpdateGallerySurfaceMaterials(
                out var floorMaterial,
                out var wallMaterial,
                out var ceilingMaterial,
                out var lightStripMaterial);

            EncloseGalleryInScene(floorMaterial, wallMaterial, ceilingMaterial, lightStripMaterial);

            EditorSceneManager.MarkSceneDirty(activeScene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (!string.IsNullOrEmpty(activeScene.path))
                EditorSceneManager.SaveScene(activeScene);

            Debug.Log($"[Museum] Enclosed gallery (front wall + ceiling + light strips) and applied PBR textures to floor, walls, and ceiling in {activeScene.name}.");
            EditorUtility.DisplayDialog(
                "展厅封闭与贴图应用完成",
                "已为当前场景补齐前墙、天花板、四周防穿墙碰撞体与展馆顶灯灯带，并已将 4K 古典木地板 PBR 贴图（含法线、AO 与光滑度）及墙壁/天花板纹理材质应用完成并保存场景。",
                "确定");
        }

        [MenuItem("Archaeology Museum/Add Gallery Boundary Colliders")]
        public static void AddGalleryBoundaryCollidersMenu()
        {
            var activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                Debug.LogWarning("[Museum] No valid active scene found.");
                return;
            }

            var floorBounds = GetGalleryFloorBounds();
            EnsureGalleryBoundaryColliders(floorBounds);

            EditorSceneManager.MarkSceneDirty(activeScene);
            if (!string.IsNullOrEmpty(activeScene.path))
                EditorSceneManager.SaveScene(activeScene);

            Debug.Log($"[Museum] Added 4-sided boundary colliders and VR player boundary guard in {activeScene.name}.");
            EditorUtility.DisplayDialog(
                "四周碰撞体添加完成",
                "已在展厅四周添加加厚无缝碰撞体（前后左右 4 面墙体 + VR 头部防穿墙边界保护），玩家移动、瞬移与探头均无法穿出展厅。",
                "确定");
        }

        [MenuItem("Archaeology Museum/Build Museum Scene")]
        public static void BuildMuseumScene()
        {
            EnsureFolder(Root);
            EnsureFolder(DataRoot);
            EnsureFolder(MaterialRoot);

            if (!AssetDatabase.IsValidFolder(ModelRoot + "/Extracted"))
                MuseumModelTextureFixer.FixAllMoxingModels(showDialog: false);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "MuseumScene";

            CreateLighting();
            CreateFloorAndWalls();
            EnsureXRInteractionManager();
            EnsureEventSystem();
            CreateXROrigin();
            CreateXRInteractionSimulator();
            CreateMuseumSystem();
            CreateGalleryZone();

            var pedestalMaterial = CreateMaterial("Museum Pedestal", new Color(0.07f, 0.08f, 0.1f));
            var glassMaterial = CreateGlassMaterial("Museum Glass Cover");
            var frameMaterial = CreateFrameMaterial("Museum Glass Frame");

            foreach (var spec in GalleryExhibits)
            {
                var data = CreateExhibitData(
                    spec.ExhibitId,
                    spec.DisplayName,
                    spec.Period,
                    spec.Description,
                    spec.DataFileName);

                CreateModelExhibit(spec, data, pedestalMaterial, glassMaterial, frameMaterial);
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Debug.Log($"[Museum] Built 6-exhibit SanXingDui gallery scene at {ScenePath}");
        }


        static void CreateLighting()
        {
            var lightObject = new GameObject("Museum Directional Light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.color = new Color(1f, 0.95f, 0.86f);
            lightObject.transform.rotation = Quaternion.Euler(48f, -30f, 0f);

            var frontFillObject = new GameObject("Museum Fill Light Front");
            var frontFill = frontFillObject.AddComponent<Light>();
            frontFill.type = LightType.Point;
            frontFill.range = 14f;
            frontFill.intensity = 5.5f;
            frontFill.color = new Color(0.86f, 0.91f, 1f);
            frontFillObject.transform.position = new Vector3(0f, 3.8f, 4.2f);

            var backFillObject = new GameObject("Museum Fill Light Back");
            var backFill = backFillObject.AddComponent<Light>();
            backFill.type = LightType.Point;
            backFill.range = 14f;
            backFill.intensity = 5.5f;
            backFill.color = new Color(1f, 0.94f, 0.84f);
            backFillObject.transform.position = new Vector3(0f, 3.8f, 9.0f);
        }

        static void CreateFloorAndWalls()
        {
            CreateOrUpdateGallerySurfaceMaterials(
                out var floorMaterial,
                out var wallMaterial,
                out var ceilingMaterial,
                out var lightStripMaterial);

            var floor = CreatePrimitive("Museum Floor", PrimitiveType.Cube, new Vector3(0f, -0.15f, 6f), new Vector3(16f, 0.3f, 16f), floorMaterial);
            floor.isStatic = true;

            EncloseGalleryInScene(floorMaterial, wallMaterial, ceilingMaterial, lightStripMaterial);

            var entryMarker = CreatePrimitive("Gallery Entry Marker", PrimitiveType.Cube, new Vector3(0f, 0.01f, 1.2f), new Vector3(4f, 0.03f, 0.08f), CreateMaterial("Entry Marker", new Color(0.8f, 0.54f, 0.18f)));
            entryMarker.isStatic = true;
        }

        static void EncloseGalleryInScene(
            Material floorMaterial,
            Material wallMaterial,
            Material ceilingMaterial,
            Material lightStripMaterial)
        {
            var floor = GameObject.Find("Museum Floor");
            if (floor == null)
            {
                floor = CreatePrimitive("Museum Floor", PrimitiveType.Cube, new Vector3(0f, -0.15f, 6f), new Vector3(16f, 0.3f, 16f), floorMaterial);
                floor.isStatic = true;
            }
            else
            {
                AssignSharedMaterial(floor, floorMaterial);
            }

            var floorBounds = new Bounds(new Vector3(0f, -0.15f, 6f), new Vector3(16f, 0.3f, 16f));
            var floorRenderer = floor.GetComponent<Renderer>();
            if (floorRenderer != null)
                floorBounds = floorRenderer.bounds;

            var floorTopY = floorBounds.max.y;
            var centerX = floorBounds.center.x;
            var centerZ = floorBounds.center.z;
            var sizeX = floorBounds.size.x;
            var sizeZ = floorBounds.size.z;
            var wallCenterY = floorTopY + GalleryWallHeight * 0.5f;

            CreateOrUpdateSurfaceBox(
                "Gallery Back Wall",
                new Vector3(centerX, wallCenterY, floorBounds.max.z),
                new Vector3(sizeX + GalleryWallThickness, GalleryWallHeight, GalleryWallThickness),
                wallMaterial,
                castShadows: true);

            CreateOrUpdateSurfaceBox(
                "Gallery Front Wall",
                new Vector3(centerX, wallCenterY, floorBounds.min.z),
                new Vector3(sizeX + GalleryWallThickness, GalleryWallHeight, GalleryWallThickness),
                wallMaterial,
                castShadows: true);

            CreateOrUpdateSurfaceBox(
                "Gallery Left Wall",
                new Vector3(floorBounds.min.x, wallCenterY, centerZ),
                new Vector3(GalleryWallThickness, GalleryWallHeight, sizeZ + GalleryWallThickness),
                wallMaterial,
                castShadows: true);

            CreateOrUpdateSurfaceBox(
                "Gallery Right Wall",
                new Vector3(floorBounds.max.x, wallCenterY, centerZ),
                new Vector3(GalleryWallThickness, GalleryWallHeight, sizeZ + GalleryWallThickness),
                wallMaterial,
                castShadows: true);

            // Ceiling closes the gallery from above; disable shadow casting so directional light still illuminates exhibits cleanly
            CreateOrUpdateSurfaceBox(
                "Gallery Ceiling",
                new Vector3(centerX, floorTopY + GalleryWallHeight + GalleryWallThickness * 0.5f, centerZ),
                new Vector3(sizeX + GalleryWallThickness * 2f, GalleryWallThickness, sizeZ + GalleryWallThickness * 2f),
                ceilingMaterial,
                castShadows: false);

            // Subtle architectural ceiling light strips above front & back exhibit rows
            var stripWidth = Mathf.Max(4f, sizeX - 5.5f);
            var stripY = floorTopY + GalleryWallHeight - 0.04f;
            var frontZ = Mathf.Lerp(floorBounds.min.z, floorBounds.max.z, 0.39f);
            var backZ = Mathf.Lerp(floorBounds.min.z, floorBounds.max.z, 0.69f);

            CreateOrUpdateSurfaceBox(
                "Gallery Ceiling Light Strip Front",
                new Vector3(centerX, stripY, frontZ),
                new Vector3(stripWidth, 0.06f, 0.18f),
                lightStripMaterial,
                castShadows: false,
                removeCollider: true);

            CreateOrUpdateSurfaceBox(
                "Gallery Ceiling Light Strip Back",
                new Vector3(centerX, stripY, backZ),
                new Vector3(stripWidth, 0.06f, 0.18f),
                lightStripMaterial,
                castShadows: false,
                removeCollider: true);

            EnsureGalleryBoundaryColliders(floorBounds);
        }

        static Bounds GetGalleryFloorBounds()
        {
            var floorBounds = new Bounds(new Vector3(0f, -0.15f, 6f), new Vector3(16f, 0.3f, 16f));
            var floor = GameObject.Find("Museum Floor");
            if (floor != null)
            {
                var floorRenderer = floor.GetComponent<Renderer>();
                if (floorRenderer != null)
                    floorBounds = floorRenderer.bounds;
            }
            return floorBounds;
        }

        static void EnsureGalleryBoundaryColliders(Bounds floorBounds)
        {
            const string boundaryRootName = "Gallery Boundary Colliders";
            var existing = GameObject.Find(boundaryRootName);
            if (existing != null)
                Object.DestroyImmediate(existing);

            var floorTopY = floorBounds.max.y;
            var centerX = floorBounds.center.x;
            var centerZ = floorBounds.center.z;
            var innerWidth = Mathf.Max(2f, floorBounds.size.x - GalleryWallThickness);
            var innerDepth = Mathf.Max(2f, floorBounds.size.z - GalleryWallThickness);

            var boundaryHeight = GalleryWallHeight + 1.5f;
            var boundaryThickness = 1.0f;
            var centerY = floorTopY + boundaryHeight * 0.5f;

            var root = new GameObject(boundaryRootName);
            root.transform.SetPositionAndRotation(new Vector3(centerX, floorTopY, centerZ), Quaternion.identity);
            root.isStatic = true;

            var halfInnerW = innerWidth * 0.5f;
            var halfInnerD = innerDepth * 0.5f;
            var spanX = innerWidth + boundaryThickness * 2f;
            var spanZ = innerDepth + boundaryThickness * 2f;

            CreateBoundaryCollider(
                "Boundary Back",
                root.transform,
                new Vector3(centerX, centerY, centerZ + halfInnerD + boundaryThickness * 0.5f),
                new Vector3(spanX, boundaryHeight, boundaryThickness));

            CreateBoundaryCollider(
                "Boundary Front",
                root.transform,
                new Vector3(centerX, centerY, centerZ - halfInnerD - boundaryThickness * 0.5f),
                new Vector3(spanX, boundaryHeight, boundaryThickness));

            CreateBoundaryCollider(
                "Boundary Left",
                root.transform,
                new Vector3(centerX - halfInnerW - boundaryThickness * 0.5f, centerY, centerZ),
                new Vector3(boundaryThickness, boundaryHeight, spanZ));

            CreateBoundaryCollider(
                "Boundary Right",
                root.transform,
                new Vector3(centerX + halfInnerW + boundaryThickness * 0.5f, centerY, centerZ),
                new Vector3(boundaryThickness, boundaryHeight, spanZ));

            // Ensure existing visible wall meshes also have solid non-trigger BoxColliders
            var wallNames = new[] { "Gallery Back Wall", "Gallery Front Wall", "Gallery Left Wall", "Gallery Right Wall" };
            foreach (var wallName in wallNames)
            {
                var wall = GameObject.Find(wallName);
                if (wall == null)
                    continue;
                var col = wall.GetComponent<BoxCollider>();
                if (col == null)
                    col = wall.AddComponent<BoxCollider>();
                col.enabled = true;
                col.isTrigger = false;
                EditorUtility.SetDirty(col);
            }

            var playerBoundary = root.AddComponent<MuseumPlayerBoundary>();
            playerBoundary.Configure(
                new Vector3(centerX, floorTopY + GalleryWallHeight * 0.5f, centerZ),
                new Vector3(innerWidth, GalleryWallHeight, innerDepth),
                padding: 0.35f);

            EditorUtility.SetDirty(playerBoundary);
            EditorUtility.SetDirty(root);
        }

        static void CreateBoundaryCollider(string colliderName, Transform parent, Vector3 worldPosition, Vector3 size)
        {
            var obj = new GameObject(colliderName);
            obj.transform.SetParent(parent, true);
            obj.transform.SetPositionAndRotation(worldPosition, Quaternion.identity);
            obj.isStatic = true;

            var box = obj.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = size;
            box.isTrigger = false;
            EditorUtility.SetDirty(box);
        }

        static GameObject CreateOrUpdateSurfaceBox(
            string objectName,
            Vector3 position,
            Vector3 scale,
            Material material,
            bool castShadows,
            bool removeCollider = false)
        {
            var instance = GameObject.Find(objectName);
            if (instance == null)
            {
                instance = GameObject.CreatePrimitive(PrimitiveType.Cube);
                instance.name = objectName;
            }

            instance.transform.SetPositionAndRotation(position, Quaternion.identity);
            instance.transform.localScale = scale;
            instance.isStatic = true;

            var renderer = instance.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                EditorUtility.SetDirty(renderer);
            }

            if (removeCollider)
            {
                var col = instance.GetComponent<Collider>();
                if (col != null)
                    Object.DestroyImmediate(col);
            }

            EditorUtility.SetDirty(instance);
            return instance;
        }

        static void AssignSharedMaterial(GameObject target, Material material)
        {
            if (target == null || material == null)
                return;

            var renderer = target.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                EditorUtility.SetDirty(renderer);
            }
        }

        static void CreateOrUpdateGallerySurfaceMaterials(
            out Material floorMaterial,
            out Material wallMaterial,
            out Material ceilingMaterial,
            out Material lightStripMaterial)
        {
            // 1. Floor material using user's imported 4K old wooden floor PBR texture set
            var floorDiffPath = FloorTextureRoot + "/old_wooden_floor_01_diff_4k.jpg";
            var floorNormPath = FloorTextureRoot + "/old_wooden_floor_01_nor_gl_4k.png";
            var floorAoPath = FloorTextureRoot + "/old_wooden_floor_01_ao_4k.jpg";
            var floorRoughPath = FloorTextureRoot + "/old_wooden_floor_01_rough_4k.jpg";
            var floorSmoothPath = FloorTextureRoot + "/old_wooden_floor_01_MetallicSmoothness.png";

            ConfigureSurfaceTexture(floorDiffPath, isNormal: false, isLinear: false, maxSize: 2048);
            ConfigureSurfaceTexture(floorNormPath, isNormal: true, isLinear: true, maxSize: 2048);
            ConfigureSurfaceTexture(floorAoPath, isNormal: false, isLinear: true, maxSize: 2048);

            Texture2D floorSmoothTex = null;
            if (File.Exists(Path.GetFullPath(floorRoughPath)))
            {
                if (GenerateSmoothnessFromRoughness(floorRoughPath, floorSmoothPath))
                {
                    AssetDatabase.ImportAsset(floorSmoothPath, ImportAssetOptions.ForceUpdate);
                    ConfigureSurfaceTexture(floorSmoothPath, isNormal: false, isLinear: true, maxSize: 2048, alphaIsTransparency: false);
                    floorSmoothTex = AssetDatabase.LoadAssetAtPath<Texture2D>(floorSmoothPath);
                }
            }

            floorMaterial = CreateOrUpdateTexturedSurfaceMaterial(
                "Museum Floor",
                AssetDatabase.LoadAssetAtPath<Texture2D>(floorDiffPath),
                AssetDatabase.LoadAssetAtPath<Texture2D>(floorNormPath),
                AssetDatabase.LoadAssetAtPath<Texture2D>(floorAoPath),
                floorSmoothTex,
                Color.white,
                new Vector2(6f, 6f),
                bumpScale: 1.0f,
                smoothness: floorSmoothTex != null ? 0.85f : 0.35f,
                occlusionStrength: 0.85f);

            // 2. Wall material using subtle warm stone/plaster texture
            var wallAlbedoPath = EnvTextureRoot + "/Concrete_Albedo.tif";
            var wallNormPath = EnvTextureRoot + "/wall_Normal_OpenGL.png";
            ConfigureSurfaceTexture(wallNormPath, isNormal: true, isLinear: true, maxSize: 2048);

            wallMaterial = CreateOrUpdateTexturedSurfaceMaterial(
                "Museum Wall",
                AssetDatabase.LoadAssetAtPath<Texture2D>(wallAlbedoPath),
                AssetDatabase.LoadAssetAtPath<Texture2D>(wallNormPath),
                null,
                null,
                new Color(0.58f, 0.56f, 0.52f, 1f),
                new Vector2(4f, 1.5f),
                bumpScale: 0.7f,
                smoothness: 0.25f,
                occlusionStrength: 1f);

            // 3. Ceiling material using architectural matte plaster/concrete texture
            var ceilingNormPath = EnvTextureRoot + "/wall2_Normal_OpenGL.png";
            ConfigureSurfaceTexture(ceilingNormPath, isNormal: true, isLinear: true, maxSize: 2048);

            ceilingMaterial = CreateOrUpdateTexturedSurfaceMaterial(
                "Museum Ceiling",
                AssetDatabase.LoadAssetAtPath<Texture2D>(wallAlbedoPath),
                AssetDatabase.LoadAssetAtPath<Texture2D>(ceilingNormPath),
                null,
                null,
                new Color(0.32f, 0.34f, 0.38f, 1f),
                new Vector2(5f, 5f),
                bumpScale: 0.6f,
                smoothness: 0.22f,
                occlusionStrength: 1f);

            // 4. Ceiling light strip emissive material
            lightStripMaterial = CreateMaterial("Museum Ceiling LightStrip", new Color(0.98f, 0.95f, 0.88f, 1f));
            lightStripMaterial.SetColor("_BaseColor", new Color(0.98f, 0.95f, 0.88f, 1f));
            lightStripMaterial.EnableKeyword("_EMISSION");
            lightStripMaterial.SetColor("_EmissionColor", new Color(1.45f, 1.36f, 1.2f, 1f));
            EditorUtility.SetDirty(lightStripMaterial);
        }

        static Material CreateOrUpdateTexturedSurfaceMaterial(
            string materialName,
            Texture2D albedoTex,
            Texture2D normalTex,
            Texture2D aoTex,
            Texture2D metallicSmoothnessTex,
            Color tint,
            Vector2 tiling,
            float bumpScale,
            float smoothness,
            float occlusionStrength)
        {
            var assetPath = MaterialRoot + "/" + materialName.Replace(" ", "_") + ".mat";
            var urpShader = Shader.Find("Universal Render Pipeline/Lit");
            var isUrp = urpShader != null && GraphicsSettings.currentRenderPipeline != null;
            var targetShader = isUrp ? urpShader : Shader.Find("Standard");

            var material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (material == null)
            {
                material = new Material(targetShader);
                AssetDatabase.CreateAsset(material, assetPath);
            }
            else if (material.shader != targetShader)
            {
                material.shader = targetShader;
            }

            if (isUrp)
            {
                material.SetFloat("_Surface", 0f);
                material.SetColor("_BaseColor", tint);
                material.SetTexture("_BaseMap", albedoTex);
                material.SetTextureScale("_BaseMap", tiling);
                material.SetTextureOffset("_BaseMap", Vector2.zero);

                if (normalTex != null)
                {
                    material.SetTexture("_BumpMap", normalTex);
                    material.SetTextureScale("_BumpMap", tiling);
                    material.SetFloat("_BumpScale", bumpScale);
                    material.EnableKeyword("_NORMALMAP");
                }
                else
                {
                    material.SetTexture("_BumpMap", null);
                    material.DisableKeyword("_NORMALMAP");
                }

                if (aoTex != null)
                {
                    material.SetTexture("_OcclusionMap", aoTex);
                    material.SetTextureScale("_OcclusionMap", tiling);
                    material.SetFloat("_OcclusionStrength", occlusionStrength);
                    material.EnableKeyword("_OCCLUSIONMAP");
                }
                else
                {
                    material.SetTexture("_OcclusionMap", null);
                    material.DisableKeyword("_OCCLUSIONMAP");
                }

                if (metallicSmoothnessTex != null)
                {
                    material.SetTexture("_MetallicGlossMap", metallicSmoothnessTex);
                    material.SetTextureScale("_MetallicGlossMap", tiling);
                    material.SetFloat("_Metallic", 0f);
                    material.SetFloat("_Smoothness", smoothness);
                    material.SetFloat("_SmoothnessTextureChannel", 0f);
                    material.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                else
                {
                    material.SetTexture("_MetallicGlossMap", null);
                    material.SetFloat("_Metallic", 0f);
                    material.SetFloat("_Smoothness", smoothness);
                    material.DisableKeyword("_METALLICSPECGLOSSMAP");
                }
            }
            else
            {
                material.SetColor("_Color", tint);
                material.SetTexture("_MainTex", albedoTex);
                material.SetTextureScale("_MainTex", tiling);
                if (normalTex != null)
                {
                    material.SetTexture("_BumpMap", normalTex);
                    material.SetFloat("_BumpScale", bumpScale);
                    material.EnableKeyword("_NORMALMAP");
                }
                if (aoTex != null)
                {
                    material.SetTexture("_OcclusionMap", aoTex);
                    material.SetFloat("_OcclusionStrength", occlusionStrength);
                }
                if (metallicSmoothnessTex != null)
                {
                    material.SetTexture("_MetallicGlossMap", metallicSmoothnessTex);
                    material.SetFloat("_GlossMapScale", smoothness);
                    material.EnableKeyword("_METALLICGLOSSMAP");
                }
                else
                {
                    material.SetFloat("_Glossiness", smoothness);
                }
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        static void ConfigureSurfaceTexture(string assetPath, bool isNormal, bool isLinear, int maxSize, bool alphaIsTransparency = true)
        {
            var texImporter = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (texImporter == null)
                return;

            var changed = false;
            var desiredType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (texImporter.textureType != desiredType)
            {
                texImporter.textureType = desiredType;
                changed = true;
            }

            if (texImporter.sRGBTexture != !isLinear)
            {
                texImporter.sRGBTexture = !isLinear;
                changed = true;
            }

            if (texImporter.wrapMode != TextureWrapMode.Repeat)
            {
                texImporter.wrapMode = TextureWrapMode.Repeat;
                changed = true;
            }

            if (!isNormal && texImporter.alphaIsTransparency != alphaIsTransparency)
            {
                texImporter.alphaIsTransparency = alphaIsTransparency;
                changed = true;
            }

            if (texImporter.maxTextureSize > maxSize)
            {
                texImporter.maxTextureSize = maxSize;
                changed = true;
            }

            if (changed)
                texImporter.SaveAndReimport();
        }

        static bool GenerateSmoothnessFromRoughness(string roughnessAssetPath, string outputAssetPath)
        {
            var fullRoughPath = Path.GetFullPath(roughnessAssetPath);
            if (!File.Exists(fullRoughPath))
                return false;

            Texture2D roughTex = null;
            Texture2D outTex = null;
            try
            {
                var bytes = File.ReadAllBytes(fullRoughPath);
                roughTex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: true);
                if (!roughTex.LoadImage(bytes, markNonReadable: false))
                    return false;

                var w = roughTex.width;
                var h = roughTex.height;
                var srcPixels = roughTex.GetPixels32();
                var dstPixels = new Color32[srcPixels.Length];

                for (var i = 0; i < srcPixels.Length; i++)
                {
                    var smooth = (byte)(255 - srcPixels[i].r);
                    dstPixels[i] = new Color32(0, 0, 0, smooth);
                }

                outTex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false, linear: true);
                outTex.SetPixels32(dstPixels);
                outTex.Apply(false, false);

                File.WriteAllBytes(Path.GetFullPath(outputAssetPath), outTex.EncodeToPNG());
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Museum] Failed to convert roughness map to smoothness map: {ex.Message}");
                return false;
            }
            finally
            {
                if (roughTex != null) Object.DestroyImmediate(roughTex);
                if (outTex != null) Object.DestroyImmediate(outTex);
            }
        }

        static void CreateXROrigin()
        {
            const string prefabPath = "Assets/Samples/XR Interaction Toolkit/3.2.2-t2/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogWarning("[Museum] XR Origin prefab not found at " + prefabPath);
                return;
            }

            var origin = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            origin.name = "Museum XR Origin";
            origin.transform.position = new Vector3(0f, 0f, 0f);
        }

        static void CreateXRInteractionSimulator()
        {
            const string simulatorPath = "Assets/Samples/XR Interaction Toolkit/3.2.2-t2/XR Interaction Simulator/XR Interaction Simulator.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(simulatorPath);
            if (prefab == null)
                return;

            var simulator = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            simulator.name = "XR Interaction Simulator";
        }

        static void EnsureEventSystem()
        {
            if (Object.FindObjectOfType<EventSystem>() != null)
                return;

            var eventSystemObject = new GameObject(
                "EventSystem",
                typeof(EventSystem),
                typeof(XRUIInputModule));
            eventSystemObject.transform.position = Vector3.zero;
        }

        static void CreateMuseumSystem()
        {
            var systemObject = new GameObject("Museum System");
            systemObject.AddComponent<MuseumSystem>();
            var audio = systemObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
        }

        static void CreateGalleryZone()
        {
            var zoneObject = new GameObject("Main Gallery Zone");
            zoneObject.transform.position = new Vector3(0f, 1.75f, 7.3f);
            var collider = zoneObject.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(14.5f, 3.5f, 13f);
            var zone = zoneObject.AddComponent<MuseumZone>();
            zone.Configure("MainGallery");
            EditorUtility.SetDirty(zone);
        }

        static MuseumExhibitData CreateExhibitData(string id, string name, string period, string description, string fileName)
        {
            var assetPath = DataRoot + "/" + fileName + ".asset";
            var data = AssetDatabase.LoadAssetAtPath<MuseumExhibitData>(assetPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<MuseumExhibitData>();
                AssetDatabase.CreateAsset(data, assetPath);
            }

            data.SetValues(id, name, period, description);
            EditorUtility.SetDirty(data);
            return data;
        }

        static GameObject CreateModelExhibit(
            ExhibitSpec spec,
            MuseumExhibitData data,
            Material pedestalMaterial,
            Material glassMaterial,
            Material frameMaterial)
        {
            var pedestalCenter = new Vector3(spec.PedestalXZ.x, PedestalHeight * 0.5f, spec.PedestalXZ.z);
            var pedestal = CreatePrimitive(
                spec.ObjectName + " Pedestal",
                PrimitiveType.Cube,
                pedestalCenter,
                new Vector3(PedestalWidth, PedestalHeight, PedestalDepth),
                pedestalMaterial);
            pedestal.isStatic = true;

            var pedestalTopY = PedestalHeight;
            var exhibitRoot = new GameObject(spec.ObjectName);
            exhibitRoot.transform.position = new Vector3(spec.PedestalXZ.x, pedestalTopY + 0.35f, spec.PedestalXZ.z);
            exhibitRoot.transform.rotation = Quaternion.identity;

            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(spec.ModelAssetPath);
            Renderer[] visualRenderers;
            bool isImportedModel;

            if (modelPrefab != null)
            {
                isImportedModel = true;
                var visualInstance = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab);
                visualInstance.name = "Model Visual";
                visualInstance.transform.SetParent(exhibitRoot.transform, false);
                visualInstance.transform.localPosition = Vector3.zero;
                visualInstance.transform.localRotation = Quaternion.Euler(0f, spec.YawOffset, 0f);
                visualInstance.transform.localScale = Vector3.one;

                // Remove any heavy mesh colliders embedded inside high-poly FBX models
                var embeddedColliders = visualInstance.GetComponentsInChildren<Collider>(true);
                for (var i = 0; i < embeddedColliders.Length; i++)
                {
                    if (embeddedColliders[i] != null)
                        Object.DestroyImmediate(embeddedColliders[i]);
                }

                if (TryCalculateCombinedBounds(visualInstance, out var rawBounds))
                {
                    var scaleByHeight = rawBounds.size.y > 0.0001f ? spec.MaxDisplayHeight / rawBounds.size.y : 1f;
                    var maxHorizontal = Mathf.Max(rawBounds.size.x, rawBounds.size.z);
                    var scaleByFootprint = maxHorizontal > 0.0001f ? spec.MaxFootprint / maxHorizontal : 1f;
                    var uniformScale = Mathf.Min(scaleByHeight, scaleByFootprint);
                    visualInstance.transform.localScale = Vector3.one * uniformScale;

                    if (TryCalculateCombinedBounds(visualInstance, out var scaledBounds))
                    {
                        // Place exhibitRoot at the exact geometric center of the normalized model so 360° rotation pivots cleanly around center
                        var desiredCenter = new Vector3(
                            spec.PedestalXZ.x,
                            pedestalTopY + 0.005f + scaledBounds.extents.y,
                            spec.PedestalXZ.z);

                        exhibitRoot.transform.position = desiredCenter;

                        // Re-measure after moving root and align visual center to root origin
                        if (TryCalculateCombinedBounds(visualInstance, out var finalBounds))
                        {
                            var offsetToRootCenter = exhibitRoot.transform.position - finalBounds.center;
                            visualInstance.transform.position += offsetToRootCenter;
                        }
                    }
                }

                visualRenderers = visualInstance.GetComponentsInChildren<Renderer>(true);
                var boxCollider = exhibitRoot.AddComponent<BoxCollider>();
                boxCollider.isTrigger = false;
                if (TryCalculateCombinedBounds(visualInstance, out var colliderBounds))
                {
                    boxCollider.center = exhibitRoot.transform.InverseTransformPoint(colliderBounds.center);
                    boxCollider.size = new Vector3(
                        Mathf.Max(0.18f, colliderBounds.size.x),
                        Mathf.Max(0.18f, colliderBounds.size.y),
                        Mathf.Max(0.18f, colliderBounds.size.z));
                }
                else
                {
                    boxCollider.center = Vector3.zero;
                    boxCollider.size = new Vector3(0.45f, 0.6f, 0.45f);
                }
            }
            else
            {
                isImportedModel = false;
                Debug.LogWarning($"[Museum] Model FBX not found at {spec.ModelAssetPath}, using fallback primitive.");
                var fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fallback.name = "Model Visual";
                fallback.transform.SetParent(exhibitRoot.transform, false);
                fallback.transform.localScale = new Vector3(0.5f, 0.6f, 0.5f);
                var fallbackCol = fallback.GetComponent<Collider>();
                if (fallbackCol != null)
                    Object.DestroyImmediate(fallbackCol);
                visualRenderers = fallback.GetComponentsInChildren<Renderer>(true);

                var boxCollider = exhibitRoot.AddComponent<BoxCollider>();
                boxCollider.center = Vector3.zero;
                boxCollider.size = new Vector3(0.5f, 0.6f, 0.5f);
            }

            var museumExhibit = exhibitRoot.AddComponent<MuseumExhibit>();
            museumExhibit.Configure(data, "MainGallery");
            museumExhibit.ConfigureColors(Color.white, new Color(1f, 0.78f, 0.25f));
            museumExhibit.SetHighlightRenderersForBuilder(visualRenderers, emissionOnly: isImportedModel);

            CreateOrReplaceDisplayCaseCover(spec.ObjectName, pedestal.transform, museumExhibit, glassMaterial, frameMaterial);
            UpgradeExhibitForGrabAndRotate(museumExhibit, pedestal.transform);

            EditorUtility.SetDirty(museumExhibit);
            return exhibitRoot;
        }

        static bool TryCalculateCombinedBounds(GameObject target, out Bounds combinedBounds)
        {
            combinedBounds = default;
            if (target == null)
                return false;

            var renderers = target.GetComponentsInChildren<Renderer>(true);
            var hasBounds = false;
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null)
                    continue;

                if (!hasBounds)
                {
                    combinedBounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combinedBounds.Encapsulate(r.bounds);
                }
            }

            return hasBounds;
        }

        static void UpgradeExhibitForGrabAndRotate(MuseumExhibit exhibit, Transform pedestalTransform)
        {
            var exhibitObject = exhibit.gameObject;

            var oldSimpleInteractable = exhibitObject.GetComponent<XRSimpleInteractable>();
            if (oldSimpleInteractable != null)
                Object.DestroyImmediate(oldSimpleInteractable);

            var body = exhibitObject.GetComponent<Rigidbody>();
            if (body == null)
                body = exhibitObject.AddComponent<Rigidbody>();

            body.mass = 0.8f;
            body.drag = 3f;
            body.angularDrag = 4f;
            body.useGravity = false;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var grabInteractable = exhibitObject.GetComponent<XRGrabInteractable>();
            if (grabInteractable == null)
                grabInteractable = exhibitObject.AddComponent<XRGrabInteractable>();

            grabInteractable.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grabInteractable.selectMode = InteractableSelectMode.Multiple;
            grabInteractable.useDynamicAttach = true;
            grabInteractable.throwOnDetach = false;
            grabInteractable.trackPosition = true;
            grabInteractable.trackRotation = true;
            grabInteractable.smoothPosition = true;
            grabInteractable.smoothRotation = true;
            grabInteractable.retainTransformParent = true;

            var exhibitColliders = exhibitObject.GetComponentsInChildren<Collider>(true);
            grabInteractable.colliders.Clear();
            foreach (var col in exhibitColliders)
            {
                if (col != null)
                    grabInteractable.colliders.Add(col);
            }

            var generalTransformer = exhibitObject.GetComponent<XRGeneralGrabTransformer>();
            if (generalTransformer == null)
                generalTransformer = exhibitObject.AddComponent<XRGeneralGrabTransformer>();
            generalTransformer.allowOneHandedScaling = false;
            generalTransformer.allowTwoHandedScaling = false;

            Transform homeAnchor = null;
            if (pedestalTransform != null)
            {
                const string anchorName = "Exhibit Home Anchor";
                var existingAnchor = pedestalTransform.Find(anchorName);
                if (existingAnchor != null)
                {
                    homeAnchor = existingAnchor;
                }
                else
                {
                    var anchorObject = new GameObject(anchorName);
                    anchorObject.transform.SetParent(pedestalTransform, true);
                    homeAnchor = anchorObject.transform;
                }

                homeAnchor.SetPositionAndRotation(exhibit.transform.position, exhibit.transform.rotation);
            }

            if (exhibit.ProtectiveCover == null)
            {
                var coverObject = GameObject.Find(exhibit.name + " Glass Cover");
                if (coverObject != null)
                {
                    var cover = coverObject.GetComponent<MuseumDisplayCaseCover>();
                    if (cover != null)
                        exhibit.SetProtectiveCover(cover);
                }
            }

            var inspectable = exhibitObject.GetComponent<MuseumExhibitInspectable>();
            if (inspectable == null)
                inspectable = exhibitObject.AddComponent<MuseumExhibitInspectable>();
            inspectable.Configure(homeAnchor);

            EditorUtility.SetDirty(body);
            EditorUtility.SetDirty(grabInteractable);
            EditorUtility.SetDirty(generalTransformer);
            EditorUtility.SetDirty(inspectable);
            EditorUtility.SetDirty(exhibit);
        }

        static void EnsureXRInteractionManager()
        {
            if (Object.FindObjectOfType<XRInteractionManager>() != null)
                return;

            var managerObject = new GameObject("XR Interaction Manager");
            managerObject.AddComponent<XRInteractionManager>();
        }

        static Transform FindPedestalForExhibit(MuseumExhibit exhibit)
        {
            var expectedName = exhibit.name + " Pedestal";
            var directMatch = GameObject.Find(expectedName);
            if (directMatch != null)
                return directMatch.transform;

            var allTransforms = Object.FindObjectsOfType<Transform>(true);
            Transform closest = null;
            var bestDist = 1.5f;
            foreach (var candidate in allTransforms)
            {
                if (candidate == null || candidate == exhibit.transform)
                    continue;
                if (!candidate.name.Contains("Pedestal"))
                    continue;

                var delta = candidate.position - exhibit.transform.position;
                delta.y = 0f;
                var horizontalDist = delta.magnitude;
                if (horizontalDist < bestDist)
                {
                    bestDist = horizontalDist;
                    closest = candidate;
                }
            }

            return closest;
        }

        static MuseumDisplayCaseCover CreateOrReplaceDisplayCaseCover(
            string exhibitObjectName,
            Transform pedestalTransform,
            MuseumExhibit exhibit,
            Material glassMaterial,
            Material frameMaterial)
        {
            var coverName = exhibitObjectName + " Glass Cover";
            var existingCover = GameObject.Find(coverName);
            if (existingCover != null)
                Object.DestroyImmediate(existingCover);

            var baseCenter = exhibit.transform.position;
            var width = DefaultCoverWidth;
            var depth = DefaultCoverDepth;
            Transform homeAnchor = null;

            if (pedestalTransform != null)
            {
                var pedestalRenderer = pedestalTransform.GetComponent<Renderer>();
                if (pedestalRenderer != null)
                {
                    var bounds = pedestalRenderer.bounds;
                    baseCenter = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
                    width = Mathf.Max(0.8f, bounds.size.x - 0.18f);
                    depth = Mathf.Max(0.8f, bounds.size.z - 0.18f);
                }
                else
                {
                    baseCenter = new Vector3(pedestalTransform.position.x, pedestalTransform.position.y + 0.45f, pedestalTransform.position.z);
                }

                var anchorName = "Cover Home Anchor";
                var existingAnchor = pedestalTransform.Find(anchorName);
                if (existingAnchor != null)
                {
                    homeAnchor = existingAnchor;
                }
                else
                {
                    var anchorObject = new GameObject(anchorName);
                    anchorObject.transform.SetParent(pedestalTransform, true);
                    homeAnchor = anchorObject.transform;
                }

                homeAnchor.SetPositionAndRotation(baseCenter, Quaternion.identity);
            }
            else
            {
                baseCenter = new Vector3(exhibit.transform.position.x, 0.9f, exhibit.transform.position.z);
            }

            var height = DefaultCoverHeight;
            if (TryCalculateCombinedBounds(exhibit.gameObject, out var exhibitBounds))
            {
                var requiredHeight = (exhibitBounds.max.y - baseCenter.y) + 0.18f;
                if (requiredHeight > height)
                    height = requiredHeight;
            }

            var coverRoot = new GameObject(coverName);
            coverRoot.transform.SetPositionAndRotation(baseCenter, Quaternion.identity);

            var body = coverRoot.AddComponent<Rigidbody>();
            body.mass = 1.5f;
            body.drag = 2.5f;
            body.angularDrag = 4f;
            body.useGravity = false;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var grabInteractable = coverRoot.AddComponent<XRGrabInteractable>();
            grabInteractable.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grabInteractable.useDynamicAttach = true;
            grabInteractable.throwOnDetach = false;
            grabInteractable.smoothPosition = true;
            grabInteractable.smoothRotation = true;
            grabInteractable.retainTransformParent = true;

            var colliders = new List<Collider>();
            var frameRenderers = new List<Renderer>();

            var halfW = width * 0.5f;
            var halfD = depth * 0.5f;
            var halfH = height * 0.5f;
            var panelWidth = Mathf.Max(0.1f, width - FrameThickness);
            var panelDepth = Mathf.Max(0.1f, depth - FrameThickness);
            var panelHeight = Mathf.Max(0.1f, height - FrameThickness);

            colliders.Add(CreateGlassPane("Glass Front", coverRoot.transform, new Vector3(0f, halfH, halfD), new Vector3(panelWidth, panelHeight, GlassThickness), glassMaterial));
            colliders.Add(CreateGlassPane("Glass Back", coverRoot.transform, new Vector3(0f, halfH, -halfD), new Vector3(panelWidth, panelHeight, GlassThickness), glassMaterial));
            colliders.Add(CreateGlassPane("Glass Left", coverRoot.transform, new Vector3(-halfW, halfH, 0f), new Vector3(GlassThickness, panelHeight, panelDepth), glassMaterial));
            colliders.Add(CreateGlassPane("Glass Right", coverRoot.transform, new Vector3(halfW, halfH, 0f), new Vector3(GlassThickness, panelHeight, panelDepth), glassMaterial));
            colliders.Add(CreateGlassPane("Glass Top", coverRoot.transform, new Vector3(0f, height, 0f), new Vector3(panelWidth, GlassThickness, panelDepth), glassMaterial));

            // Bottom rim (4 bars)
            var bottomY = FrameThickness * 0.5f;
            frameRenderers.Add(CreateFrameBar("Frame Bottom Front", coverRoot.transform, new Vector3(0f, bottomY, halfD), new Vector3(width + FrameThickness, FrameThickness, FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Bottom Back", coverRoot.transform, new Vector3(0f, bottomY, -halfD), new Vector3(width + FrameThickness, FrameThickness, FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Bottom Left", coverRoot.transform, new Vector3(-halfW, bottomY, 0f), new Vector3(FrameThickness, FrameThickness, depth + FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Bottom Right", coverRoot.transform, new Vector3(halfW, bottomY, 0f), new Vector3(FrameThickness, FrameThickness, depth + FrameThickness), frameMaterial));

            // Top rim (4 bars)
            frameRenderers.Add(CreateFrameBar("Frame Top Front", coverRoot.transform, new Vector3(0f, height, halfD), new Vector3(width + FrameThickness, FrameThickness, FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Top Back", coverRoot.transform, new Vector3(0f, height, -halfD), new Vector3(width + FrameThickness, FrameThickness, FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Top Left", coverRoot.transform, new Vector3(-halfW, height, 0f), new Vector3(FrameThickness, FrameThickness, depth + FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Top Right", coverRoot.transform, new Vector3(halfW, height, 0f), new Vector3(FrameThickness, FrameThickness, depth + FrameThickness), frameMaterial));

            // Corner pillars (4 vertical bars)
            frameRenderers.Add(CreateFrameBar("Frame Pillar FL", coverRoot.transform, new Vector3(-halfW, halfH, halfD), new Vector3(FrameThickness, height, FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Pillar FR", coverRoot.transform, new Vector3(halfW, halfH, halfD), new Vector3(FrameThickness, height, FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Pillar BL", coverRoot.transform, new Vector3(-halfW, halfH, -halfD), new Vector3(FrameThickness, height, FrameThickness), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Frame Pillar BR", coverRoot.transform, new Vector3(halfW, halfH, -halfD), new Vector3(FrameThickness, height, FrameThickness), frameMaterial));

            // Top handle for intuitive VR lifting
            var handleY = height + 0.085f;
            frameRenderers.Add(CreateFrameBar("Handle Post Left", coverRoot.transform, new Vector3(-0.14f, height + 0.045f, 0f), new Vector3(0.022f, 0.08f, 0.022f), frameMaterial));
            frameRenderers.Add(CreateFrameBar("Handle Post Right", coverRoot.transform, new Vector3(0.14f, height + 0.045f, 0f), new Vector3(0.022f, 0.08f, 0.022f), frameMaterial));
            var handleBar = CreateFrameBar("Handle Grip", coverRoot.transform, new Vector3(0f, handleY, 0f), new Vector3(0.32f, 0.026f, 0.026f), frameMaterial, keepCollider: true);
            frameRenderers.Add(handleBar);

            var handleCollider = handleBar.GetComponent<BoxCollider>();
            if (handleCollider != null)
            {
                // Generous grab volume around the top handle for comfortable VR controller pickup
                handleCollider.size = new Vector3(1.15f, 3.5f, 4.0f);
                colliders.Add(handleCollider);
            }

            var attachPoint = new GameObject("Handle Attach Point");
            attachPoint.transform.SetParent(coverRoot.transform, false);
            attachPoint.transform.localPosition = new Vector3(0f, handleY, 0f);
            attachPoint.transform.localRotation = Quaternion.identity;
            grabInteractable.attachTransform = attachPoint.transform;

            grabInteractable.colliders.Clear();
            grabInteractable.colliders.AddRange(colliders);

            var cover = coverRoot.AddComponent<MuseumDisplayCaseCover>();
            cover.Configure(exhibit, frameRenderers.ToArray(), homeAnchor);
            exhibit.SetProtectiveCover(cover);

            EditorUtility.SetDirty(grabInteractable);
            EditorUtility.SetDirty(cover);
            EditorUtility.SetDirty(exhibit);
            return cover;
        }

        static Collider CreateGlassPane(string paneName, Transform parent, Vector3 localPosition, Vector3 localScale, Material glassMaterial)
        {
            var pane = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pane.name = paneName;
            pane.transform.SetParent(parent, false);
            pane.transform.localPosition = localPosition;
            pane.transform.localRotation = Quaternion.identity;
            pane.transform.localScale = localScale;

            var renderer = pane.GetComponent<Renderer>();
            renderer.sharedMaterial = glassMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return pane.GetComponent<Collider>();
        }

        static Renderer CreateFrameBar(string barName, Transform parent, Vector3 localPosition, Vector3 localScale, Material frameMaterial, bool keepCollider = false)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = barName;
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = localPosition;
            bar.transform.localRotation = Quaternion.identity;
            bar.transform.localScale = localScale;

            var renderer = bar.GetComponent<Renderer>();
            renderer.sharedMaterial = frameMaterial;

            if (!keepCollider)
            {
                var collider = bar.GetComponent<Collider>();
                if (collider != null)
                    Object.DestroyImmediate(collider);
            }

            return renderer;
        }

        static Material CreateGlassMaterial(string materialName)
        {
            var assetPath = MaterialRoot + "/" + materialName.Replace(" ", "_") + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            var urpShader = Shader.Find("Universal Render Pipeline/Lit");
            var isUrp = urpShader != null && GraphicsSettings.currentRenderPipeline != null;

            if (material == null)
            {
                var shader = isUrp ? urpShader : Shader.Find("Standard");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, assetPath);
            }

            var glassColor = new Color(0.90f, 0.96f, 1f, 0.06f);
            if (isUrp)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_BlendModePreserveSpecular", 1f);
                material.SetFloat("_SrcBlend", (float)BlendMode.One);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetFloat("_AlphaClip", 0f);
                material.SetFloat("_ReceiveShadows", 0f);
                material.SetFloat("_Smoothness", 0.97f);
                material.SetFloat("_Metallic", 0f);
                material.SetFloat("_SpecularHighlights", 1f);
                material.SetFloat("_EnvironmentReflections", 1f);
                material.SetColor("_BaseColor", glassColor);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            else
            {
                material.SetFloat("_Mode", 3f);
                material.SetInt("_SrcBlend", (int)BlendMode.One);
                material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.DisableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_ALPHABLEND_ON");
                material.SetFloat("_Glossiness", 0.97f);
                material.SetFloat("_Metallic", 0f);
                material.SetColor("_Color", glassColor);
            }

            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material CreateFrameMaterial(string materialName)
        {
            var assetPath = MaterialRoot + "/" + materialName.Replace(" ", "_") + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            var urpShader = Shader.Find("Universal Render Pipeline/Lit");
            var isUrp = urpShader != null && GraphicsSettings.currentRenderPipeline != null;

            if (material == null)
            {
                var shader = isUrp ? urpShader : Shader.Find("Standard");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, assetPath);
            }

            var frameColor = new Color(0.76f, 0.62f, 0.34f, 1f);
            material.SetColor("_BaseColor", frameColor);
            material.SetColor("_Color", frameColor);
            material.SetFloat("_Metallic", 0.72f);
            material.SetFloat("_Smoothness", 0.65f);
            material.SetFloat("_Glossiness", 0.65f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(material);
            return material;
        }

        static GameObject CreatePrimitive(string objectName, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var objectInstance = GameObject.CreatePrimitive(type);
            objectInstance.name = objectName;
            objectInstance.transform.position = position;
            objectInstance.transform.localScale = scale;
            objectInstance.GetComponent<Renderer>().sharedMaterial = material;
            return objectInstance;
        }

        static Material CreateMaterial(string materialName, Color color)
        {
            var assetPath = MaterialRoot + "/" + materialName.Replace(" ", "_") + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            var urpShader = Shader.Find("Universal Render Pipeline/Lit");
            var isUrp = urpShader != null && GraphicsSettings.currentRenderPipeline != null;

            if (material == null)
            {
                var shader = isUrp ? urpShader : Shader.Find("Standard");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, assetPath);
            }

            material.color = color;
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            var name = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
#endif
