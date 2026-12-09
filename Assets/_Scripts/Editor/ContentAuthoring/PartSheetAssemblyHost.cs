using System.Collections.Generic;
using System.IO;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Lets the toolkit's Assemblies tab preview and build a sheet assembly with the game's PartSheet shader.
    [InitializeOnLoad]
    public sealed class PartSheetAssemblyHost : ISheetAssemblyHost
    {
        private const string AssemblyNameSuffix = "_SheetAssembly";
        private const string MaleHeadAssemblyPath = "Assets/ScriptableObjects/Units/PartSheets/MaleHead_SheetAssembly.asset";
        private const int PreviewLayer = 0;
        private static readonly Vector3 PreviewOrigin = new Vector3(2000f, 500f, 2000f);
        private static readonly string[] VariantGroupNames = { "_SlotVariantsA", "_SlotVariantsB", "_SlotVariantsC", "_SlotVariantsD" };
        private static readonly string[] FrameGroupNames = { "_SlotFramesA", "_SlotFramesB", "_SlotFramesC", "_SlotFramesD" };
        private static readonly string[] ColourNames = { "None", "Skin", "Hair", "Accent", "Second" };

        // By path: the palettes' own type fields do not all match their names.
        private const string SkinPalettePath = "Assets/ScriptableObjects/Color/SkinColors.asset";
        private const string HairPalettePath = "Assets/ScriptableObjects/Color/HairColors.asset";
        private const string BloodPalettePath = "Assets/ScriptableObjects/Color/Blood.asset";
        private const int SkinPreviewOption = 0;
        private const int HairPreviewOption = 1;
        private const int ZombiePreviewOption = 2;

        private static PartSheetSet previewSet;
        private static Texture2D previewTable;
        private static Mesh previewMesh;
        private static int previewMeshSlotCount = -1;
        private static Material previewMaterial;
        private static GameObject previewObject;
        private static Camera previewCamera;

        static PartSheetAssemblyHost()
        {
            SheetAssemblyHostApi.Current = new PartSheetAssemblyHost();
            AssemblyReloadEvents.beforeAssemblyReload += ReleasePreviewObjects;
        }

        public IReadOnlyList<string> ColourChannelNames => ColourNames;

        public IReadOnlyList<SheetAssemblyPreviewOption> PreviewOptions
        {
            get
            {
                return new[]
                {
                    new SheetAssemblyPreviewOption { name = "Skin", swatches = PaletteSwatches(SkinPalettePath) },
                    new SheetAssemblyPreviewOption { name = "Hair", swatches = PaletteSwatches(HairPalettePath) },
                    new SheetAssemblyPreviewOption
                    {
                        name = "Zombie",
                        tooltip = "Show the head as a zombie: the skin's zombie colour and the bloody mouth layer",
                    },
                };
            }
        }

        private static Color[] PaletteSwatches(string palettePath)
        {
            ColorPaletteSO palette = AssetDatabase.LoadAssetAtPath<ColorPaletteSO>(palettePath);
            if (palette == null || palette.colors == null)
            {
                return new Color[0];
            }

            Color[] swatches = new Color[palette.colors.Length];
            for (int colourIndex = 0; colourIndex < swatches.Length; colourIndex++)
            {
                swatches[colourIndex] = palette.colors[colourIndex].color;
            }

            return swatches;
        }

        private static bool TryGetPaletteColour(string palettePath, int colourIndex, bool useAlternative, out Color colour)
        {
            ColorPaletteSO palette = AssetDatabase.LoadAssetAtPath<ColorPaletteSO>(palettePath);
            if (palette == null || palette.colors == null || palette.colors.Length == 0)
            {
                colour = Color.white;
                return false;
            }

            ColorVariation variation = palette.colors[Mathf.Clamp(colourIndex, 0, palette.colors.Length - 1)];
            colour = useAlternative && variation.hasAlternative ? variation.alternative : variation.color;
            colour.a = 1f;
            return true;
        }

        private static void ApplyPreviewOptions(Material material, SheetAssemblyAsset assembly)
        {
            bool isZombie = assembly.PreviewOptionValue(ZombiePreviewOption) != 0;
            if (TryGetPaletteColour(SkinPalettePath, assembly.PreviewOptionValue(SkinPreviewOption), isZombie, out Color skinColour))
            {
                material.SetColor("_BaseColor", skinColour);
            }

            if (TryGetPaletteColour(HairPalettePath, assembly.PreviewOptionValue(HairPreviewOption), isZombie, out Color hairColour))
            {
                material.SetColor("_HairColor", hairColour);
            }

            Color bloodColour = material.GetColor("_SecondaryColor");
            if (TryGetPaletteColour(BloodPalettePath, 0, false, out Color paletteBloodColour))
            {
                bloodColour = paletteBloodColour;
            }

            // Alpha is the layer's strength: the bloody mouth shows on a zombie only.
            bloodColour.a = isZombie ? 1f : 0f;
            material.SetColor("_SecondaryColor", bloodColour);
        }

        public static string SetPathFor(string assemblyName)
        {
            return "Assets/ScriptableObjects/Units/PartSheets/" + assemblyName + "_PartSheetSet.asset";
        }

        public static string MeshPathFor(string assemblyName)
        {
            return "Assets/Models/Units/PartSheets/" + assemblyName + "_PartSheet.asset";
        }

        public static string MaterialPathFor(string assemblyName)
        {
            return "Assets/Materials/Units/" + assemblyName + "_PartSheet.mat";
        }

        private static string BuiltNameFor(SheetAssemblyAsset assembly)
        {
            string assemblyName = assembly.name;
            return assemblyName.EndsWith(AssemblyNameSuffix)
                ? assemblyName.Substring(0, assemblyName.Length - AssemblyNameSuffix.Length)
                : assemblyName;
        }

        public static void FillSetFromAssembly(PartSheetSet set, SheetAssemblyAsset assembly)
        {
            Dictionary<Texture2DArray, PartSheetKind> kindByTexture = new Dictionary<Texture2DArray, PartSheetKind>();
            List<Texture2DArray> sheetTextures = new List<Texture2DArray>();
            for (int partIndex = 0; partIndex < assembly.parts.Count; partIndex++)
            {
                FlipbookAsset flipbook = assembly.parts[partIndex].flipbook;
                Texture2DArray texture = flipbook != null ? flipbook.texture : null;
                if (texture != null && !sheetTextures.Contains(texture))
                {
                    sheetTextures.Add(texture);
                }

                if (texture != null)
                {
                    kindByTexture[texture] = KindFor(flipbook.readMode);
                }
            }

            PartSheetSheet[] sheets = new PartSheetSheet[sheetTextures.Count];
            for (int sheetIndex = 0; sheetIndex < sheets.Length; sheetIndex++)
            {
                Texture2DArray texture = sheetTextures[sheetIndex];
                sheets[sheetIndex].texture = texture;
                sheets[sheetIndex].kind = kindByTexture[texture];
            }

            PartSheetSlot[] slots = new PartSheetSlot[assembly.parts.Count];
            for (int partIndex = 0; partIndex < slots.Length; partIndex++)
            {
                SheetAssemblyPart part = assembly.parts[partIndex];
                PartSheetSlot slot = new PartSheetSlot();
                slot.name = part.name;
                slot.sheetIndex = part.flipbook != null && part.flipbook.texture != null ? sheetTextures.IndexOf(part.flipbook.texture) : -1;
                slot.tintRole = (PartSheetTintRole)part.colourChannel;
                slot.drawingsPerVariant = part.flipbook != null ? Mathf.Max(1, part.flipbook.drawingsPerLook) : 1;
                slot.statesPerVariant = part.flipbook != null ? Mathf.Max(1, part.flipbook.statesPerLook) : 1;
                slot.variantCount = slot.sheetIndex >= 0 ? sheets[slot.sheetIndex].texture.depth / slot.LayersPerVariant : 0;
                slot.variantSource = part.lookSource == SheetAssemblyLookSource.SetByGame
                    ? PartSheetVariantSource.GameState
                    : PartSheetVariantSource.RandomAtDesign;
                slot.clipDriven = slot.statesPerVariant > 1;
                slot.animatedByTargetName = part.animatedByTargetName ?? string.Empty;
                slot.restFrame = Mathf.Clamp(part.restState, 0, slot.statesPerVariant - 1);
                slot.canBeEmpty = part.canBeEmpty;
                slot.lit = !part.unshaded;
                slot.castsNoShadow = part.castsNoShadow;
                List<Vector2> trimOutline = new List<Vector2>();
                List<int> trimTriangles = new List<int>();
                bool isTrimmed = part.TryBuildTrimmedShape(trimOutline, trimTriangles);
                slot.trimOutline = isTrimmed ? trimOutline.ToArray() : new Vector2[0];
                slot.trimTriangles = isTrimmed ? trimTriangles.ToArray() : new int[0];
                slots[partIndex] = slot;
            }

            PartSheetView[] views = new PartSheetView[assembly.views.Count];
            for (int viewIndex = 0; viewIndex < views.Length; viewIndex++)
            {
                SheetAssemblyView assemblyView = assembly.views[viewIndex];
                views[viewIndex].name = assemblyView.name;
                views[viewIndex].poses = new PartSheetSlotPose[assemblyView.poses.Count];
                for (int poseIndex = 0; poseIndex < assemblyView.poses.Count; poseIndex++)
                {
                    SheetAssemblyPose pose = assemblyView.poses[poseIndex];
                    views[viewIndex].poses[poseIndex] = new PartSheetSlotPose
                    {
                        centre = pose.centre,
                        size = pose.size,
                        depth = pose.depth,
                        flipped = pose.flipped,
                        rotationDegrees = pose.rotationDegrees,
                        drawing = pose.drawing,
                    };
                }
            }

            PartSheetFacing[] facingMap = new PartSheetFacing[assembly.FacingCount];
            for (int facingIndex = 0; facingIndex < facingMap.Length && facingIndex < assembly.facings.Length; facingIndex++)
            {
                facingMap[facingIndex].drawnView = Mathf.Max(0, assembly.facings[facingIndex].viewIndex);
                facingMap[facingIndex].mirrored = assembly.facings[facingIndex].mirrored;
            }

            set.sheets = sheets;
            set.slots = slots;
            set.views = views;
            set.facingMap = facingMap;
        }

        // The flipbook says how its sheet is read.
        private static PartSheetKind KindFor(FlipbookReadMode readMode)
        {
            if (readMode == FlipbookReadMode.DistanceFieldTwoShapes)
            {
                return PartSheetKind.SdfSwitch;
            }

            return readMode == FlipbookReadMode.DistanceFieldLayers ? PartSheetKind.SdfRecolor : PartSheetKind.Colour;
        }

        public bool RenderPreview(SheetAssemblyAsset assembly, int viewIndex, bool mirrored, Rect visibleRect, RenderTexture target)
        {
            if (assembly == null || target == null || visibleRect.width <= 0f || visibleRect.height <= 0f)
            {
                return false;
            }

            Shader shader = Shader.Find(PartSheetBuilder.ShaderName);
            if (shader == null || viewIndex < 0 || viewIndex >= assembly.views.Count)
            {
                return false;
            }

            if (previewSet == null)
            {
                previewSet = ScriptableObject.CreateInstance<PartSheetSet>();
                previewSet.hideFlags = HideFlags.HideAndDontSave;
            }

            FillSetFromAssembly(previewSet, assembly);
            previewSet.layoutScale = 1f;
            previewSet.layoutOffset = Vector2.zero;
            if (previewSet.FindFirstProblem() != null)
            {
                return false;
            }

            int tableHeight = PartSheetLayoutTable.HeightFor(previewSet.views.Length);
            if (previewTable == null || previewTable.height != tableHeight)
            {
                if (previewTable != null)
                {
                    Object.DestroyImmediate(previewTable);
                }

                previewTable = new Texture2D(PartSheetLayoutTable.Width, tableHeight, TextureFormat.RGBAFloat, false, true);
                previewTable.hideFlags = HideFlags.HideAndDontSave;
                previewTable.filterMode = FilterMode.Point;
                previewTable.wrapMode = TextureWrapMode.Clamp;
            }

            previewTable.SetPixels(PartSheetLayoutTable.BuildPixels(previewSet));
            previewTable.Apply(false, false);

            // Rebuilt each draw: a part's trimmed shape can change without the part count changing, and it is a few dozen vertices.
            if (previewMesh != null)
            {
                Object.DestroyImmediate(previewMesh);
            }

            previewMesh = PartSheetBuilder.BuildPartMeshInMemory(previewSet.slots);
            previewMesh.hideFlags = HideFlags.HideAndDontSave;
            previewMeshSlotCount = previewSet.slots.Length;

            previewMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);

            if (previewMaterial == null)
            {
                previewMaterial = new Material(shader);
                previewMaterial.hideFlags = HideFlags.HideAndDontSave;
            }

            previewMaterial.shader = shader;
            Material builtMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPathFor(BuiltNameFor(assembly)));
            if (builtMaterial != null && builtMaterial.shader == shader)
            {
                previewMaterial.CopyPropertiesFromMaterial(builtMaterial);
            }

            ApplyPreviewOptions(previewMaterial, assembly);

            for (int sheetIndex = 0; sheetIndex < PartSheetSet.MaximumSheetCount; sheetIndex++)
            {
                previewMaterial.SetTexture("_Sheet" + sheetIndex, sheetIndex < previewSet.sheets.Length ? previewSet.sheets[sheetIndex].texture : null);
            }

            previewMaterial.SetTexture("_SlotLayoutTable", previewTable);
            float[] lookBySlot = new float[PartSheetSet.MaximumSlotCount];
            float[] stateBySlot = new float[PartSheetSet.MaximumSlotCount];
            for (int partIndex = 0; partIndex < assembly.parts.Count && partIndex < lookBySlot.Length; partIndex++)
            {
                lookBySlot[partIndex] = assembly.parts[partIndex].previewLook;
                stateBySlot[partIndex] = Mathf.Clamp(assembly.parts[partIndex].previewState, 0, previewSet.slots[partIndex].statesPerVariant - 1);
            }

            for (int groupIndex = 0; groupIndex < VariantGroupNames.Length; groupIndex++)
            {
                int firstSlot = groupIndex * 4;
                previewMaterial.SetVector(VariantGroupNames[groupIndex], new Vector4(
                    lookBySlot[firstSlot], lookBySlot[firstSlot + 1], lookBySlot[firstSlot + 2], lookBySlot[firstSlot + 3]));
                previewMaterial.SetVector(FrameGroupNames[groupIndex], new Vector4(
                    stateBySlot[firstSlot], stateBySlot[firstSlot + 1], stateBySlot[firstSlot + 2], stateBySlot[firstSlot + 3]));
            }

            previewMaterial.SetVector("_PartView", new Vector4(viewIndex, mirrored ? -1f : 1f, 0f, 0f));

            EnsurePreviewObjects();
            previewMesh.name = "PartSheetPreviewMesh";
            previewObject.GetComponent<MeshFilter>().sharedMesh = previewMesh;
            previewObject.GetComponent<MeshRenderer>().sharedMaterial = previewMaterial;
            previewObject.SetActive(true);

            previewCamera.transform.position = PreviewOrigin + new Vector3(visibleRect.center.x, visibleRect.center.y, -5f);
            previewCamera.orthographicSize = visibleRect.height / 2f;
            previewCamera.aspect = visibleRect.width / visibleRect.height;

            UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest();
            request.destination = target;
            // A variant still compiling would draw nothing for this one request.
            bool asyncCompilationWasAllowed = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(previewCamera, request);
            ShaderUtil.allowAsyncCompilation = asyncCompilationWasAllowed;

            previewObject.SetActive(false);
            return true;
        }

        private static void EnsurePreviewObjects()
        {
            if (previewObject == null)
            {
                previewObject = new GameObject("PartSheetAssemblyPreview", typeof(MeshFilter), typeof(MeshRenderer));
                previewObject.hideFlags = HideFlags.HideAndDontSave;
                previewObject.layer = PreviewLayer;
                previewObject.transform.position = PreviewOrigin;
            }

            if (previewCamera == null)
            {
                GameObject cameraObject = new GameObject("PartSheetAssemblyPreviewCamera", typeof(Camera));
                cameraObject.hideFlags = HideFlags.HideAndDontSave;
                previewCamera = cameraObject.GetComponent<Camera>();
                previewCamera.enabled = false;
                previewCamera.orthographic = true;
                previewCamera.nearClipPlane = 0.1f;
                previewCamera.farClipPlane = 20f;
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                previewCamera.cullingMask = 1 << PreviewLayer;
                cameraObject.transform.rotation = Quaternion.identity;
            }
        }

        private static void ReleasePreviewObjects()
        {
            if (previewObject != null)
            {
                Object.DestroyImmediate(previewObject);
            }

            if (previewCamera != null)
            {
                Object.DestroyImmediate(previewCamera.gameObject);
            }

            if (previewMaterial != null)
            {
                Object.DestroyImmediate(previewMaterial);
            }

            if (previewMesh != null)
            {
                Object.DestroyImmediate(previewMesh);
            }

            if (previewTable != null)
            {
                Object.DestroyImmediate(previewTable);
            }

            if (previewSet != null)
            {
                Object.DestroyImmediate(previewSet);
            }

            previewObject = null;
            previewCamera = null;
            previewMaterial = null;
            previewMesh = null;
            previewTable = null;
            previewSet = null;
            previewMeshSlotCount = -1;
        }

        public string Build(SheetAssemblyAsset assembly, out bool succeeded)
        {
            string problem = assembly.FindFirstProblem();
            if (problem != null)
            {
                succeeded = false;
                return problem;
            }

            string builtName = BuiltNameFor(assembly);
            PartSheetSet set = PartSheetBuilder.LoadOrCreateSet(SetPathFor(builtName));
            FillSetFromAssembly(set, assembly);

            float[] defaultVariantBySlot = new float[PartSheetSet.MaximumSlotCount];
            for (int partIndex = 0; partIndex < assembly.parts.Count && partIndex < defaultVariantBySlot.Length; partIndex++)
            {
                defaultVariantBySlot[partIndex] = assembly.parts[partIndex].previewLook;
            }

            string buildProblem = PartSheetBuilder.Build(set, MeshPathFor(builtName), MaterialPathFor(builtName), defaultVariantBySlot);
            if (buildProblem != null)
            {
                succeeded = false;
                return buildProblem;
            }

            succeeded = true;
            string routeSummary = PartSheetSlotRouteSync.ApplyRoutesToPrefabsUsing(set);
            return "Built " + builtName + ": " + set.slots.Length + " parts, " + set.views.Length + " views." + routeSummary;
        }

        [MenuItem("Stitch Punk/Content/Seed Male Head Sheet Assembly")]
        public static void SeedMaleHeadSheetAssemblyFromMenu()
        {
            Debug.Log(SeedMaleHeadSheetAssembly());
        }

        public static string SeedMaleHeadSheetAssembly()
        {
            if (AssetDatabase.LoadAssetAtPath<SheetAssemblyAsset>(MaleHeadAssemblyPath) != null)
            {
                return "Sheet assembly: " + MaleHeadAssemblyPath + " already exists; nothing changed.";
            }

            PartSheetSet set = AssetDatabase.LoadAssetAtPath<PartSheetSet>(PartSheetBuilder.MaleHeadSetPath);
            if (set == null)
            {
                return "Sheet assembly: missing " + PartSheetBuilder.MaleHeadSetPath;
            }

            Material builtMaterial = set.material != null
                ? set.material
                : AssetDatabase.LoadAssetAtPath<Material>(PartSheetBuilder.MaleHeadMaterialPath);

            SheetAssemblyAsset assembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            for (int slotIndex = 0; slotIndex < set.slots.Length; slotIndex++)
            {
                PartSheetSlot slot = set.slots[slotIndex];
                FlipbookAsset flipbook = PartSheetBuilder.FindSheetLayout(set.sheets[slot.sheetIndex].texture);
                if (flipbook == null)
                {
                    Object.DestroyImmediate(assembly);
                    return "Sheet assembly: no sheet layout found for slot '" + slot.name + "'; run Seed Male Head Sheet Layouts first.";
                }

                int previewLook = 0;
                if (builtMaterial != null)
                {
                    Vector4 variants = builtMaterial.GetVector(VariantGroupNames[slotIndex / 4]);
                    previewLook = Mathf.Max(0, Mathf.RoundToInt(variants[slotIndex % 4]));
                }

                assembly.parts.Add(new SheetAssemblyPart
                {
                    name = slot.name,
                    flipbook = flipbook,
                    colourChannel = (int)slot.tintRole,
                    canBeEmpty = slot.canBeEmpty,
                    lookSource = slot.variantSource == PartSheetVariantSource.GameState
                        ? SheetAssemblyLookSource.SetByGame
                        : SheetAssemblyLookSource.RandomPerCharacter,
                    previewLook = previewLook,
                    unshaded = !slot.lit,
                    castsNoShadow = slot.castsNoShadow,
                });
            }

            for (int viewIndex = 0; viewIndex < set.views.Length; viewIndex++)
            {
                SheetAssemblyView view = new SheetAssemblyView { name = viewIndex == 0 ? "Front" : set.views[viewIndex].name };
                for (int poseIndex = 0; poseIndex < set.views[viewIndex].poses.Length; poseIndex++)
                {
                    PartSheetSlotPose pose = set.views[viewIndex].poses[poseIndex];
                    view.poses.Add(new SheetAssemblyPose
                    {
                        centre = pose.centre,
                        size = pose.size,
                        depth = pose.depth,
                        flipped = pose.flipped,
                        rotationDegrees = pose.rotationDegrees,
                        drawing = pose.drawing,
                    });
                }

                assembly.views.Add(view);
            }

            int frontDrawnView = set.facingMap[0].drawnView;
            if (frontDrawnView >= 0 && frontDrawnView < assembly.views.Count)
            {
                assembly.facings[0] = new SheetAssemblyFacing { viewIndex = frontDrawnView, mirrored = set.facingMap[0].mirrored };
            }

            Directory.CreateDirectory(Path.GetDirectoryName(MaleHeadAssemblyPath));
            AssetDatabase.CreateAsset(assembly, MaleHeadAssemblyPath);
            AssetDatabase.SaveAssets();
            return "Sheet assembly: seeded " + MaleHeadAssemblyPath + " with " + assembly.parts.Count + " parts and "
                + assembly.views.Count + " views; pose facings 1 to 5 to finish it.";
        }
    }
}
