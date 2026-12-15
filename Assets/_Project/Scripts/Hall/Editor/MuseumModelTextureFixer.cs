#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ArchaeologyMuseum.Editor
{
    public static class MuseumModelTextureFixer
    {
        const string ModelRoot = "Assets/_Project/Art/Hall/Models";
        const string ExtractedRoot = ModelRoot + "/Extracted";
        const int DefaultMaxTextureSize = 1024;

        [MenuItem("Archaeology Museum/Fix Moxing Textures & Materials")]
        public static void FixAllMoxingModelsMenu()
        {
            FixAllMoxingModels(showDialog: true, skipAlreadyFixed: false);
        }

        public static void FixAllMoxingModels(bool showDialog = false, bool skipAlreadyFixed = true)
        {
            if (!AssetDatabase.IsValidFolder(ModelRoot))
            {
                Debug.LogWarning($"[Museum] Folder not found: {ModelRoot}");
                return;
            }

            var fbxGuids = AssetDatabase.FindAssets("t:Model", new[] { ModelRoot });
            var fbxPaths = new List<string>();
            foreach (var guid in fbxGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(path) &&
                    path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                    !path.StartsWith(ExtractedRoot + "/", StringComparison.OrdinalIgnoreCase))
                {
                    fbxPaths.Add(path);
                }
            }

            fbxPaths.Sort(StringComparer.OrdinalIgnoreCase);
            FixModelList(fbxPaths, skipAlreadyFixed, showDialog);
        }

        public static void FixModelList(IList<string> fbxPaths, bool skipAlreadyFixed = true, bool showDialog = false)
        {
            if (fbxPaths == null || fbxPaths.Count == 0)
            {
                Debug.LogWarning("[Museum] No FBX files provided for texture fix.");
                return;
            }

            EnsureFolder(ExtractedRoot);
            AssetDatabase.Refresh();

            var fixedCount = 0;
            var skippedCount = 0;
            var remapByModelPath = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            try
            {
                for (var i = 0; i < fbxPaths.Count; i++)
                {
                    var fbxPath = fbxPaths[i];
                    if (string.IsNullOrEmpty(fbxPath) || !File.Exists(Path.GetFullPath(fbxPath)))
                        continue;

                    var fileName = Path.GetFileNameWithoutExtension(fbxPath);
                    if (skipAlreadyFixed && TryGetExistingRemappedMaterial(fbxPath, out var existingMat))
                    {
                        remapByModelPath[fbxPath] = existingMat;
                        skippedCount++;
                        continue;
                    }

                    EditorUtility.DisplayProgressBar(
                        "Fixing Moxing FBX Textures",
                        $"Processing {fileName} ({i + 1}/{fbxPaths.Count})...",
                        (float)i / fbxPaths.Count);

                    var mat = ProcessSingleFbx(fbxPath);
                    if (mat != null)
                    {
                        remapByModelPath[fbxPath] = mat;
                        fixedCount++;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var sceneUpdated = RefreshActiveSceneInstances(remapByModelPath);

            var summary = $"[Museum] Fixed {fixedCount} FBX model(s), skipped {skippedCount} already-remapped model(s) (total {fbxPaths.Count}). Updated {sceneUpdated} renderer(s) in active scene.";
            Debug.Log(summary);

            if (showDialog)
            {
                EditorUtility.DisplayDialog(
                    "Moxing 贴图与材质修复完成",
                    $"本次新修复 {fixedCount} 个 FBX 模型（跳过已修复 {skippedCount} 个），均已按模型分目录解包并合成 URP MetallicSmoothness 贴图。\n\n当前场景中已同步刷新 {sceneUpdated} 个模型渲染器。",
                    "确定");
            }
        }

        static bool TryGetExistingRemappedMaterial(string fbxPath, out Material existingMat)
        {
            existingMat = null;
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                return false;

            var externalMap = importer.GetExternalObjectMap();
            if (externalMap == null || externalMap.Count == 0)
                return false;

            foreach (var kv in externalMap)
            {
                if (kv.Value is Material mat && mat != null)
                {
                    existingMat = mat;
                    return true;
                }
            }

            return false;
        }

        static Material ProcessSingleFbx(string fbxPath)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[Museum] Could not get ModelImporter for {fbxPath}");
                return null;
            }

            var rawName = Path.GetFileNameWithoutExtension(fbxPath);
            var safeName = SanitizeFolderName(rawName);
            var modelFolder = ExtractedRoot + "/" + safeName;
            var texFolder = modelFolder + "/Textures";
            var matFolder = modelFolder + "/Materials";

            EnsureFolder(modelFolder);
            EnsureFolder(texFolder);
            EnsureFolder(matFolder);
            AssetDatabase.Refresh();

            // Extract embedded textures into this model's dedicated folder to prevent filename collisions
            var extracted = importer.ExtractTextures(texFolder);
            AssetDatabase.Refresh();

            if (!extracted)
            {
                Debug.Log($"[Museum] ExtractTextures returned false for {fbxPath}; checking if textures already exist in {texFolder}.");
            }

            LocateExtractedTextures(texFolder, out var albedoPath, out var normalPath, out var metallicPath, out var roughnessPath);
            if (string.IsNullOrEmpty(albedoPath))
            {
                Debug.LogWarning($"[Museum] No albedo texture found in {texFolder} for {fbxPath}.");
                return null;
            }

            ConfigureTextureImporter(albedoPath, isNormalMap: false, isLinear: false);
            if (!string.IsNullOrEmpty(normalPath))
                ConfigureTextureImporter(normalPath, isNormalMap: true, isLinear: true);

            string metallicSmoothnessPath = null;
            if (!string.IsNullOrEmpty(metallicPath) || !string.IsNullOrEmpty(roughnessPath))
            {
                metallicSmoothnessPath = texFolder + "/" + safeName + "_MetallicSmoothness.png";
                if (BuildMetallicSmoothnessMap(metallicPath, roughnessPath, metallicSmoothnessPath))
                {
                    AssetDatabase.ImportAsset(metallicSmoothnessPath, ImportAssetOptions.ForceUpdate);
                    ConfigureTextureImporter(metallicSmoothnessPath, isNormalMap: false, isLinear: true, alphaIsTransparency: false);
                }
                else
                {
                    metallicSmoothnessPath = null;
                }
            }

            var albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            var normalTex = !string.IsNullOrEmpty(normalPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) : null;
            var metallicSmoothnessTex = !string.IsNullOrEmpty(metallicSmoothnessPath)
                ? AssetDatabase.LoadAssetAtPath<Texture2D>(metallicSmoothnessPath)
                : null;

            var matPath = matFolder + "/" + safeName + "_Mat.mat";
            var material = CreateOrUpdatePbrMaterial(matPath, albedoTex, normalTex, metallicSmoothnessTex);

            // Remap all embedded sub-materials in this FBX to our new URP PBR material
            var embeddedMaterials = FindEmbeddedMaterialNames(fbxPath);
            if (embeddedMaterials.Count == 0)
                embeddedMaterials.Add("material");

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var embeddedMatName in embeddedMaterials)
            {
                var identifier = new AssetImporter.SourceAssetIdentifier(typeof(Material), embeddedMatName);
                importer.AddRemap(identifier, material);
            }

            importer.SaveAndReimport();
            Debug.Log($"[Museum] Remapped {fbxPath} -> {matPath} (Albedo={(albedoTex != null)}, Normal={(normalTex != null)}, MetallicSmoothness={(metallicSmoothnessTex != null)})");
            return material;
        }

        static List<string> FindEmbeddedMaterialNames(string fbxPath)
        {
            var names = new List<string>();
            var subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            if (subAssets == null)
                return names;

            foreach (var asset in subAssets)
            {
                if (asset is Material mat && !string.IsNullOrEmpty(mat.name) && !names.Contains(mat.name))
                    names.Add(mat.name);
            }

            return names;
        }

        static void LocateExtractedTextures(
            string texFolder,
            out string albedoPath,
            out string normalPath,
            out string metallicPath,
            out string roughnessPath)
        {
            albedoPath = null;
            normalPath = null;
            metallicPath = null;
            roughnessPath = null;

            var fullDir = Path.GetFullPath(texFolder);
            if (!Directory.Exists(fullDir))
                return;

            var projectRoot = Path.GetFullPath(".").TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var files = Directory.GetFiles(fullDir, "*.*", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            foreach (var fullFile in files)
            {
                var ext = Path.GetExtension(fullFile).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".jpeg" && ext != ".png" && ext != ".tga" && ext != ".bmp" && ext != ".tif" && ext != ".tiff")
                    continue;

                var fileName = Path.GetFileName(fullFile);
                var lower = fileName.ToLowerInvariant();
                if (lower.EndsWith("_metallicsmoothness.png"))
                    continue;

                var assetPath = fullFile.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase)
                    ? fullFile.Substring(projectRoot.Length).Replace('\\', '/')
                    : (texFolder + "/" + fileName);
                if (lower.Contains("normal") || lower.Contains("_norm") || lower.Contains("_nrm"))
                {
                    normalPath = assetPath;
                }
                else if (lower.Contains("roughness") || lower.Contains("_rough"))
                {
                    roughnessPath = assetPath;
                }
                else if (lower.Contains("metallic") || lower.Contains("_metal"))
                {
                    metallicPath = assetPath;
                }
                else if (lower.Contains("albedo") || lower.Contains("basecolor") || lower.Contains("base_color") || lower.Contains("diffuse") || lower.Contains("color"))
                {
                    albedoPath = assetPath;
                }
                else if (string.IsNullOrEmpty(albedoPath))
                {
                    // Fallback: e.g. texture_pbr_20260108.jpeg (the primary base color map)
                    albedoPath = assetPath;
                }
            }
        }

        static void ConfigureTextureImporter(string assetPath, bool isNormalMap, bool isLinear, bool alphaIsTransparency = true)
        {
            var texImporter = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (texImporter == null)
                return;

            var changed = false;
            var desiredType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (texImporter.textureType != desiredType)
            {
                texImporter.textureType = desiredType;
                changed = true;
            }

            var desiredSrgb = !isLinear;
            if (texImporter.sRGBTexture != desiredSrgb)
            {
                texImporter.sRGBTexture = desiredSrgb;
                changed = true;
            }

            if (!isNormalMap && texImporter.alphaIsTransparency != alphaIsTransparency)
            {
                texImporter.alphaIsTransparency = alphaIsTransparency;
                changed = true;
            }

            if (texImporter.maxTextureSize > DefaultMaxTextureSize)
            {
                texImporter.maxTextureSize = DefaultMaxTextureSize;
                changed = true;
            }

            if (changed)
                texImporter.SaveAndReimport();
        }

        static bool BuildMetallicSmoothnessMap(string metallicAssetPath, string roughnessAssetPath, string outputAssetPath)
        {
            Texture2D metallicTex = null;
            Texture2D roughnessTex = null;
            Texture2D combined = null;

            try
            {
                if (!string.IsNullOrEmpty(metallicAssetPath))
                    metallicTex = LoadRawLinearTexture(metallicAssetPath);

                if (!string.IsNullOrEmpty(roughnessAssetPath))
                    roughnessTex = LoadRawLinearTexture(roughnessAssetPath);

                if (metallicTex == null && roughnessTex == null)
                    return false;

                var width = metallicTex != null ? metallicTex.width : roughnessTex.width;
                var height = metallicTex != null ? metallicTex.height : roughnessTex.height;

                var metallicPixels = metallicTex != null ? metallicTex.GetPixels32() : null;
                var roughnessPixels = roughnessTex != null ? roughnessTex.GetPixels32() : null;
                var sameSize = metallicTex != null && roughnessTex != null &&
                               metallicTex.width == roughnessTex.width &&
                               metallicTex.height == roughnessTex.height;

                var outPixels = new Color32[width * height];
                var rWidth = roughnessTex != null ? roughnessTex.width : 0;
                var rHeight = roughnessTex != null ? roughnessTex.height : 0;

                for (var y = 0; y < height; y++)
                {
                    var rowOffset = y * width;
                    for (var x = 0; x < width; x++)
                    {
                        var idx = rowOffset + x;
                        byte metalByte = metallicPixels != null ? metallicPixels[idx].r : (byte)0;

                        byte smoothByte;
                        if (roughnessPixels == null)
                        {
                            smoothByte = 128;
                        }
                        else if (sameSize || metallicPixels == null)
                        {
                            smoothByte = (byte)(255 - roughnessPixels[idx].r);
                        }
                        else
                        {
                            var rx = Mathf.Clamp((int)((float)x / width * rWidth), 0, rWidth - 1);
                            var ry = Mathf.Clamp((int)((float)y / height * rHeight), 0, rHeight - 1);
                            smoothByte = (byte)(255 - roughnessPixels[ry * rWidth + rx].r);
                        }

                        outPixels[idx] = new Color32(metalByte, metalByte, metalByte, smoothByte);
                    }
                }

                combined = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: true);
                combined.SetPixels32(outPixels);
                combined.Apply(false, false);

                var pngBytes = combined.EncodeToPNG();
                var fullOutPath = Path.GetFullPath(outputAssetPath);
                File.WriteAllBytes(fullOutPath, pngBytes);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Museum] Failed to build MetallicSmoothness map ({outputAssetPath}): {ex.Message}");
                return false;
            }
            finally
            {
                if (metallicTex != null) UnityEngine.Object.DestroyImmediate(metallicTex);
                if (roughnessTex != null) UnityEngine.Object.DestroyImmediate(roughnessTex);
                if (combined != null) UnityEngine.Object.DestroyImmediate(combined);
            }
        }

        static Texture2D LoadRawLinearTexture(string assetPath)
        {
            var fullPath = Path.GetFullPath(assetPath);
            if (!File.Exists(fullPath))
                return null;

            var bytes = File.ReadAllBytes(fullPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: true);
            if (!tex.LoadImage(bytes, markNonReadable: false))
            {
                UnityEngine.Object.DestroyImmediate(tex);
                return null;
            }

            return tex;
        }

        static Material CreateOrUpdatePbrMaterial(
            string matPath,
            Texture2D albedoTex,
            Texture2D normalTex,
            Texture2D metallicSmoothnessTex)
        {
            var urpShader = Shader.Find("Universal Render Pipeline/Lit");
            var isUrp = urpShader != null && GraphicsSettings.currentRenderPipeline != null;
            var targetShader = isUrp ? urpShader : Shader.Find("Standard");

            var material = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (material == null)
            {
                material = new Material(targetShader);
                AssetDatabase.CreateAsset(material, matPath);
            }
            else if (material.shader != targetShader)
            {
                material.shader = targetShader;
            }

            if (isUrp)
            {
                material.SetFloat("_Surface", 0f);
                material.SetColor("_BaseColor", Color.white);
                material.SetTexture("_BaseMap", albedoTex);

                if (normalTex != null)
                {
                    material.SetTexture("_BumpMap", normalTex);
                    material.SetFloat("_BumpScale", 1f);
                    material.EnableKeyword("_NORMALMAP");
                }
                else
                {
                    material.SetTexture("_BumpMap", null);
                    material.DisableKeyword("_NORMALMAP");
                }

                if (metallicSmoothnessTex != null)
                {
                    material.SetTexture("_MetallicGlossMap", metallicSmoothnessTex);
                    material.SetFloat("_Metallic", 1f);
                    material.SetFloat("_Smoothness", 1f);
                    material.SetFloat("_SmoothnessTextureChannel", 0f);
                    material.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                else
                {
                    material.SetTexture("_MetallicGlossMap", null);
                    material.SetFloat("_Metallic", 0f);
                    material.SetFloat("_Smoothness", 0.45f);
                    material.DisableKeyword("_METALLICSPECGLOSSMAP");
                }

                material.SetFloat("_SpecularHighlights", 1f);
                material.SetFloat("_EnvironmentReflections", 1f);
            }
            else
            {
                material.SetColor("_Color", Color.white);
                material.SetTexture("_MainTex", albedoTex);

                if (normalTex != null)
                {
                    material.SetTexture("_BumpMap", normalTex);
                    material.SetFloat("_BumpScale", 1f);
                    material.EnableKeyword("_NORMALMAP");
                }

                if (metallicSmoothnessTex != null)
                {
                    material.SetTexture("_MetallicGlossMap", metallicSmoothnessTex);
                    material.SetFloat("_Metallic", 1f);
                    material.SetFloat("_GlossMapScale", 1f);
                    material.EnableKeyword("_METALLICGLOSSMAP");
                }
            }

            // Enable emission keyword (black by default) so MuseumExhibit hover glow works cleanly without tinting albedo
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.black);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            EditorUtility.SetDirty(material);
            return material;
        }

        static int RefreshActiveSceneInstances(Dictionary<string, Material> remapByModelPath)
        {
            if (remapByModelPath.Count == 0)
                return 0;

            var activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
                return 0;

            var updatedRenderers = 0;
            var allRenderers = UnityEngine.Object.FindObjectsOfType<Renderer>(true);
            foreach (var r in allRenderers)
            {
                if (r == null)
                    continue;

                var prefabSource = PrefabUtility.GetCorrespondingObjectFromOriginalSource(r.gameObject);
                if (prefabSource == null)
                    continue;

                var assetPath = AssetDatabase.GetAssetPath(prefabSource);
                if (string.IsNullOrEmpty(assetPath) || !remapByModelPath.TryGetValue(assetPath, out var newMat))
                    continue;

                var mats = r.sharedMaterials;
                var changed = false;
                for (var i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != newMat)
                    {
                        mats[i] = newMat;
                        changed = true;
                    }
                }

                if (changed)
                {
                    r.sharedMaterials = mats;
                    EditorUtility.SetDirty(r);
                    updatedRenderers++;
                }
            }

            if (updatedRenderers > 0)
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                if (!string.IsNullOrEmpty(activeScene.path))
                    EditorSceneManager.SaveScene(activeScene);
            }

            return updatedRenderers;
        }

        static string SanitizeFolderName(string raw)
        {
            var cleaned = Regex.Replace(raw, @"[^A-Za-z0-9_]+", "_").Trim('_');
            return string.IsNullOrEmpty(cleaned) ? "Model" : cleaned;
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
