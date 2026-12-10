using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using DotsAnimationToolkit.Authoring;

namespace StitchPunk.Editor.ContentAuthoring
{
    // A115 X4: test-filler garment sheets. Packs each garment's part textures into one sheet so the
    // pieces share one material and can merge into one mesh; the owner's real atlas replaces this.
    public static class CitizenFillerSheets
    {
        private const string RigPath = "Assets/ScriptableObjects/Animations/NewRig.asset";
        private const string PrefabPath = "Assets/Prefabs/Units/MaleCitizen.prefab";
        private const string FillerFolder = "Assets/Art/CutoutSheets/CitizenFiller";
        private const string MeshFolder = "Assets/Art/CutoutSheets/CitizenFiller/Meshes";
        private const string SourcesJsonPath = "Assets/Art/CutoutSheets/CitizenFiller/sources.json";
        private const int SheetPaddingPixels = 2;
        private const int SheetMaxSize = 2048;

        // The filler body has no drawn art, so every piece gets a stand-in texture with the three layers a real
        // garment sheet would have (whole piece, a centre stripe, a small disc). Real art replaces these cells.
        private const int LayerCellSizeInTexels = 64;
        private const int LayerMaskPixelsPerTexel = 4;

        private sealed class GarmentDefinition
        {
            public readonly string name;
            public readonly string[] memberNames;

            public GarmentDefinition(string garmentName, string[] garmentMemberNames)
            {
                name = garmentName;
                memberNames = garmentMemberNames;
            }
        }

        // UPS-D10: the body is one mesh and one draw. Each garment is a colour region of it, in this order
        // (region 0 takes the material's main colour, the rest Region Colour B, C, D).
        private const string BodyGroupName = "Body";

        private static readonly GarmentDefinition[] Garments =
        {
            new GarmentDefinition("Jacket", new string[]
            {
                "Torso", "LeftJacket", "RightJacket", "RightJacketInside",
                "LeftUpperArm", "LeftLowerArm", "RightUpperArm", "RightLowerArm",
                // UPS-D12: the neck is part of the torso; the head rides the neck bone.
                "Neck",
            }),
            new GarmentDefinition("Trousers", new string[]
            {
                "Pelvis", "Belt", "LeftUpperLeg", "LeftLowerLeg", "RightUpperLeg", "RightLowerLeg",
                // UPS-D11: the bulge is part of the trousers (the prefab node is spelled Buldge).
                "Buldge",
            }),
            new GarmentDefinition("Feet", new string[] { "LeftFoot", "RightFoot" }),
            new GarmentDefinition("Hands", new string[] { "LeftHand", "RightHand" }),
        };

        [System.Serializable]
        private sealed class SourceEntry
        {
            public string memberName = string.Empty;
            public string materialGuid = string.Empty;
            public string meshGuid = string.Empty;
            public long meshLocalFileId;
        }

        [System.Serializable]
        private sealed class SourceRecord
        {
            public List<SourceEntry> entries = new List<SourceEntry>();
        }

        private sealed class PackedMember
        {
            public Transform memberTransform;
            public SourceEntry sourceEntry;
            public Material originalMaterial;
            public Mesh originalMesh;
        }

