#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using ArchaeologyMuseum;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace ArchaeologyMuseum.Editor
{
    public static class MuseumSceneBuilder
    {
        const string Root = "Assets/_Project";
        const string DataRoot = Root + "/Data/Hall";
        const string MaterialRoot = Root + "/Art/Hall/Materials";
        const string ScenePath = Root + "/Scenes/05_Hall.unity";

        const float DefaultCoverWidth = 1.42f;
        const float DefaultCoverDepth = 1.42f;
        const float DefaultCoverHeight = 1.18f;
        const float GlassThickness = 0.018f;
        const float FrameThickness = 0.028f;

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

        [MenuItem("Archaeology Museum/Build Museum Scene")]
        public static void BuildMuseumScene()
        {
            EnsureFolder(Root);
            EnsureFolder(DataRoot);
            EnsureFolder(MaterialRoot);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "MuseumScene";

            CreateLighting();
            CreateFloorAndWalls();
            EnsureXRInteractionManager();
            CreateXROrigin();
            CreateMuseumSystem();
            CreateGalleryZone();

            var pottery = CreateExhibitData(
                "EXH-POTTERY-001",
                "陶片",
                "三星堆文化",
                "文化层中的陶片，用于练习识别原生层位并完成基础记录。",
                "Pottery");
            var mask = CreateExhibitData(
                "EXH-MASK-001",
                "纵目面具残片",
                "三星堆文化",
                "重要遗迹现象的展示模型。接近并选择展品可触发展品访问记录。",
                "MaskFragment");
            var bronze = CreateExhibitData(
                "EXH-BRONZE-001",
                "青铜残片",
                "三星堆文化",
                "青铜器残片展示模型。展馆系统后续可在此接入完整解说音频。",
                "BronzeFragment");

            CreateExhibit("Exhibit Pottery", pottery, new Vector3(-2.4f, 1.1f, 4f), PrimitiveType.Cylinder, new Vector3(0.7f, 0.8f, 0.7f), new Color(0.72f, 0.36f, 0.16f));
            CreateExhibit("Exhibit Mask Fragment", mask, new Vector3(0f, 1.25f, 4f), PrimitiveType.Cube, new Vector3(1.1f, 1.0f, 0.35f), new Color(0.12f, 0.42f, 0.7f));
            CreateExhibit("Exhibit Bronze Fragment", bronze, new Vector3(2.4f, 1.1f, 4f), PrimitiveType.Sphere, new Vector3(0.85f, 0.85f, 0.85f), new Color(0.62f, 0.48f, 0.18f));

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Debug.Log("[Museum] Built museum scene at " + ScenePath);
        }


        static void CreateLighting()
        {
            var lightObject = new GameObject("Museum Directional Light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1f, 0.94f, 0.82f);
            lightObject.transform.rotation = Quaternion.Euler(48f, -30f, 0f);

            var fillObject = new GameObject("Museum Fill Light");
            var fill = fillObject.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 12f;
            fill.intensity = 5f;
            fill.color = new Color(0.62f, 0.78f, 1f);
            fillObject.transform.position = new Vector3(0f, 3.5f, 4f);
        }

        static void CreateFloorAndWalls()
        {
            var floorMaterial = CreateMaterial("Museum Floor", new Color(0.12f, 0.15f, 0.18f));
            var wallMaterial = CreateMaterial("Museum Wall", new Color(0.28f, 0.31f, 0.35f));

            var floor = CreatePrimitive("Museum Floor", PrimitiveType.Cube, new Vector3(0f, -0.15f, 4f), new Vector3(12f, 0.3f, 12f), floorMaterial);
            floor.isStatic = true;

            var backWall = CreatePrimitive("Gallery Back Wall", PrimitiveType.Cube, new Vector3(0f, 2.5f, 10f), new Vector3(12f, 5f, 0.3f), wallMaterial);
            backWall.isStatic = true;
            var leftWall = CreatePrimitive("Gallery Left Wall", PrimitiveType.Cube, new Vector3(-6f, 2.5f, 4f), new Vector3(0.3f, 5f, 12f), wallMaterial);
            leftWall.isStatic = true;
            var rightWall = CreatePrimitive("Gallery Right Wall", PrimitiveType.Cube, new Vector3(6f, 2.5f, 4f), new Vector3(0.3f, 5f, 12f), wallMaterial);
            rightWall.isStatic = true;

            var entryMarker = CreatePrimitive("Gallery Entry Marker", PrimitiveType.Cube, new Vector3(0f, 0.01f, 1.1f), new Vector3(3f, 0.03f, 0.08f), CreateMaterial("Entry Marker", new Color(0.8f, 0.54f, 0.18f)));
            entryMarker.isStatic = true;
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
            zoneObject.transform.position = new Vector3(0f, 1.5f, 5.3f);
            var collider = zoneObject.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(10.5f, 3f, 9f);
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

        static GameObject CreateExhibit(string objectName, MuseumExhibitData data, Vector3 position, PrimitiveType shape, Vector3 scale, Color color)
        {
            var pedestalMaterial = CreateMaterial(objectName + " Pedestal", new Color(0.07f, 0.08f, 0.1f));
            var exhibitMaterial = CreateMaterial(objectName + " Display", color);
            var pedestal = CreatePrimitive(objectName + " Pedestal", PrimitiveType.Cube, new Vector3(position.x, 0.45f, position.z), new Vector3(1.6f, 0.9f, 1.6f), pedestalMaterial);
            pedestal.isStatic = true;
            var exhibit = CreatePrimitive(objectName, shape, position, scale, exhibitMaterial);
            var collider = exhibit.GetComponent<Collider>();
            collider.isTrigger = false;
            var museumExhibit = exhibit.AddComponent<MuseumExhibit>();
            museumExhibit.Configure(data, "MainGallery");
            museumExhibit.ConfigureColors(color, new Color(1f, 0.78f, 0.25f));
            var renderer = exhibit.GetComponent<Renderer>();
            museumExhibit.SetHighlightRendererForBuilder(renderer);

            var glassMaterial = CreateGlassMaterial("Museum Glass Cover");
            var frameMaterial = CreateFrameMaterial("Museum Glass Frame");
            CreateOrReplaceDisplayCaseCover(objectName, pedestal.transform, museumExhibit, glassMaterial, frameMaterial);
            UpgradeExhibitForGrabAndRotate(museumExhibit, pedestal.transform);

            EditorUtility.SetDirty(museumExhibit);
            return exhibit;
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
            var exhibitRenderer = exhibit.GetComponent<Renderer>();
            if (exhibitRenderer != null)
            {
                var requiredHeight = (exhibitRenderer.bounds.max.y - baseCenter.y) + 0.18f;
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
