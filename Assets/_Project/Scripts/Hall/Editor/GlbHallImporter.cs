#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ArchaeologyMuseum.Editor
{
    /// <summary>
    /// Self-contained glTF 2.0 binary (.glb) Editor importer for architectural hall assets (e.g. zhanguan .glb).
    /// Extracts embedded PBR textures, converts glTF MetallicRoughness maps into Unity URP MetallicSmoothness maps,
    /// builds URP Lit materials (including transparent glass and emissive ceiling lights), converts SketchUp/glTF
    /// meshes into meter-normalized Unity Mesh assets, and assembles a ready-to-use Prefab.
    /// </summary>
    public static class GlbHallImporter
    {
        public const string DefaultGlbAssetPath = "Assets/_Project/Art/Hall/Models/zhanguan .glb";
        public const string DefaultOutputFolder = "Assets/_Project/Art/Hall/Models/Extracted/zhanguan";
        public const string DefaultPrefabAssetPath = DefaultOutputFolder + "/zhanguan_Hall.prefab";

        // SketchUp Collada/glTF exports store raw geometry in inches (1 inch = 0.0254 m).
        const float SketchUpInchesToMeters = 0.0254f;
        const int MaxImportedTextureSize = 2048;
        const string SealedEndMarkerName = "Hall_SealedEnd_WallPlaster";
        const float EndWallCaptureDepthMeters = 0.16f;

        [MenuItem("Archaeology Museum/Import Zhanguan GLB Hall")]
        public static void ImportZhanguanHallMenu()
        {
            var prefab = ImportOrLoadHallPrefab(DefaultGlbAssetPath, forceReimport: true);
            if (prefab != null)
            {
                EditorGUIUtility.PingObject(prefab);
                EditorUtility.DisplayDialog(
                    "展厅 GLB 导入完成",
                    $"已成功将 {DefaultGlbAssetPath} 解包并转换为 URP 展厅预制体：\n{DefaultPrefabAssetPath}\n\n包含全部网格、PBR 贴图（含法线与 MetallicSmoothness 合成贴图）以及玻璃/顶灯材质。",
                    "确定");
            }
        }

        public static GameObject ImportOrLoadHallPrefab(
            string glbAssetPath = DefaultGlbAssetPath,
            bool forceReimport = false)
        {
            if (!forceReimport)
            {
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultPrefabAssetPath);
                if (existing != null && existing.transform.Find(SealedEndMarkerName) != null)
                    return existing;
            }

            var fullGlbPath = Path.GetFullPath(glbAssetPath);
            if (!File.Exists(fullGlbPath))
            {
                Debug.LogError($"[Museum] GLB file not found at {glbAssetPath} ({fullGlbPath})");
                return null;
            }

            var texturesFolder = DefaultOutputFolder + "/Textures";
            var materialsFolder = DefaultOutputFolder + "/Materials";
            var meshesFolder = DefaultOutputFolder + "/Meshes";
            EnsureFolder(DefaultOutputFolder);
            EnsureFolder(texturesFolder);
            EnsureFolder(materialsFolder);
            EnsureFolder(meshesFolder);

            try
            {
                EditorUtility.DisplayProgressBar("Importing Zhanguan GLB Hall", "Reading GLB binary...", 0.05f);
                var glbBytes = File.ReadAllBytes(fullGlbPath);
                if (!TryParseGlbChunks(glbBytes, out var gltfJson, out var binOffset, out var binLength))
                {
                    Debug.LogError($"[Museum] Failed to parse GLB binary structure: {glbAssetPath}");
                    return null;
                }

                var root = JObject.Parse(gltfJson);
                var bufferViews = root["bufferViews"] as JArray ?? new JArray();
                var accessors = root["accessors"] as JArray ?? new JArray();
                var images = root["images"] as JArray ?? new JArray();
                var textures = root["textures"] as JArray ?? new JArray();
                var materialsJson = root["materials"] as JArray ?? new JArray();
                var meshesJson = root["meshes"] as JArray ?? new JArray();
                var nodesJson = root["nodes"] as JArray ?? new JArray();
                var scenesJson = root["scenes"] as JArray ?? new JArray();

                // 1. Extract all embedded images into Textures/
                EditorUtility.DisplayProgressBar("Importing Zhanguan GLB Hall", "Extracting embedded textures...", 0.15f);
                var extractedImagePaths = ExtractImages(glbBytes, binOffset, binLength, bufferViews, images, texturesFolder);
                AssetDatabase.Refresh();

                // 2. Build URP materials (including MetallicRoughness -> MetallicSmoothness conversion)
                EditorUtility.DisplayProgressBar("Importing Zhanguan GLB Hall", "Building URP PBR materials...", 0.45f);
                var unityMaterials = BuildUrpMaterials(
                    materialsJson,
                    textures,
                    extractedImagePaths,
                    texturesFolder,
                    materialsFolder);

                // 3. Collect mesh instances with full glTF world matrices
                var meshInstances = CollectSceneMeshInstances(scenesJson, nodesJson, root["scene"]?.Value<int>() ?? 0);

                // Determine unit scale (auto-detect SketchUp inches when horizontal span > 200 units)
                var unitScale = DetectUnitScale(glbBytes, binOffset, bufferViews, accessors, meshesJson, meshInstances);

                // Compute global center XZ and floor top Y so the hall sits cleanly at (0, 0, 0) in Prefab space
                ComputeHallNormalizationOffset(
                    glbBytes,
                    binOffset,
                    bufferViews,
                    accessors,
                    meshesJson,
                    materialsJson,
                    meshInstances,
                    unitScale,
                    out var centerOffset);

                // 4. Build Unity Mesh assets and assemble Prefab hierarchy
                EditorUtility.DisplayProgressBar("Importing Zhanguan GLB Hall", "Converting meshes & assembling Prefab...", 0.72f);
                var prefabRoot = new GameObject("Zhanguan_Hall");
                prefabRoot.isStatic = true;

                try
                {
                    var meshCounter = 0;
                    var builtParts = new List<(string MatName, Mesh SavedMesh, Material Mat)>();
                    var wallMinX = float.PositiveInfinity;
                    var wallMaxX = float.NegativeInfinity;
                    var wallMinZ = float.PositiveInfinity;
                    var wallMaxZ = float.NegativeInfinity;
                    var wallMaxY = 0f;

                    foreach (var instance in meshInstances)
                    {
                        if (instance.MeshIndex < 0 || instance.MeshIndex >= meshesJson.Count)
                            continue;

                        var meshObj = meshesJson[instance.MeshIndex] as JObject;
                        var primitives = meshObj?["primitives"] as JArray;
                        if (primitives == null)
                            continue;

                        for (var p = 0; p < primitives.Count; p++)
                        {
                            var prim = primitives[p] as JObject;
                            if (prim == null)
                                continue;

                            // Skip non-triangle primitives (e.g. SketchUp mode=1 LINES wireframe edges)
                            var mode = prim["mode"]?.Value<int>() ?? 4;
                            if (mode != 4)
                                continue;

                            var matIndex = prim["material"]?.Value<int>() ?? -1;
                            var matName = (matIndex >= 0 && matIndex < materialsJson.Count)
                                ? (materialsJson[matIndex]?["name"]?.Value<string>() ?? $"Mat_{matIndex}")
                                : $"Mesh_{instance.MeshIndex}_{p}";

                            var unityMesh = BuildUnityMesh(
                                glbBytes,
                                binOffset,
                                bufferViews,
                                accessors,
                                prim,
                                instance.WorldMatrix,
                                unitScale,
                                centerOffset,
                                matName);

                            if (unityMesh == null)
                                continue;

                            if (IsStructuralWallMaterial(matName))
                            {
                                var b = unityMesh.bounds;
                                if (b.min.x < wallMinX) wallMinX = b.min.x;
                                if (b.max.x > wallMaxX) wallMaxX = b.max.x;
                                if (b.min.z < wallMinZ) wallMinZ = b.min.z;
                                if (b.max.z > wallMaxZ) wallMaxZ = b.max.z;
                                if (b.max.y > wallMaxY) wallMaxY = b.max.y;
                            }

                            var partName = GetFriendlyPartName(matName, meshCounter++);
                            var meshAssetPath = meshesFolder + "/" + SanitizeName(partName) + ".asset";
                            SaveOrReplaceMeshAsset(unityMesh, meshAssetPath);
                            var savedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);

                            var partMat = (matIndex >= 0 && matIndex < unityMaterials.Length) ? unityMaterials[matIndex] : null;
                            builtParts.Add((matName, savedMesh, partMat));

                            var partGo = new GameObject(partName);
                            partGo.transform.SetParent(prefabRoot.transform, false);
                            partGo.isStatic = true;

                            var mf = partGo.AddComponent<MeshFilter>();
                            mf.sharedMesh = savedMesh;

                            var mr = partGo.AddComponent<MeshRenderer>();
                            if (partMat != null)
                                mr.sharedMaterial = partMat;

                            ConfigurePartRenderer(mr, matName);
                        }
                    }

                    // 5. Seal the open front end of the hall by mirroring the closed back end wall
                    //    (preserves the exact vaulted arch silhouette, wainscoting, plaster, and wood moldings)
                    if (!float.IsInfinity(wallMinX) && !float.IsInfinity(wallMaxX))
                    {
                        SealOpenHallEndByMirroring(
                            prefabRoot.transform,
                            builtParts,
                            meshesFolder,
                            wallMinX,
                            wallMaxX,
                            wallMinZ,
                            wallMaxZ,
                            wallMaxY);
                    }

                    var prefab = PrefabUtility.SaveAsPrefabAsset(prefabRoot, DefaultPrefabAssetPath);
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                    Debug.Log($"[Museum] Imported GLB hall ({glbAssetPath}) -> {DefaultPrefabAssetPath} (unitScale={unitScale:F4}, centerOffset={centerOffset}, openEndSealed=true)");
                    return prefab;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(prefabRoot);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Museum] Failed to import GLB hall {glbAssetPath}: {ex}");
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static bool TryParseGlbChunks(byte[] bytes, out string jsonText, out int binOffset, out int binLength)
        {
            jsonText = null;
            binOffset = 0;
            binLength = 0;

            if (bytes == null || bytes.Length < 20)
                return false;

            // "glTF" magic = 0x46546C67
            var magic = BitConverter.ToUInt32(bytes, 0);
            var version = BitConverter.ToUInt32(bytes, 4);
            if (magic != 0x46546C67u || version != 2u)
                return false;

            var offset = 12;
            while (offset + 8 <= bytes.Length)
            {
                var chunkLen = (int)BitConverter.ToUInt32(bytes, offset);
                var chunkType = BitConverter.ToUInt32(bytes, offset + 4);
                var dataStart = offset + 8;
                if (dataStart + chunkLen > bytes.Length)
                    break;

                if (chunkType == 0x4E4F534Au) // JSON
                {
                    jsonText = Encoding.UTF8.GetString(bytes, dataStart, chunkLen).TrimEnd('\0', ' ');
                }
                else if (chunkType == 0x004E4942u) // BIN
                {
                    binOffset = dataStart;
                    binLength = chunkLen;
                }

                offset = dataStart + chunkLen;
            }

            return !string.IsNullOrEmpty(jsonText) && binOffset > 0 && binLength > 0;
        }

        static string[] ExtractImages(
            byte[] glbBytes,
            int binOffset,
            int binLength,
            JArray bufferViews,
            JArray images,
            string texturesFolder)
        {
            var paths = new string[images.Count];
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (var i = 0; i < images.Count; i++)
            {
                var img = images[i] as JObject;
                if (img == null)
                    continue;

                var bvIndex = img["bufferView"]?.Value<int>() ?? -1;
                if (bvIndex < 0 || bvIndex >= bufferViews.Count)
                    continue;

                var bv = bufferViews[bvIndex] as JObject;
                var bvOffset = bv?["byteOffset"]?.Value<int>() ?? 0;
                var bvLength = bv?["byteLength"]?.Value<int>() ?? 0;
                if (bvLength <= 0 || bvOffset + bvLength > binLength)
                    continue;

                var mime = img["mimeType"]?.Value<string>() ?? "image/png";
                var ext = mime.IndexOf("jpeg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                          mime.IndexOf("jpg", StringComparison.OrdinalIgnoreCase) >= 0
                    ? ".jpg"
                    : ".png";

                var rawName = bv?["name"]?.Value<string>();
                if (string.IsNullOrEmpty(rawName))
                    rawName = img["name"]?.Value<string>();

                string fileName;
                if (!string.IsNullOrEmpty(rawName))
                {
                    var baseName = Path.GetFileNameWithoutExtension(rawName);
                    fileName = SanitizeName(baseName) + ext;
                }
                else
                {
                    fileName = $"Texture_{i:D2}{ext}";
                }

                if (!usedNames.Add(fileName))
                    fileName = Path.GetFileNameWithoutExtension(fileName) + $"_{i:D2}" + ext;

                var assetPath = texturesFolder + "/" + fileName;
                var fullOutPath = Path.GetFullPath(assetPath);

                // Write bytes if missing or size changed
                if (!File.Exists(fullOutPath) || new FileInfo(fullOutPath).Length != bvLength)
                {
                    var imgData = new byte[bvLength];
                    Buffer.BlockCopy(glbBytes, binOffset + bvOffset, imgData, 0, bvLength);
                    File.WriteAllBytes(fullOutPath, imgData);
                }

                paths[i] = assetPath;
            }

            return paths;
        }

        static Material[] BuildUrpMaterials(
            JArray materialsJson,
            JArray textures,
            string[] imagePaths,
            string texturesFolder,
            string materialsFolder)
        {
            var urpShader = Shader.Find("Universal Render Pipeline/Lit");
            var isUrp = urpShader != null && GraphicsSettings.currentRenderPipeline != null;
            var targetShader = isUrp ? urpShader : Shader.Find("Standard");

            var results = new Material[materialsJson.Count];

            for (var i = 0; i < materialsJson.Count; i++)
            {
                var matJson = materialsJson[i] as JObject;
                if (matJson == null)
                    continue;

                var matName = matJson["name"]?.Value<string>() ?? $"Material_{i}";
                var matPath = materialsFolder + "/" + SanitizeName(matName) + ".mat";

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

                var pbr = matJson["pbrMetallicRoughness"] as JObject;
                var baseColor = ReadColor(pbr?["baseColorFactor"] as JArray, Color.white);
                var metallicFactor = pbr?["metallicFactor"]?.Value<float>() ?? 1f;
                var roughnessFactor = pbr?["roughnessFactor"]?.Value<float>() ?? 1f;
                var alphaMode = matJson["alphaMode"]?.Value<string>() ?? "OPAQUE";
                var emissiveFactor = ReadColor(matJson["emissiveFactor"] as JArray, Color.black);
                var isBlend = string.Equals(alphaMode, "BLEND", StringComparison.OrdinalIgnoreCase);

                var baseTexPath = ResolveTextureImagePath(pbr?["baseColorTexture"] as JObject, textures, imagePaths);
                var normalTexPath = ResolveTextureImagePath(matJson["normalTexture"] as JObject, textures, imagePaths);
                var mrTexPath = ResolveTextureImagePath(pbr?["metallicRoughnessTexture"] as JObject, textures, imagePaths);

                if (!string.IsNullOrEmpty(baseTexPath))
                    ConfigureTextureImporter(baseTexPath, isNormal: false, isLinear: false);

                if (!string.IsNullOrEmpty(normalTexPath))
                    ConfigureTextureImporter(normalTexPath, isNormal: true, isLinear: true);

                string metallicSmoothnessPath = null;
                if (!string.IsNullOrEmpty(mrTexPath))
                {
                    metallicSmoothnessPath = texturesFolder + "/" + SanitizeName(matName) + "_MetallicSmoothness.png";
                    if (ConvertGltfMetallicRoughnessToUnity(mrTexPath, metallicSmoothnessPath, metallicFactor, roughnessFactor))
                    {
                        AssetDatabase.ImportAsset(metallicSmoothnessPath, ImportAssetOptions.ForceUpdate);
                        ConfigureTextureImporter(metallicSmoothnessPath, isNormal: false, isLinear: true, alphaIsTransparency: false);
                    }
                    else
                    {
                        metallicSmoothnessPath = null;
                    }
                }

                var baseTex = !string.IsNullOrEmpty(baseTexPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(baseTexPath) : null;
                var normalTex = !string.IsNullOrEmpty(normalTexPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalTexPath) : null;
                var msTex = !string.IsNullOrEmpty(metallicSmoothnessPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(metallicSmoothnessPath) : null;

                if (isUrp)
                {
                    if (isBlend)
                    {
                        material.SetFloat("_Surface", 1f);
                        material.SetFloat("_Blend", 0f);
                        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                        material.SetFloat("_ZWrite", 0f);
                        material.SetOverrideTag("RenderType", "Transparent");
                        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        material.SetShaderPassEnabled("ShadowCaster", false);
                        material.renderQueue = (int)RenderQueue.Transparent;
                    }
                    else
                    {
                        material.SetFloat("_Surface", 0f);
                        material.SetFloat("_SrcBlend", (float)BlendMode.One);
                        material.SetFloat("_DstBlend", (float)BlendMode.Zero);
                        material.SetFloat("_ZWrite", 1f);
                        material.SetOverrideTag("RenderType", "Opaque");
                        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        material.SetShaderPassEnabled("ShadowCaster", true);
                        material.renderQueue = (int)RenderQueue.Geometry;
                    }

                    material.SetColor("_BaseColor", baseColor);
                    material.SetTexture("_BaseMap", baseTex);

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

                    if (msTex != null)
                    {
                        material.SetTexture("_MetallicGlossMap", msTex);
                        material.SetFloat("_Metallic", 1f);
                        material.SetFloat("_Smoothness", 1f);
                        material.SetFloat("_SmoothnessTextureChannel", 0f);
                        material.EnableKeyword("_METALLICSPECGLOSSMAP");
                    }
                    else
                    {
                        material.SetTexture("_MetallicGlossMap", null);
                        material.SetFloat("_Metallic", Mathf.Clamp01(metallicFactor));
                        material.SetFloat("_Smoothness", Mathf.Clamp01(1f - roughnessFactor));
                        material.DisableKeyword("_METALLICSPECGLOSSMAP");
                    }

                    material.SetFloat("_SpecularHighlights", 1f);
                    material.SetFloat("_EnvironmentReflections", 1f);

                    var hasEmission = emissiveFactor.r > 0.01f || emissiveFactor.g > 0.01f || emissiveFactor.b > 0.01f;
                    if (hasEmission || string.Equals(matName, "Light", StringComparison.OrdinalIgnoreCase))
                    {
                        var boost = hasEmission ? emissiveFactor * 2.4f : new Color(1.6f, 1.48f, 1.25f, 1f);
                        boost.a = 1f;
                        material.EnableKeyword("_EMISSION");
                        material.SetColor("_EmissionColor", boost);
                        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    }
                    else
                    {
                        material.DisableKeyword("_EMISSION");
                        material.SetColor("_EmissionColor", Color.black);
                    }
                }
                else
                {
                    material.SetColor("_Color", baseColor);
                    material.SetTexture("_MainTex", baseTex);
                    if (normalTex != null)
                    {
                        material.SetTexture("_BumpMap", normalTex);
                        material.EnableKeyword("_NORMALMAP");
                    }
                    if (msTex != null)
                    {
                        material.SetTexture("_MetallicGlossMap", msTex);
                        material.SetFloat("_GlossMapScale", 1f);
                        material.EnableKeyword("_METALLICGLOSSMAP");
                    }
                    else
                    {
                        material.SetFloat("_Metallic", Mathf.Clamp01(metallicFactor));
                        material.SetFloat("_Glossiness", Mathf.Clamp01(1f - roughnessFactor));
                    }
                }

                EditorUtility.SetDirty(material);
                results[i] = material;
            }

            return results;
        }

        static string ResolveTextureImagePath(JObject texInfo, JArray textures, string[] imagePaths)
        {
            if (texInfo == null)
                return null;

            var texIdx = texInfo["index"]?.Value<int>() ?? -1;
            if (texIdx < 0 || texIdx >= textures.Count)
                return null;

            var imgIdx = textures[texIdx]?["source"]?.Value<int>() ?? -1;
            if (imgIdx < 0 || imgIdx >= imagePaths.Length)
                return null;

            return imagePaths[imgIdx];
        }

        static Color ReadColor(JArray arr, Color fallback)
        {
            if (arr == null || arr.Count < 3)
                return fallback;

            var r = arr[0].Value<float>();
            var g = arr[1].Value<float>();
            var b = arr[2].Value<float>();
            var a = arr.Count >= 4 ? arr[3].Value<float>() : 1f;
            return new Color(r, g, b, a);
        }

        /// <summary>
        /// Converts a glTF 2.0 MetallicRoughness map (G = roughness, B = metallic) into a Unity URP MetallicSmoothness PNG
        /// (R = metallic * metallicFactor, A = 1 - roughness * roughnessFactor).
        /// </summary>
        static bool ConvertGltfMetallicRoughnessToUnity(
            string srcAssetPath,
            string dstAssetPath,
            float metallicFactor,
            float roughnessFactor)
        {
            var fullSrc = Path.GetFullPath(srcAssetPath);
            if (!File.Exists(fullSrc))
                return false;

            Texture2D srcTex = null;
            Texture2D dstTex = null;
            try
            {
                var bytes = File.ReadAllBytes(fullSrc);
                srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: true);
                if (!srcTex.LoadImage(bytes, markNonReadable: false))
                    return false;

                var srcPixels = srcTex.GetPixels32();
                var dstPixels = new Color32[srcPixels.Length];
                var mFactor = Mathf.Clamp01(metallicFactor);
                var rFactor = Mathf.Clamp01(roughnessFactor);

                for (var i = 0; i < srcPixels.Length; i++)
                {
                    // glTF 2.0 spec: metallic is B channel, roughness is G channel
                    var metallic = (byte)Mathf.Clamp(Mathf.RoundToInt(srcPixels[i].b * mFactor), 0, 255);
                    var roughness = Mathf.Clamp01((srcPixels[i].g / 255f) * rFactor);
                    var smoothness = (byte)Mathf.Clamp(Mathf.RoundToInt((1f - roughness) * 255f), 0, 255);
                    dstPixels[i] = new Color32(metallic, metallic, metallic, smoothness);
                }

                dstTex = new Texture2D(srcTex.width, srcTex.height, TextureFormat.RGBA32, mipChain: false, linear: true);
                dstTex.SetPixels32(dstPixels);
                dstTex.Apply(false, false);

                File.WriteAllBytes(Path.GetFullPath(dstAssetPath), dstTex.EncodeToPNG());
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Museum] Failed converting metallicRoughness map ({srcAssetPath}): {ex.Message}");
                return false;
            }
            finally
            {
                if (srcTex != null) UnityEngine.Object.DestroyImmediate(srcTex);
                if (dstTex != null) UnityEngine.Object.DestroyImmediate(dstTex);
            }
        }

        static void ConfigureTextureImporter(string assetPath, bool isNormal, bool isLinear, bool alphaIsTransparency = true)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            var changed = false;
            var desiredType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != desiredType)
            {
                importer.textureType = desiredType;
                changed = true;
            }

            if (importer.sRGBTexture != !isLinear)
            {
                importer.sRGBTexture = !isLinear;
                changed = true;
            }

            if (importer.wrapMode != TextureWrapMode.Repeat)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                changed = true;
            }

            if (!isNormal && importer.alphaIsTransparency != alphaIsTransparency)
            {
                importer.alphaIsTransparency = alphaIsTransparency;
                changed = true;
            }

            if (importer.maxTextureSize > MaxImportedTextureSize)
            {
                importer.maxTextureSize = MaxImportedTextureSize;
                changed = true;
            }

            if (changed)
                importer.SaveAndReimport();
        }

        struct MeshInstance
        {
            public int MeshIndex;
            public Matrix4x4 WorldMatrix;
        }

        static List<MeshInstance> CollectSceneMeshInstances(JArray scenesJson, JArray nodesJson, int defaultScene)
        {
            var instances = new List<MeshInstance>();
            if (scenesJson.Count == 0)
                return instances;

            var sceneIdx = Mathf.Clamp(defaultScene, 0, scenesJson.Count - 1);
            var rootNodes = scenesJson[sceneIdx]?["nodes"] as JArray;
            if (rootNodes == null)
                return instances;

            for (var i = 0; i < rootNodes.Count; i++)
            {
                var nodeIdx = rootNodes[i].Value<int>();
                TraverseNode(nodeIdx, Matrix4x4.identity, nodesJson, instances);
            }

            return instances;
        }

        static void TraverseNode(int nodeIndex, Matrix4x4 parentWorld, JArray nodesJson, List<MeshInstance> instances)
        {
            if (nodeIndex < 0 || nodeIndex >= nodesJson.Count)
                return;

            var node = nodesJson[nodeIndex] as JObject;
            if (node == null)
                return;

            var local = ReadNodeMatrix(node);
            var world = parentWorld * local;

            if (node["mesh"] != null)
            {
                instances.Add(new MeshInstance
                {
                    MeshIndex = node["mesh"].Value<int>(),
                    WorldMatrix = world
                });
            }

            var children = node["children"] as JArray;
            if (children != null)
            {
                for (var i = 0; i < children.Count; i++)
                    TraverseNode(children[i].Value<int>(), world, nodesJson, instances);
            }
        }

        static Matrix4x4 ReadNodeMatrix(JObject node)
        {
            var mArr = node["matrix"] as JArray;
            if (mArr != null && mArr.Count == 16)
            {
                // glTF matrices are column-major; Unity Matrix4x4 indexer m[row, col] maps col*4 + row
                var m = new Matrix4x4();
                for (var col = 0; col < 4; col++)
                {
                    for (var row = 0; row < 4; row++)
                        m[row, col] = mArr[col * 4 + row].Value<float>();
                }
                return m;
            }

            var t = Vector3.zero;
            if (node["translation"] is JArray tArr && tArr.Count == 3)
                t = new Vector3(tArr[0].Value<float>(), tArr[1].Value<float>(), tArr[2].Value<float>());

            var r = Quaternion.identity;
            if (node["rotation"] is JArray rArr && rArr.Count == 4)
                r = new Quaternion(rArr[0].Value<float>(), rArr[1].Value<float>(), rArr[2].Value<float>(), rArr[3].Value<float>());

            var s = Vector3.one;
            if (node["scale"] is JArray sArr && sArr.Count == 3)
                s = new Vector3(sArr[0].Value<float>(), sArr[1].Value<float>(), sArr[2].Value<float>());

            return Matrix4x4.TRS(t, r, s);
        }

        static float DetectUnitScale(
            byte[] glbBytes,
            int binOffset,
            JArray bufferViews,
            JArray accessors,
            JArray meshesJson,
            List<MeshInstance> instances)
        {
            var hasAny = false;
            var min = Vector3.positiveInfinity;
            var max = Vector3.negativeInfinity;

            foreach (var inst in instances)
            {
                var prims = meshesJson[inst.MeshIndex]?["primitives"] as JArray;
                if (prims == null) continue;
                foreach (JObject prim in prims)
                {
                    if ((prim["mode"]?.Value<int>() ?? 4) != 4) continue;
                    var posIdx = prim["attributes"]?["POSITION"]?.Value<int>() ?? -1;
                    if (posIdx < 0) continue;

                    var verts = ReadVec3Accessor(glbBytes, binOffset, bufferViews, accessors, posIdx);
                    for (var i = 0; i < verts.Length; i++)
                    {
                        var p = inst.WorldMatrix.MultiplyPoint3x4(verts[i]);
                        min = Vector3.Min(min, p);
                        max = Vector3.Max(max, p);
                        hasAny = true;
                    }
                }
            }

            if (!hasAny)
                return 1f;

            var maxSpan = Mathf.Max(max.x - min.x, Mathf.Max(max.y - min.y, max.z - min.z));
            // SketchUp exports in inches (~1400 raw units for a 36 m hall)
            return maxSpan > 200f ? SketchUpInchesToMeters : 1f;
        }

        static void ComputeHallNormalizationOffset(
            byte[] glbBytes,
            int binOffset,
            JArray bufferViews,
            JArray accessors,
            JArray meshesJson,
            JArray materialsJson,
            List<MeshInstance> instances,
            float unitScale,
            out Vector3 centerOffset)
        {
            var minX = float.PositiveInfinity;
            var maxX = float.NegativeInfinity;
            var minZ = float.PositiveInfinity;
            var maxZ = float.NegativeInfinity;
            var floorTopY = 0f;
            var foundFloor = false;

            foreach (var inst in instances)
            {
                var prims = meshesJson[inst.MeshIndex]?["primitives"] as JArray;
                if (prims == null) continue;
                foreach (JObject prim in prims)
                {
                    if ((prim["mode"]?.Value<int>() ?? 4) != 4) continue;
                    var matIdx = prim["material"]?.Value<int>() ?? -1;
                    var matName = (matIdx >= 0 && matIdx < materialsJson.Count)
                        ? (materialsJson[matIdx]?["name"]?.Value<string>() ?? "")
                        : "";

                    if (string.Equals(matName, "blackout", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var posIdx = prim["attributes"]?["POSITION"]?.Value<int>() ?? -1;
                    if (posIdx < 0) continue;

                    var verts = ReadVec3Accessor(glbBytes, binOffset, bufferViews, accessors, posIdx);
                    var isConcreteFloor = string.Equals(matName, "Concrete", StringComparison.OrdinalIgnoreCase);

                    for (var i = 0; i < verts.Length; i++)
                    {
                        var p = inst.WorldMatrix.MultiplyPoint3x4(verts[i]) * unitScale;
                        var ux = -p.x;
                        var uy = p.y;
                        var uz = p.z;

                        if (ux < minX) minX = ux;
                        if (ux > maxX) maxX = ux;
                        if (uz < minZ) minZ = uz;
                        if (uz > maxZ) maxZ = uz;

                        if (isConcreteFloor)
                        {
                            if (!foundFloor || uy > floorTopY)
                            {
                                floorTopY = uy;
                                foundFloor = true;
                            }
                        }
                    }
                }
            }

            if (float.IsInfinity(minX))
            {
                centerOffset = Vector3.zero;
                return;
            }

            centerOffset = new Vector3(
                (minX + maxX) * 0.5f,
                foundFloor ? floorTopY : 0f,
                (minZ + maxZ) * 0.5f);
        }

        static Mesh BuildUnityMesh(
            byte[] glbBytes,
            int binOffset,
            JArray bufferViews,
            JArray accessors,
            JObject prim,
            Matrix4x4 worldMatrix,
            float unitScale,
            Vector3 centerOffset,
            string meshName)
        {
            var attrs = prim["attributes"] as JObject;
            if (attrs == null || attrs["POSITION"] == null)
                return null;

            var posIdx = attrs["POSITION"].Value<int>();
            var rawPositions = ReadVec3Accessor(glbBytes, binOffset, bufferViews, accessors, posIdx);
            if (rawPositions == null || rawPositions.Length == 0)
                return null;

            var count = rawPositions.Length;
            var positions = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                var wp = worldMatrix.MultiplyPoint3x4(rawPositions[i]) * unitScale;
                // Convert glTF right-handed -> Unity left-handed by negating X, then center hall XZ and ground floor at Y=0
                positions[i] = new Vector3(-wp.x, wp.y, wp.z) - centerOffset;
            }

            Vector3[] normals = null;
            if (attrs["NORMAL"] != null)
            {
                var rawNormals = ReadVec3Accessor(glbBytes, binOffset, bufferViews, accessors, attrs["NORMAL"].Value<int>());
                if (rawNormals != null && rawNormals.Length == count)
                {
                    normals = new Vector3[count];
                    for (var i = 0; i < count; i++)
                    {
                        var wn = worldMatrix.MultiplyVector(rawNormals[i]).normalized;
                        normals[i] = new Vector3(-wn.x, wn.y, wn.z);
                    }
                }
            }

            Vector2[] uvs = null;
            if (attrs["TEXCOORD_0"] != null)
            {
                var rawUvs = ReadVec2Accessor(glbBytes, binOffset, bufferViews, accessors, attrs["TEXCOORD_0"].Value<int>());
                if (rawUvs != null && rawUvs.Length == count)
                {
                    uvs = new Vector2[count];
                    for (var i = 0; i < count; i++)
                    {
                        // glTF UV origin is top-left; Unity UV origin is bottom-left
                        uvs[i] = new Vector2(rawUvs[i].x, 1f - rawUvs[i].y);
                    }
                }
            }

            Vector4[] tangents = null;
            if (attrs["TANGENT"] != null)
            {
                var rawTangents = ReadVec4Accessor(glbBytes, binOffset, bufferViews, accessors, attrs["TANGENT"].Value<int>());
                if (rawTangents != null && rawTangents.Length == count)
                {
                    tangents = new Vector4[count];
                    for (var i = 0; i < count; i++)
                    {
                        var wt = worldMatrix.MultiplyVector(new Vector3(rawTangents[i].x, rawTangents[i].y, rawTangents[i].z)).normalized;
                        // X-reflection and V-flip both negate bitangent, cancelling out so tangent.w sign is preserved
                        tangents[i] = new Vector4(-wt.x, wt.y, wt.z, rawTangents[i].w);
                    }
                }
            }

            int[] indices;
            if (prim["indices"] != null)
            {
                var rawIndices = ReadIndexAccessor(glbBytes, binOffset, bufferViews, accessors, prim["indices"].Value<int>());
                indices = new int[rawIndices.Length];
                // Reverse triangle winding for left-handed conversion
                for (var i = 0; i + 2 < rawIndices.Length; i += 3)
                {
                    indices[i] = rawIndices[i];
                    indices[i + 1] = rawIndices[i + 2];
                    indices[i + 2] = rawIndices[i + 1];
                }
            }
            else
            {
                indices = new int[count];
                for (var i = 0; i + 2 < count; i += 3)
                {
                    indices[i] = i;
                    indices[i + 1] = i + 2;
                    indices[i + 2] = i + 1;
                }
            }

            var mesh = new Mesh
            {
                name = meshName,
                indexFormat = count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };

            mesh.vertices = positions;
            if (normals != null) mesh.normals = normals;
            if (uvs != null) mesh.uv = uvs;
            if (tangents != null) mesh.tangents = tangents;
            mesh.triangles = indices;

            if (normals == null)
                mesh.RecalculateNormals();
            if (tangents == null && uvs != null)
                mesh.RecalculateTangents();

            mesh.RecalculateBounds();
            mesh.Optimize();
            return mesh;
        }

        static Vector3[] ReadVec3Accessor(byte[] bytes, int binOffset, JArray bufferViews, JArray accessors, int accIdx)
        {
            var acc = accessors[accIdx] as JObject;
            var bv = bufferViews[acc["bufferView"].Value<int>()] as JObject;
            var count = acc["count"].Value<int>();
            var start = binOffset + (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);
            var stride = bv["byteStride"]?.Value<int>() ?? 12;

            var result = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                var o = start + i * stride;
                result[i] = new Vector3(
                    BitConverter.ToSingle(bytes, o),
                    BitConverter.ToSingle(bytes, o + 4),
                    BitConverter.ToSingle(bytes, o + 8));
            }
            return result;
        }

        static Vector2[] ReadVec2Accessor(byte[] bytes, int binOffset, JArray bufferViews, JArray accessors, int accIdx)
        {
            var acc = accessors[accIdx] as JObject;
            var bv = bufferViews[acc["bufferView"].Value<int>()] as JObject;
            var count = acc["count"].Value<int>();
            var start = binOffset + (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);
            var stride = bv["byteStride"]?.Value<int>() ?? 8;

            var result = new Vector2[count];
            for (var i = 0; i < count; i++)
            {
                var o = start + i * stride;
                result[i] = new Vector2(
                    BitConverter.ToSingle(bytes, o),
                    BitConverter.ToSingle(bytes, o + 4));
            }
            return result;
        }

        static Vector4[] ReadVec4Accessor(byte[] bytes, int binOffset, JArray bufferViews, JArray accessors, int accIdx)
        {
            var acc = accessors[accIdx] as JObject;
            var bv = bufferViews[acc["bufferView"].Value<int>()] as JObject;
            var count = acc["count"].Value<int>();
            var start = binOffset + (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);
            var stride = bv["byteStride"]?.Value<int>() ?? 16;

            var result = new Vector4[count];
            for (var i = 0; i < count; i++)
            {
                var o = start + i * stride;
                result[i] = new Vector4(
                    BitConverter.ToSingle(bytes, o),
                    BitConverter.ToSingle(bytes, o + 4),
                    BitConverter.ToSingle(bytes, o + 8),
                    BitConverter.ToSingle(bytes, o + 12));
            }
            return result;
        }

        static int[] ReadIndexAccessor(byte[] bytes, int binOffset, JArray bufferViews, JArray accessors, int accIdx)
        {
            var acc = accessors[accIdx] as JObject;
            var bv = bufferViews[acc["bufferView"].Value<int>()] as JObject;
            var count = acc["count"].Value<int>();
            var componentType = acc["componentType"].Value<int>();
            var start = binOffset + (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);

            var result = new int[count];
            if (componentType == 5125) // UNSIGNED_INT
            {
                for (var i = 0; i < count; i++)
                    result[i] = (int)BitConverter.ToUInt32(bytes, start + i * 4);
            }
            else if (componentType == 5123) // UNSIGNED_SHORT
            {
                for (var i = 0; i < count; i++)
                    result[i] = BitConverter.ToUInt16(bytes, start + i * 2);
            }
            else if (componentType == 5121) // UNSIGNED_BYTE
            {
                for (var i = 0; i < count; i++)
                    result[i] = bytes[start + i];
            }

            return result;
        }

        static bool IsStructuralWallMaterial(string matName)
        {
            if (string.IsNullOrEmpty(matName))
                return false;

            return string.Equals(matName, "WallPlaster", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(matName, "Concrete1", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(matName, "Wood08-basecolor", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(matName, "Plaster", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsEndWallMirrorCandidate(string matName)
        {
            return IsStructuralWallMaterial(matName) ||
                   string.Equals(matName, "blackout", StringComparison.OrdinalIgnoreCase);
        }

        static void SealOpenHallEndByMirroring(
            Transform prefabRoot,
            List<(string MatName, Mesh SavedMesh, Material Mat)> builtParts,
            string meshesFolder,
            float wallMinX,
            float wallMaxX,
            float wallMinZ,
            float wallMaxZ,
            float wallMaxY)
        {
            var mirrorPlaneX = (wallMinX + wallMaxX) * 0.5f;
            var closedEndThresholdX = wallMinX + EndWallCaptureDepthMeters;
            var openEndThresholdX = wallMaxX - EndWallCaptureDepthMeters;

            var sealedPartsCount = 0;
            foreach (var part in builtParts)
            {
                if (part.SavedMesh == null || !IsEndWallMirrorCandidate(part.MatName))
                    continue;

                var mirroredMesh = BuildMirroredEndWallMesh(
                    part.SavedMesh,
                    mirrorPlaneX,
                    closedEndThresholdX,
                    openEndThresholdX,
                    $"Hall_SealedEnd_{SanitizeName(part.MatName)}");

                if (mirroredMesh == null)
                    continue;

                var sealPartName = $"Hall_SealedEnd_{SanitizeName(part.MatName)}";
                var meshAssetPath = meshesFolder + "/" + sealPartName + ".asset";
                SaveOrReplaceMeshAsset(mirroredMesh, meshAssetPath);
                var savedSealMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);

                var sealGo = new GameObject(sealPartName);
                sealGo.transform.SetParent(prefabRoot, false);
                sealGo.isStatic = true;

                var mf = sealGo.AddComponent<MeshFilter>();
                mf.sharedMesh = savedSealMesh;

                var mr = sealGo.AddComponent<MeshRenderer>();
                if (part.Mat != null)
                    mr.sharedMaterial = part.Mat;

                ConfigurePartRenderer(mr, part.MatName);
                sealedPartsCount++;
            }

            // Always add a thick solid BoxCollider flush with the sealed end wall so players cannot walk or fall past it
            var wallWidthZ = Mathf.Max(4f, (wallMaxZ - wallMinZ) + 0.6f);
            var wallHeightY = Mathf.Max(4f, wallMaxY + 1.0f);
            var colliderGo = new GameObject("Hall_SealedEnd_Collider");
            colliderGo.transform.SetParent(prefabRoot, false);
            colliderGo.transform.localPosition = new Vector3(wallMaxX + 0.25f, wallHeightY * 0.5f, (wallMinZ + wallMaxZ) * 0.5f);
            colliderGo.isStatic = true;

            var box = colliderGo.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(0.55f, wallHeightY, wallWidthZ);
            box.isTrigger = false;

            Debug.Log($"[Museum] Sealed open hall end by mirroring {sealedPartsCount} architectural layer(s) across X={mirrorPlaneX:F3} onto X={wallMaxX:F3}.");
        }

        static Mesh BuildMirroredEndWallMesh(
            Mesh sourceMesh,
            float mirrorPlaneX,
            float closedEndThresholdX,
            float openEndThresholdX,
            string meshName)
        {
            var srcVerts = sourceMesh.vertices;
            var srcTris = sourceMesh.triangles;
            if (srcVerts == null || srcVerts.Length == 0 || srcTris == null || srcTris.Length < 3)
                return null;

            // Only mirror if the open end (+X) currently has no end-wall triangles of this material
            var openEndTriCount = 0;
            var closedEndTriIndices = new List<int>();
            for (var i = 0; i + 2 < srcTris.Length; i += 3)
            {
                var i0 = srcTris[i];
                var i1 = srcTris[i + 1];
                var i2 = srcTris[i + 2];
                var x0 = srcVerts[i0].x;
                var x1 = srcVerts[i1].x;
                var x2 = srcVerts[i2].x;

                if (x0 >= openEndThresholdX && x1 >= openEndThresholdX && x2 >= openEndThresholdX)
                    openEndTriCount++;

                if (x0 <= closedEndThresholdX && x1 <= closedEndThresholdX && x2 <= closedEndThresholdX)
                {
                    closedEndTriIndices.Add(i0);
                    closedEndTriIndices.Add(i1);
                    closedEndTriIndices.Add(i2);
                }
            }

            if (openEndTriCount > 0 || closedEndTriIndices.Count == 0)
                return null;

            var srcNormals = sourceMesh.normals;
            var srcUvs = sourceMesh.uv;
            var srcTangents = sourceMesh.tangents;
            var hasNormals = srcNormals != null && srcNormals.Length == srcVerts.Length;
            var hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;
            var hasTangents = srcTangents != null && srcTangents.Length == srcVerts.Length;

            var remap = new Dictionary<int, int>();
            var newVerts = new List<Vector3>();
            var newNormals = hasNormals ? new List<Vector3>() : null;
            var newUvs = hasUvs ? new List<Vector2>() : null;
            var newTangents = hasTangents ? new List<Vector4>() : null;
            var newTris = new List<int>(closedEndTriIndices.Count);

            int GetOrAddMirroredVert(int oldIdx)
            {
                if (remap.TryGetValue(oldIdx, out var mapped))
                    return mapped;

                var v = srcVerts[oldIdx];
                mapped = newVerts.Count;
                remap[oldIdx] = mapped;

                // Mirror across X = mirrorPlaneX
                newVerts.Add(new Vector3(2f * mirrorPlaneX - v.x, v.y, v.z));
                if (hasNormals)
                {
                    var n = srcNormals[oldIdx];
                    newNormals.Add(new Vector3(-n.x, n.y, n.z));
                }
                if (hasUvs)
                {
                    newUvs.Add(srcUvs[oldIdx]);
                }
                if (hasTangents)
                {
                    var t = srcTangents[oldIdx];
                    // Mirroring X without flipping UVs flips bitangent handedness, so negate tangent.w
                    newTangents.Add(new Vector4(-t.x, t.y, t.z, -t.w));
                }

                return mapped;
            }

            // Reverse triangle winding (i0, i2, i1) to preserve outward/inward facing after X reflection
            for (var i = 0; i + 2 < closedEndTriIndices.Count; i += 3)
            {
                var m0 = GetOrAddMirroredVert(closedEndTriIndices[i]);
                var m1 = GetOrAddMirroredVert(closedEndTriIndices[i + 1]);
                var m2 = GetOrAddMirroredVert(closedEndTriIndices[i + 2]);
                newTris.Add(m0);
                newTris.Add(m2);
                newTris.Add(m1);
            }

            var mesh = new Mesh
            {
                name = meshName,
                indexFormat = newVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(newVerts);
            if (hasNormals) mesh.SetNormals(newNormals);
            if (hasUvs) mesh.SetUVs(0, newUvs);
            if (hasTangents) mesh.SetTangents(newTangents);
            mesh.SetTriangles(newTris, 0);

            if (!hasNormals)
                mesh.RecalculateNormals();
            if (!hasTangents && hasUvs)
                mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.Optimize();
            return mesh;
        }

        static void ConfigurePartRenderer(MeshRenderer mr, string matName)
        {
            var lower = matName.ToLowerInvariant();
            if (lower == "blackout" || lower == "window" || lower == "light" || lower == "material" || lower == "plaster")
            {
                // Disable shadow casting on outer shell, ceiling vault, glass windows, and ceiling lamps
                // so the gallery directional and interior lights illuminate exhibits cleanly.
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = lower == "plaster";
            }
            else if (lower == "concrete")
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }
            else
            {
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }
        }

        static string GetFriendlyPartName(string matName, int index)
        {
            switch (matName)
            {
                case "Wood08-basecolor": return "Hall_WoodTrim";
                case "Concrete": return "Hall_Floor_Concrete";
                case "blackout": return "Hall_OuterBackdrop";
                case "Plaster": return "Hall_VaultedCeiling";
                case "WallPlaster": return "Hall_UpperWalls";
                case "Concrete1": return "Hall_LowerWainscot";
                case "window": return "Hall_Windows";
                case "Light": return "Hall_CeilingLights";
                case "material": return "Hall_LightBacking";
                default: return $"Hall_Part_{index:D2}_{SanitizeName(matName)}";
            }
        }

        static void SaveOrReplaceMeshAsset(Mesh mesh, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, assetPath);
            }
        }

        static string SanitizeName(string raw)
        {
            var cleaned = Regex.Replace(raw ?? "Asset", @"[^A-Za-z0-9_\-]+", "_").Trim('_');
            return string.IsNullOrEmpty(cleaned) ? "Asset" : cleaned;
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