        [MenuItem("Stitch Punk/Content Authoring/A115 X4 - Pack Filler Garment Sheets")]
        public static void PackFillerGarmentSheets()
        {
            EnsureFolder(FillerFolder);
            EnsureFolder(MeshFolder);

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                SourceRecord record = LoadRecord();
                RecordMissingOriginals(prefabRoot, record);
                File.WriteAllText(SourcesJsonPath, JsonUtility.ToJson(record, true));
                AssetDatabase.ImportAsset(SourcesJsonPath);

                List<string> everyBodyPieceName = new List<string>();
                for (int garmentIndex = 0; garmentIndex < Garments.Length; garmentIndex++)
                {
                    everyBodyPieceName.AddRange(Garments[garmentIndex].memberNames);
                }
                PackGarment(prefabRoot, new GarmentDefinition(BodyGroupName, everyBodyPieceName.ToArray()), record);

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("Stitch Punk/Content Authoring/A115 X4 - Restore Original Garment Materials")]
        public static void RestoreOriginals()
        {
            SourceRecord record = LoadRecord();
            if (record.entries.Count == 0)
            {
                Debug.LogWarning("[CitizenFillerSheets] No sources.json record; nothing to restore.");
                return;
            }

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                for (int entryIndex = 0; entryIndex < record.entries.Count; entryIndex++)
                {
                    SourceEntry entry = record.entries[entryIndex];
                    Transform memberTransform = FindByName(prefabRoot.transform, entry.memberName);
                    if (memberTransform == null)
                    {
                        Debug.LogWarning("[CitizenFillerSheets] Restore: no node named " + entry.memberName);
                        continue;
                    }

                    MeshFilter meshFilter = memberTransform.GetComponent<MeshFilter>();
                    MeshRenderer meshRenderer = memberTransform.GetComponent<MeshRenderer>();
                    Mesh originalMesh = LoadRecordedMesh(entry);
                    Material originalMaterial = LoadRecordedMaterial(entry);
                    if (meshFilter != null && originalMesh != null)
                    {
                        meshFilter.sharedMesh = originalMesh;
                    }
                    if (meshRenderer != null && originalMaterial != null)
                    {
                        meshRenderer.sharedMaterial = originalMaterial;
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            AssetDatabase.SaveAssets();
        }

        [MenuItem("Stitch Punk/Content Authoring/A115 X4 - Write Merge Groups")]
        public static void WriteMergeGroups()
        {
            RigAsset rig = AssetDatabase.LoadAssetAtPath<RigAsset>(RigPath);
            if (rig == null)
            {
                Debug.LogError("[CitizenFillerSheets] No RigAsset at " + RigPath);
                return;
            }

            rig.EnsureStableIds();
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Dictionary<Transform, uint> targetIdByTransform = new Dictionary<Transform, uint>();
                for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
                {
                    RigTargetDefinition target = rig.targets[targetIndex];
                    Transform targetTransform = string.IsNullOrEmpty(target.sourceNodePath)
                        ? prefabRoot.transform
                        : prefabRoot.transform.Find(target.sourceNodePath);
                    if (targetTransform != null && !targetIdByTransform.ContainsKey(targetTransform))
                    {
                        targetIdByTransform.Add(targetTransform, target.Id.Value);
                    }
                }

                List<RigMergeGroup> groups = new List<RigMergeGroup>();
                RigMergeGroup bodyGroup = new RigMergeGroup();
                bodyGroup.displayName = BodyGroupName;
                bodyGroup.material = AssetDatabase.LoadAssetAtPath<Material>(FillerFolder + "/" + BodyGroupName + ".mat");
                if (bodyGroup.material == null)
                {
                    Debug.LogWarning("[CitizenFillerSheets] " + BodyGroupName + ": material missing, run the pack step first.");
                }

                for (int garmentIndex = 0; garmentIndex < Garments.Length; garmentIndex++)
                {
                    GarmentDefinition garment = Garments[garmentIndex];
                    RigMergeColourRegion region = new RigMergeColourRegion();
                    region.displayName = garment.name;
                    region.tintMode = RigMergeRegionTintMode.TintedLayers;
                    for (int memberIndex = 0; memberIndex < garment.memberNames.Length; memberIndex++)
                    {
                        Transform memberTransform = FindByName(prefabRoot.transform, garment.memberNames[memberIndex]);
                        if (memberTransform == null)
                        {
                            Debug.LogWarning("[CitizenFillerSheets] " + garment.name + ": no node named " + garment.memberNames[memberIndex]);
                            continue;
                        }

                        uint targetId;
                        if (targetIdByTransform.TryGetValue(memberTransform, out targetId))
                        {
                            bodyGroup.memberTargetIds.Add(targetId);
                            region.memberTargetIds.Add(targetId);
                        }
                        else
                        {
                            string nodePath = AnimationUtility.CalculateTransformPath(memberTransform, prefabRoot.transform);
                            bodyGroup.memberNodePaths.Add(nodePath);
                            region.memberNodePaths.Add(nodePath);
                        }
                    }

                    bodyGroup.colourRegions.Add(region);
                    Debug.Log("[CitizenFillerSheets] region " + garment.name + ": " + region.memberTargetIds.Count
                        + " targets, " + region.memberNodePaths.Count + " non-target pieces");
                }

                groups.Add(bodyGroup);

                rig.mergeGroups = groups;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            rig.EnsureStableIds();
            EditorUtility.SetDirty(rig);
            AssetDatabase.SaveAssetIfDirty(rig);
        }

        private static void PackGarment(GameObject prefabRoot, GarmentDefinition garment, SourceRecord record)
        {
            List<PackedMember> members = new List<PackedMember>();
            for (int memberIndex = 0; memberIndex < garment.memberNames.Length; memberIndex++)
            {
                string memberName = garment.memberNames[memberIndex];
                Transform memberTransform = FindByName(prefabRoot.transform, memberName);
                if (memberTransform == null)
                {
                    Debug.LogWarning("[CitizenFillerSheets] " + garment.name + ": no node named " + memberName);
                    continue;
                }

                SourceEntry entry = FindEntry(record, memberName);
                if (entry == null || memberTransform.GetComponent<MeshFilter>() == null
                    || memberTransform.GetComponent<MeshRenderer>() == null)
                {
                    Debug.LogWarning("[CitizenFillerSheets] " + garment.name + ": " + memberName + " has no recorded original or no mesh renderer, skipped.");
                    continue;
                }

                PackedMember packed = new PackedMember();
                packed.memberTransform = memberTransform;
                packed.sourceEntry = entry;
                packed.originalMaterial = LoadRecordedMaterial(entry);
                packed.originalMesh = LoadRecordedMesh(entry);
                if (packed.originalMesh == null)
                {
                    Debug.LogWarning("[CitizenFillerSheets] " + garment.name + ": original mesh of " + memberName + " not found, skipped.");
                    continue;
                }

                members.Add(packed);
            }

            if (members.Count == 0)
            {
                return;
            }

            Material sourceMaterial = null;
            for (int memberIndex = 0; memberIndex < members.Count && sourceMaterial == null; memberIndex++)
            {
                sourceMaterial = members[memberIndex].originalMaterial;
            }
            if (sourceMaterial == null)
            {
                Debug.LogWarning("[CitizenFillerSheets] " + garment.name + ": no member has a material, skipped.");
                return;
            }

            WarnIfMaterialsDiffer(garment.name, members, sourceMaterial);

            Texture2D[] copies = new Texture2D[members.Count];
            for (int memberIndex = 0; memberIndex < members.Count; memberIndex++)
            {
                copies[memberIndex] = BuildStandInLayerTexture();
            }

            Texture2D packedSheet = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            Rect[] rects = packedSheet.PackTextures(copies, SheetPaddingPixels, SheetMaxSize, false);
            FillBetweenCellsWithSolidFirstLayer(packedSheet, rects);
            string sheetPath = FillerFolder + "/" + garment.name + "_Sheet.png";
            File.WriteAllBytes(sheetPath, packedSheet.EncodeToPNG());
            Object.DestroyImmediate(packedSheet);
            for (int copyIndex = 0; copyIndex < copies.Length; copyIndex++)
            {
                Object.DestroyImmediate(copies[copyIndex]);
            }

            AssetDatabase.ImportAsset(sheetPath, ImportAssetOptions.ForceUpdate);
            ConfigureSheetImporter(sheetPath);
            Texture2D sheetTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(sheetPath);

            Material garmentMaterial = WriteGarmentMaterial(garment.name, sourceMaterial, sheetTexture);

            for (int memberIndex = 0; memberIndex < members.Count; memberIndex++)
            {
                PackedMember packed = members[memberIndex];
                Material originalMaterial = packed.originalMaterial;
                Vector2 tiling = originalMaterial != null ? originalMaterial.mainTextureScale : Vector2.one;
                Vector2 offset = originalMaterial != null ? originalMaterial.mainTextureOffset : Vector2.zero;
                Mesh savedMesh = WriteRemappedMesh(garment.name, packed, rects[memberIndex], tiling, offset);
                packed.memberTransform.GetComponent<MeshFilter>().sharedMesh = savedMesh;
                packed.memberTransform.GetComponent<MeshRenderer>().sharedMaterial = garmentMaterial;
            }
        }

        // Channels as the Region Layers shader node reads them: R, G, B are the three layers and A the outline,
        // each a distance field with 0.5 on the edge.
        private static Texture2D BuildStandInLayerTexture()
        {
            int maskSize = LayerCellSizeInTexels * LayerMaskPixelsPerTexel;
            byte[] wholePieceMask = new byte[maskSize * maskSize];
            byte[] stripeMask = new byte[maskSize * maskSize];
            byte[] discMask = new byte[maskSize * maskSize];
            float discRadius = maskSize * 0.14f;
            Vector2 discCentre = new Vector2(maskSize * 0.5f, maskSize * 0.74f);
            for (int pixelY = 0; pixelY < maskSize; pixelY++)
            {
                for (int pixelX = 0; pixelX < maskSize; pixelX++)
                {
                    int pixelIndex = pixelY * maskSize + pixelX;
                    wholePieceMask[pixelIndex] = 255;
                    bool insideStripe = pixelX > maskSize * 0.38f && pixelX < maskSize * 0.62f;
                    stripeMask[pixelIndex] = insideStripe ? (byte)255 : (byte)0;
                    bool insideDisc = Vector2.Distance(new Vector2(pixelX, pixelY), discCentre) < discRadius;
                    discMask[pixelIndex] = insideDisc ? (byte)255 : (byte)0;
                }
            }

            Vector2Int oneCell = new Vector2Int(1, 1);
            byte[] firstLayer = DotsAnimationToolkit.Editor.SignedDistanceFieldMath.BuildDistanceFieldChannel(
                wholePieceMask, maskSize, maskSize, oneCell, LayerMaskPixelsPerTexel);
            byte[] secondLayer = DotsAnimationToolkit.Editor.SignedDistanceFieldMath.BuildDistanceFieldChannel(
                stripeMask, maskSize, maskSize, oneCell, LayerMaskPixelsPerTexel);
            byte[] thirdLayer = DotsAnimationToolkit.Editor.SignedDistanceFieldMath.BuildDistanceFieldChannel(
                discMask, maskSize, maskSize, oneCell, LayerMaskPixelsPerTexel);

            Color32[] texels = new Color32[LayerCellSizeInTexels * LayerCellSizeInTexels];
            for (int texelIndex = 0; texelIndex < texels.Length; texelIndex++)
            {
                texels[texelIndex] = new Color32(firstLayer[texelIndex], secondLayer[texelIndex], thirdLayer[texelIndex], firstLayer[texelIndex]);
            }
            Texture2D layerTexture = new Texture2D(LayerCellSizeInTexels, LayerCellSizeInTexels, TextureFormat.RGBA32, false, true);
            layerTexture.SetPixels32(texels);
            layerTexture.Apply(false);
            return layerTexture;
        }

        // Padding left empty would read as an outline edge in the small mips and thin every piece at a distance.
        private static void FillBetweenCellsWithSolidFirstLayer(Texture2D packedSheet, Rect[] cellRects)
        {
            int sheetWidth = packedSheet.width;
            int sheetHeight = packedSheet.height;
            bool[] insideSomeCell = new bool[sheetWidth * sheetHeight];
            for (int rectIndex = 0; rectIndex < cellRects.Length; rectIndex++)
            {
                int minimumX = Mathf.RoundToInt(cellRects[rectIndex].xMin * sheetWidth);
                int maximumX = Mathf.RoundToInt(cellRects[rectIndex].xMax * sheetWidth);
                int minimumY = Mathf.RoundToInt(cellRects[rectIndex].yMin * sheetHeight);
                int maximumY = Mathf.RoundToInt(cellRects[rectIndex].yMax * sheetHeight);
                for (int texelY = minimumY; texelY < maximumY; texelY++)
                {
                    for (int texelX = minimumX; texelX < maximumX; texelX++)
                    {
                        insideSomeCell[texelY * sheetWidth + texelX] = true;
                    }
                }
            }

            Color32[] sheetTexels = packedSheet.GetPixels32();
            Color32 solidFirstLayer = new Color32(255, 0, 0, 255);
            for (int texelIndex = 0; texelIndex < sheetTexels.Length; texelIndex++)
            {
                if (!insideSomeCell[texelIndex])
                {
                    sheetTexels[texelIndex] = solidFirstLayer;
                }
            }
            packedSheet.SetPixels32(sheetTexels);
            packedSheet.Apply(false);
        }

        private static Material WriteGarmentMaterial(string garmentName, Material sourceMaterial, Texture2D sheetTexture)
        {
            string materialPath = FillerFolder + "/" + garmentName + ".mat";
            Material fresh = new Material(sourceMaterial);
            fresh.name = garmentName;
            fresh.mainTexture = sheetTexture;
            fresh.mainTextureScale = Vector2.one;
            fresh.mainTextureOffset = Vector2.zero;

            Material existing = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(fresh, materialPath);
                return fresh;
            }

            EditorUtility.CopySerialized(fresh, existing);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static Mesh WriteRemappedMesh(string garmentName, PackedMember packed, Rect rect, Vector2 tiling, Vector2 offset)
        {
            Mesh fresh = Object.Instantiate(packed.originalMesh);
            string meshAssetName = garmentName + "_" + packed.memberTransform.name;
            fresh.name = meshAssetName;
            Vector2[] uvs = fresh.uv;
            for (int uvIndex = 0; uvIndex < uvs.Length; uvIndex++)
            {
                Vector2 tiledUv = new Vector2(uvs[uvIndex].x * tiling.x + offset.x, uvs[uvIndex].y * tiling.y + offset.y);
                uvs[uvIndex] = new Vector2(tiledUv.x * rect.width + rect.x, tiledUv.y * rect.height + rect.y);
            }
            fresh.uv = uvs;

            string meshPath = MeshFolder + "/" + meshAssetName + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(fresh, meshPath);
                return fresh;
            }

            EditorUtility.CopySerialized(fresh, existing);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void WarnIfMaterialsDiffer(string garmentName, List<PackedMember> members, Material reference)
        {
            List<string> differingNames = new List<string>();
            for (int memberIndex = 0; memberIndex < members.Count; memberIndex++)
            {
                Material other = members[memberIndex].originalMaterial;
                if (other == null || other == reference)
                {
                    continue;
                }
                if (MaterialsDiffer(reference, other))
                {
                    differingNames.Add(members[memberIndex].memberTransform.name);
                }
            }

            if (differingNames.Count > 0)
            {
                Debug.LogWarning("[CitizenFillerSheets] " + garmentName + " may need splitting; members differing in shader or color from the first material: "
                    + string.Join(", ", differingNames));
            }
        }

        private static bool MaterialsDiffer(Material reference, Material other)
        {
            if (reference.shader != other.shader)
            {
                return true;
            }

            Shader shader = reference.shader;
            int propertyCount = shader.GetPropertyCount();
            for (int propertyIndex = 0; propertyIndex < propertyCount; propertyIndex++)
            {
                if (shader.GetPropertyType(propertyIndex) != UnityEngine.Rendering.ShaderPropertyType.Color)
                {
                    continue;
                }
                string propertyName = shader.GetPropertyName(propertyIndex);
                if (reference.GetColor(propertyName) != other.GetColor(propertyName))
                {
                    return true;
                }
            }
            return false;
        }

        // A layered sheet is data, not colour: no gamma, no compression (it eats the distance field's edge).
        private static void ConfigureSheetImporter(string sheetPath)
        {
            TextureImporter sheetImporter = AssetImporter.GetAtPath(sheetPath) as TextureImporter;
            if (sheetImporter == null)
            {
                return;
            }

            sheetImporter.textureType = TextureImporterType.Default;
            sheetImporter.sRGBTexture = false;
            sheetImporter.alphaIsTransparency = false;
            sheetImporter.filterMode = FilterMode.Bilinear;
            sheetImporter.mipmapEnabled = true;
            sheetImporter.wrapMode = TextureWrapMode.Clamp;
            sheetImporter.textureCompression = TextureImporterCompression.Uncompressed;
            sheetImporter.maxTextureSize = SheetMaxSize;
            sheetImporter.SaveAndReimport();
        }

        private static SourceRecord LoadRecord()
        {
            if (!File.Exists(SourcesJsonPath))
            {
                return new SourceRecord();
            }
            SourceRecord record = JsonUtility.FromJson<SourceRecord>(File.ReadAllText(SourcesJsonPath));
            return record != null ? record : new SourceRecord();
        }

        // Only a member's first-seen material is an original; one already pointing into the filler folder is not.
        private static void RecordMissingOriginals(GameObject prefabRoot, SourceRecord record)
        {
            for (int garmentIndex = 0; garmentIndex < Garments.Length; garmentIndex++)
            {
                string[] memberNames = Garments[garmentIndex].memberNames;
                for (int memberIndex = 0; memberIndex < memberNames.Length; memberIndex++)
                {
                    string memberName = memberNames[memberIndex];
                    if (FindEntry(record, memberName) != null)
                    {
                        continue;
                    }

                    Transform memberTransform = FindByName(prefabRoot.transform, memberName);
                    if (memberTransform == null)
                    {
                        continue;
                    }
                    MeshFilter meshFilter = memberTransform.GetComponent<MeshFilter>();
                    MeshRenderer meshRenderer = memberTransform.GetComponent<MeshRenderer>();
                    if (meshFilter == null || meshRenderer == null || meshFilter.sharedMesh == null)
                    {
                        continue;
                    }

                    string materialPath = meshRenderer.sharedMaterial != null ? AssetDatabase.GetAssetPath(meshRenderer.sharedMaterial) : string.Empty;
                    string meshPath = AssetDatabase.GetAssetPath(meshFilter.sharedMesh);
                    if (materialPath.StartsWith(FillerFolder) || meshPath.StartsWith(MeshFolder))
                    {
                        Debug.LogWarning("[CitizenFillerSheets] " + memberName + " already points at filler assets but has no recorded original; skipped.");
                        continue;
                    }
                    if (string.IsNullOrEmpty(meshPath))
                    {
                        Debug.LogWarning("[CitizenFillerSheets] " + memberName + " mesh is not an asset and cannot be recorded; skipped.");
                        continue;
                    }

                    SourceEntry entry = new SourceEntry();
                    entry.memberName = memberName;
                    entry.materialGuid = string.IsNullOrEmpty(materialPath) ? string.Empty : AssetDatabase.AssetPathToGUID(materialPath);
                    string meshGuid;
                    long meshLocalFileId;
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(meshFilter.sharedMesh, out meshGuid, out meshLocalFileId))
                    {
                        entry.meshGuid = meshGuid;
                        entry.meshLocalFileId = meshLocalFileId;
                    }
                    record.entries.Add(entry);
                }
            }
        }

        private static SourceEntry FindEntry(SourceRecord record, string memberName)
        {
            for (int entryIndex = 0; entryIndex < record.entries.Count; entryIndex++)
            {
                if (record.entries[entryIndex].memberName == memberName)
                {
                    return record.entries[entryIndex];
                }
            }
            return null;
        }

        private static Material LoadRecordedMaterial(SourceEntry entry)
        {
            if (string.IsNullOrEmpty(entry.materialGuid))
            {
                return null;
            }
            return AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(entry.materialGuid));
        }

        private static Mesh LoadRecordedMesh(SourceEntry entry)
        {
            string meshPath = AssetDatabase.GUIDToAssetPath(entry.meshGuid);
            if (string.IsNullOrEmpty(meshPath))
            {
                return null;
            }

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(meshPath);
            for (int assetIndex = 0; assetIndex < assets.Length; assetIndex++)
            {
                Mesh candidate = assets[assetIndex] as Mesh;
                string candidateGuid;
                long candidateLocalFileId;
                if (candidate != null
                    && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(candidate, out candidateGuid, out candidateLocalFileId)
                    && candidateLocalFileId == entry.meshLocalFileId)
                {
                    return candidate;
                }
            }
            return AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        }

        private static Transform FindByName(Transform root, string nodeName)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int nodeIndex = 0; nodeIndex < all.Length; nodeIndex++)
            {
                if (all[nodeIndex].name == nodeName)
                {
                    return all[nodeIndex];
                }
            }
            return null;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }
            int lastSlash = folderPath.LastIndexOf('/');
            string parent = folderPath.Substring(0, lastSlash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderPath.Substring(lastSlash + 1));
        }
    }
}
