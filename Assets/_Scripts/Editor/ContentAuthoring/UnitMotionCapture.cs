#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Photographs one live citizen through every animation clip at fixed clip times so a later change can be diffed
    // against today's motion. Play mode only. Output: Logs/UnitMotionCapture/<label>/<index>_<clip>.png contact sheets.
    public static class UnitMotionCapture
    {
        private const string OutputRoot = "Logs/UnitMotionCapture";
        private const int CellCount = 8;
        private const int CellPixels = 256;
        private const int SettleFrames = 3;

        private class FrozenSystem
        {
            public SystemHandle handle;
            public bool previousEnabled;
            public string name;
        }

        private static bool captureRunning;
        private static string captureLabel;
        private static World captureWorld;
        private static Entity unitRoot;
        private static BlobAssetReference<ClipRegistryBlob> registry;
        private static PlaybackLayer[] originalLayers;
        private static List<FrozenSystem> frozenSystems;
        private static List<string> skippedClipNotes;
        private static int clipCursor;
        private static int cellCursor;
        private static int framesWaited;
        private static int lastFrameCount;
        private static Camera captureCamera;
        private static RenderTexture captureTexture;
        private static Texture2D contactSheet;
        private static Texture2D cellReadback;
        private static float3 focusPoint;
        private static bool animVisibleWasEnabled;
        private static bool cellPrepared;

        public static bool IsCaptureRunning => captureRunning;

        [MenuItem("Stitch Punk/Diagnostics/Capture Unit Motion Sheets (Play mode)")]
        public static void CaptureFromMenu()
        {
            string failure = StartCapture("manual");
            if (failure.Length > 0)
            {
                Debug.LogWarning("Unit motion capture: " + failure);
            }
        }

        public static string StartCapture(string label)
        {
            if (captureRunning)
            {
                return "a capture is already running.";
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (!EditorApplication.isPlaying || world == null || !world.IsCreated)
            {
                return "enter Play mode first.";
            }

            if (Camera.main == null)
            {
                return "no Camera.main to copy the view from.";
            }

            EntityManager entityManager = world.EntityManager;
            EntityQuery unitQuery = entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<Unit>(), ComponentType.ReadOnly<LinkedEntityGroup>());
            NativeArray<Entity> unitEntities = unitQuery.ToEntityArray(Allocator.Temp);
            if (unitEntities.Length == 0)
            {
                return "no unit with a LinkedEntityGroup in the world.";
            }

            Entity rootEntity = unitEntities[0];
            if (!entityManager.HasComponent<ClipRegistry>(rootEntity)
                || !entityManager.HasBuffer<PlaybackLayer>(rootEntity)
                || !entityManager.HasComponent<LocalToWorld>(rootEntity))
            {
                return "the first unit root lacks ClipRegistry, PlaybackLayer or LocalToWorld.";
            }

            captureLabel = SanitizeFileName(label);
            captureWorld = world;
            unitRoot = rootEntity;
            registry = entityManager.GetComponentData<ClipRegistry>(rootEntity).Value;
            if (!registry.IsCreated || registry.Value.clips.Length == 0)
            {
                return "the root's clip registry is empty.";
            }

            animVisibleWasEnabled = entityManager.HasComponent<AnimVisible>(rootEntity)
                && entityManager.IsComponentEnabled<AnimVisible>(rootEntity);
            DynamicBuffer<PlaybackLayer> layerBuffer = entityManager.GetBuffer<PlaybackLayer>(rootEntity);
            originalLayers = layerBuffer.AsNativeArray().ToArray();
            skippedClipNotes = new List<string>();

            frozenSystems = new List<FrozenSystem>();
            FreezePlaybackSystems(world);
            ApplyDebugTints(entityManager, rootEntity);

            Camera mainCamera = Camera.main;
            GameObject cameraObject = new GameObject("UnitMotionCaptureCamera");
            cameraObject.hideFlags = HideFlags.HideAndDontSave;
            captureCamera = cameraObject.AddComponent<Camera>();
            captureCamera.orthographic = true;
            captureCamera.orthographicSize = 1.6f;
            captureCamera.clearFlags = CameraClearFlags.SolidColor;
            captureCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            captureCamera.transform.rotation = mainCamera.transform.rotation;
            captureCamera.nearClipPlane = 0.1f;
            captureCamera.farClipPlane = 60f;
            captureTexture = new RenderTexture(CellPixels, CellPixels, 24, RenderTextureFormat.ARGB32);
            captureCamera.targetTexture = captureTexture;
            captureCamera.enabled = false;
            contactSheet = new Texture2D(CellPixels * CellCount, CellPixels, TextureFormat.ARGB32, false);
            cellReadback = new Texture2D(CellPixels, CellPixels, TextureFormat.ARGB32, false);

            LocalToWorld unitTransform = entityManager.GetComponentData<LocalToWorld>(rootEntity);
            focusPoint = unitTransform.Position + new float3(0f, 1.1f, 0f);
            captureCamera.transform.position = (Vector3)focusPoint - mainCamera.transform.forward * 20f;

            Directory.CreateDirectory(OutputRoot + "/" + captureLabel);
            clipCursor = 0;
            cellCursor = 0;
            framesWaited = 0;
            lastFrameCount = Time.frameCount;
            cellPrepared = false;
            captureRunning = true;
            EditorApplication.update += TickCapture;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            return "";
        }

        private static void HandlePlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode && captureRunning)
            {
                FinishCapture("play mode exited before the capture finished");
            }
        }

        private static void FreezePlaybackSystems(World world)
        {
            SimulationSystemGroup simulationGroup = world.GetExistingSystemManaged<SimulationSystemGroup>();
            NativeList<SystemHandle> topLevelSystems = simulationGroup.GetAllSystems(Allocator.Temp);
            for (int systemIndex = 0; systemIndex < topLevelSystems.Length; systemIndex++)
            {
                FreezeIfNotRequired(world, topLevelSystems[systemIndex]);
            }

            // The toolkit group sits in Simulation but its Presentation child poses and draws, so only Binding and Logic stop.
            AnimationToolkitSystemGroup toolkitGroup = world.GetExistingSystemManaged<AnimationToolkitSystemGroup>();
            if (toolkitGroup != null)
            {
                NativeList<SystemHandle> toolkitChildren = toolkitGroup.GetAllSystems(Allocator.Temp);
                for (int childIndex = 0; childIndex < toolkitChildren.Length; childIndex++)
                {
                    SystemHandle childHandle = toolkitChildren[childIndex];
                    string childName = GetSystemName(world, childHandle);
                    if (childName.EndsWith("AnimationToolkitLogicSystemGroup"))
                    {
                        RememberAndDisable(world, childHandle, childName);
                    }
                }
            }
        }

        private static void FreezeIfNotRequired(World world, SystemHandle handle)
        {
            string systemName = GetSystemName(world, handle);
            bool keepRunning = systemName.StartsWith("Unity.")
                || systemName.EndsWith("TransformSystemGroup")
                || systemName.EndsWith("AnimationToolkitSystemGroup");
            if (!keepRunning)
            {
                RememberAndDisable(world, handle, systemName);
            }
        }

        private static void RememberAndDisable(World world, SystemHandle handle, string systemName)
        {
            ref SystemState state = ref world.Unmanaged.ResolveSystemStateRef(handle);
            frozenSystems.Add(new FrozenSystem { handle = handle, previousEnabled = state.Enabled, name = systemName });
            state.Enabled = false;
        }

        private static string GetSystemName(World world, SystemHandle handle)
        {
            ref SystemState state = ref world.Unmanaged.ResolveSystemStateRef(handle);
            return state.DebugName.ToString();
        }

        private static void RestoreSystems()
        {
            if (frozenSystems == null || captureWorld == null || !captureWorld.IsCreated)
            {
                return;
            }

            for (int frozenIndex = 0; frozenIndex < frozenSystems.Count; frozenIndex++)
            {
                FrozenSystem frozen = frozenSystems[frozenIndex];
                ref SystemState state = ref captureWorld.Unmanaged.ResolveSystemStateRef(frozen.handle);
                state.Enabled = frozen.previousEnabled;
            }
        }

        private static void TickCapture()
        {
            if (!captureRunning)
            {
                return;
            }

            if (!EditorApplication.isPlaying || captureWorld == null || !captureWorld.IsCreated)
            {
                FinishCapture("the world went away mid-capture");
                return;
            }

            if (Time.frameCount == lastFrameCount)
            {
                return;
            }

            lastFrameCount = Time.frameCount;

            try
            {
                if (clipCursor >= registry.Value.clips.Length)
                {
                    FinishCapture("");
                    return;
                }

                if (!cellPrepared)
                {
                    WritePlaybackForCell(clipCursor, cellCursor);
                    cellPrepared = true;
                    framesWaited = 0;
                    return;
                }

                framesWaited++;
                if (framesWaited < SettleFrames)
                {
                    return;
                }

                RenderCurrentCell();
                cellPrepared = false;
                cellCursor++;
                if (cellCursor >= CellCount)
                {
                    SaveContactSheet(clipCursor);
                    cellCursor = 0;
                    clipCursor++;
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                FinishCapture("exception: " + exception.Message);
            }
        }

        private static void WritePlaybackForCell(int clipIndex, int cellIndex)
        {
            EntityManager entityManager = captureWorld.EntityManager;
            // A unit the game camera cannot see stops animating: its head would freeze while the baked body plays on.
            if (entityManager.HasComponent<AnimVisible>(unitRoot))
            {
                entityManager.SetComponentEnabled<AnimVisible>(unitRoot, true);
            }
            DynamicBuffer<PlaybackLayer> layerBuffer = entityManager.GetBuffer<PlaybackLayer>(unitRoot);
            ref ClipBlob clipBlob = ref registry.Value.clips[clipIndex];
            float clipTime = clipBlob.duration * cellIndex / CellCount;

            for (int layerIndex = 0; layerIndex < layerBuffer.Length; layerIndex++)
            {
                PlaybackLayer layer = layerBuffer[layerIndex];
                if (layerIndex == 0)
                {
                    layer.clip = new ClipId(registry.Value.sortedClipIds[clipIndex]);
                    layer.clipIndex = clipIndex;
                    layer.time = clipTime;
                    layer.timeAtFrameStart = clipTime;
                    layer.speed = 0f;
                    layer.previousClipIndex = -1;
                    layer.blendDuration = 0f;
                    layer.blendElapsed = 0f;
                    layer.flags = PlaybackFlags.Active;
                }
                else
                {
                    layer.flags &= ~PlaybackFlags.Active;
                }

                layerBuffer[layerIndex] = layer;
            }
        }

        private static void RenderCurrentCell()
        {
            captureCamera.Render();
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = captureTexture;
            cellReadback.ReadPixels(new Rect(0, 0, CellPixels, CellPixels), 0, 0);
            cellReadback.Apply();
            RenderTexture.active = previousActive;
            contactSheet.SetPixels(cellCursor * CellPixels, 0, CellPixels, CellPixels, cellReadback.GetPixels());
        }

        private static void SaveContactSheet(int clipIndex)
        {
            contactSheet.Apply();
            string clipName = GetClipName(clipIndex);
            string filePath = OutputRoot + "/" + captureLabel + "/" + clipIndex.ToString("D2") + "_" + clipName + ".png";
            File.WriteAllBytes(filePath, contactSheet.EncodeToPNG());
        }

        private static string GetClipName(int clipIndex)
        {
            string debugName = registry.Value.clips[clipIndex].debugName.ToString();
            string sanitized = SanitizeFileName(debugName);
            return sanitized.Length == 0 ? "clip_" + clipIndex : sanitized;
        }

        private static string SanitizeFileName(string rawName)
        {
            StringBuilder builder = new StringBuilder();
            for (int characterIndex = 0; characterIndex < rawName.Length; characterIndex++)
            {
                char character = rawName[characterIndex];
                builder.Append(char.IsLetterOrDigit(character) || character == '-' || character == '_' ? character : '_');
            }

            return builder.ToString();
        }

        private struct OriginalTint
        {
            public Entity partEntity;
            public float4 tintValue;
            public bool hasColourRegions;
            public float4 regionTintsA;
            public float4 regionTintsB;
            public float4 regionTintsC;
            public float4 regionTintsD;
        }

        // Every layer of every texture gets its own hue, so a layer that takes the wrong tint shows at a glance.
        private static float4 DebugRegionTints(int regionIndex, float tintLayersFlag)
        {
            float4 regionTints = new float4(0f, 0f, 0f, tintLayersFlag);
            for (int layerIndex = 0; layerIndex < 3; layerIndex++)
            {
                float hue = (regionIndex * 3 + layerIndex) / 12f;
                float brightness = layerIndex == 0 ? 0.95f : (layerIndex == 1 ? 0.55f : 1f);
                float saturation = layerIndex == 2 ? 0.35f : 0.8f;
                Color layerColour = Color.HSVToRGB(hue, saturation, brightness).linear;
                regionTints[layerIndex] = PackedTintMath.Pack(new float3(layerColour.r, layerColour.g, layerColour.b));
            }
            return regionTints;
        }

        private static List<OriginalTint> originalTints;

        // Citizens can draw as one flat colour, which hides a head piece that moved inside the head.
        // A colour keyed on the material name is the same before and after an entity cut, so sheets compare.
        private static void ApplyDebugTints(EntityManager entityManager, Entity rootEntity)
        {
            originalTints = new List<OriginalTint>();
            NativeArray<LinkedEntityGroup> linkedEntities =
                entityManager.GetBuffer<LinkedEntityGroup>(rootEntity).ToNativeArray(Allocator.Temp);
            for (int linkedIndex = 0; linkedIndex < linkedEntities.Length; linkedIndex++)
            {
                Entity partEntity = linkedEntities[linkedIndex].Value;
                if (!entityManager.HasComponent<BodyPartTint>(partEntity)
                    || !entityManager.HasComponent<MaterialMeshInfo>(partEntity)
                    || !entityManager.HasComponent<RenderMeshArray>(partEntity))
                {
                    continue;
                }

                RenderMeshArray renderMeshArray = entityManager.GetSharedComponentManaged<RenderMeshArray>(partEntity);
                Material material = renderMeshArray.GetMaterial(entityManager.GetComponentData<MaterialMeshInfo>(partEntity));
                string materialName = material != null ? material.name : "none";
                uint nameHash = 2166136261u;
                for (int characterIndex = 0; characterIndex < materialName.Length; characterIndex++)
                {
                    nameHash = (nameHash ^ materialName[characterIndex]) * 16777619u;
                }

                float hue = (nameHash % 360u) / 360f;
                float brightness = 0.55f + 0.4f * ((nameHash >> 9) % 4u) / 3f;
                Color debugColor = Color.HSVToRGB(hue, 0.85f, brightness);
                OriginalTint originalTint = new OriginalTint
                {
                    partEntity = partEntity,
                    tintValue = entityManager.GetComponentData<BodyPartTint>(partEntity).Value,
                };
                float4 mainDebugColour = new float4(debugColor.r, debugColor.g, debugColor.b, 1f);
                if (entityManager.HasComponent<RegionTintsAProperty>(partEntity)
                    && entityManager.HasComponent<RegionTintsBProperty>(partEntity)
                    && entityManager.HasComponent<RegionTintsCProperty>(partEntity)
                    && entityManager.HasComponent<RegionTintsDProperty>(partEntity))
                {
                    originalTint.hasColourRegions = true;
                    originalTint.regionTintsA = entityManager.GetComponentData<RegionTintsAProperty>(partEntity).Value;
                    originalTint.regionTintsB = entityManager.GetComponentData<RegionTintsBProperty>(partEntity).Value;
                    originalTint.regionTintsC = entityManager.GetComponentData<RegionTintsCProperty>(partEntity).Value;
                    originalTint.regionTintsD = entityManager.GetComponentData<RegionTintsDProperty>(partEntity).Value;
                    // The overall tint stays white so the layer colours read true.
                    mainDebugColour = new float4(1f, 1f, 1f, 1f);
                    entityManager.SetComponentData(partEntity, new RegionTintsAProperty { Value = DebugRegionTints(0, originalTint.regionTintsA.w) });
                    entityManager.SetComponentData(partEntity, new RegionTintsBProperty { Value = DebugRegionTints(1, originalTint.regionTintsB.w) });
                    entityManager.SetComponentData(partEntity, new RegionTintsCProperty { Value = DebugRegionTints(2, originalTint.regionTintsC.w) });
                    entityManager.SetComponentData(partEntity, new RegionTintsDProperty { Value = DebugRegionTints(3, originalTint.regionTintsD.w) });
                }
                originalTints.Add(originalTint);
                entityManager.SetComponentData(partEntity, new BodyPartTint { Value = mainDebugColour });
            }

            linkedEntities.Dispose();
        }

        private static void RestoreDebugTints()
        {
            if (originalTints == null || captureWorld == null || !captureWorld.IsCreated)
            {
                return;
            }

            EntityManager entityManager = captureWorld.EntityManager;
            for (int tintIndex = 0; tintIndex < originalTints.Count; tintIndex++)
            {
                OriginalTint originalTint = originalTints[tintIndex];
                if (entityManager.Exists(originalTint.partEntity)
                    && entityManager.HasComponent<BodyPartTint>(originalTint.partEntity))
                {
                    entityManager.SetComponentData(
                        originalTint.partEntity, new BodyPartTint { Value = originalTint.tintValue });
                    if (originalTint.hasColourRegions)
                    {
                        entityManager.SetComponentData(originalTint.partEntity, new RegionTintsAProperty { Value = originalTint.regionTintsA });
                        entityManager.SetComponentData(originalTint.partEntity, new RegionTintsBProperty { Value = originalTint.regionTintsB });
                        entityManager.SetComponentData(originalTint.partEntity, new RegionTintsCProperty { Value = originalTint.regionTintsC });
                        entityManager.SetComponentData(originalTint.partEntity, new RegionTintsDProperty { Value = originalTint.regionTintsD });
                    }
                }
            }

            originalTints = null;
        }

        private static void FinishCapture(string failureReason)
        {
            captureRunning = false;
            EditorApplication.update -= TickCapture;
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;

            bool worldAlive = captureWorld != null && captureWorld.IsCreated;
            if (worldAlive && originalLayers != null)
            {
                EntityManager entityManager = captureWorld.EntityManager;
                if (entityManager.Exists(unitRoot) && entityManager.HasComponent<AnimVisible>(unitRoot))
                {
                    entityManager.SetComponentEnabled<AnimVisible>(unitRoot, animVisibleWasEnabled);
                }
                if (entityManager.Exists(unitRoot) && entityManager.HasBuffer<PlaybackLayer>(unitRoot))
                {
                    DynamicBuffer<PlaybackLayer> layerBuffer = entityManager.GetBuffer<PlaybackLayer>(unitRoot);
                    layerBuffer.Clear();
                    for (int layerIndex = 0; layerIndex < originalLayers.Length; layerIndex++)
                    {
                        layerBuffer.Add(originalLayers[layerIndex]);
                    }
                }
            }

            RestoreDebugTints();
            RestoreSystems();
            WriteDoneFile(failureReason);

            if (captureCamera != null)
            {
                captureCamera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(captureCamera.gameObject);
            }

            if (captureTexture != null)
            {
                captureTexture.Release();
                UnityEngine.Object.DestroyImmediate(captureTexture);
            }

            if (contactSheet != null)
            {
                UnityEngine.Object.DestroyImmediate(contactSheet);
            }

            if (cellReadback != null)
            {
                UnityEngine.Object.DestroyImmediate(cellReadback);
            }

            Debug.Log("Unit motion capture '" + captureLabel + "' written to " + OutputRoot + "/" + captureLabel
                + (failureReason.Length > 0 ? " (stopped: " + failureReason + ")" : ""));
        }

        private static void WriteDoneFile(string failureReason)
        {
            StringBuilder report = new StringBuilder();
            report.AppendLine("clips: " + (registry.IsCreated ? registry.Value.clips.Length : 0));
            report.AppendLine("clips captured: " + clipCursor);
            report.AppendLine("unit entity: " + unitRoot.Index + ":" + unitRoot.Version);
            report.AppendLine("AnimVisible enabled on root: " + animVisibleWasEnabled);
            report.AppendLine("stopped early: " + (failureReason.Length > 0 ? failureReason : "no"));
            report.AppendLine("systems disabled during capture:");
            if (frozenSystems != null)
            {
                for (int frozenIndex = 0; frozenIndex < frozenSystems.Count; frozenIndex++)
                {
                    report.AppendLine("  " + frozenSystems[frozenIndex].name);
                }
            }

            report.AppendLine("clips skipped:");
            for (int noteIndex = 0; noteIndex < skippedClipNotes.Count; noteIndex++)
            {
                report.AppendLine("  " + skippedClipNotes[noteIndex]);
            }

            File.WriteAllText(OutputRoot + "/" + captureLabel + "/done.txt", report.ToString());
        }

        public static string CompareCaptures(string labelBefore, string labelAfter)
        {
            string beforeFolder = OutputRoot + "/" + SanitizeFileName(labelBefore);
            string afterFolder = OutputRoot + "/" + SanitizeFileName(labelAfter);
            HashSet<string> beforeNames = ListPngNames(beforeFolder);
            HashSet<string> afterNames = ListPngNames(afterFolder);

            List<string> rowTexts = new List<string>();
            List<float> rowSortKeys = new List<float>();
            List<string> missingNotes = new List<string>();
            foreach (string pngName in beforeNames)
            {
                if (!afterNames.Contains(pngName))
                {
                    missingNotes.Add(pngName + " missing in " + labelAfter);
                    continue;
                }

                Texture2D beforeSheet = LoadSheet(beforeFolder + "/" + pngName);
                Texture2D afterSheet = LoadSheet(afterFolder + "/" + pngName);
                float worstCoverage = 0f;
                float worstColor = 0f;
                int worstCell = 0;
                float worstScore = -1f;
                if (beforeSheet.width == afterSheet.width && beforeSheet.height == afterSheet.height)
                {
                    for (int cellIndex = 0; cellIndex < CellCount; cellIndex++)
                    {
                        Color[] beforePixels = beforeSheet.GetPixels(cellIndex * CellPixels, 0, CellPixels, CellPixels);
                        Color[] afterPixels = afterSheet.GetPixels(cellIndex * CellPixels, 0, CellPixels, CellPixels);
                        MeasureCell(beforePixels, afterPixels, out float coverageDifference, out float colorDifference);
                        float score = coverageDifference + colorDifference;
                        if (score > worstScore)
                        {
                            worstScore = score;
                            worstCoverage = coverageDifference;
                            worstColor = colorDifference;
                            worstCell = cellIndex;
                        }
                    }
                }
                else
                {
                    worstScore = 1000f;
                    worstCoverage = 1f;
                    worstColor = 1f;
                }

                UnityEngine.Object.DestroyImmediate(beforeSheet);
                UnityEngine.Object.DestroyImmediate(afterSheet);
                rowTexts.Add("| " + pngName + " | " + worstCell + " | " + worstCoverage.ToString("F4") + " | " + worstColor.ToString("F4") + " |");
                rowSortKeys.Add(worstScore);
            }

            foreach (string pngName in afterNames)
            {
                if (!beforeNames.Contains(pngName))
                {
                    missingNotes.Add(pngName + " missing in " + labelBefore);
                }
            }

            int[] order = new int[rowTexts.Count];
            for (int orderIndex = 0; orderIndex < order.Length; orderIndex++)
            {
                order[orderIndex] = orderIndex;
            }

            Array.Sort(order, (left, right) => rowSortKeys[right].CompareTo(rowSortKeys[left]));

            StringBuilder markdown = new StringBuilder();
            markdown.AppendLine("# Unit motion comparison: " + labelBefore + " vs " + labelAfter);
            markdown.AppendLine();
            markdown.AppendLine("Worst cell per clip, worst first. coverage = fraction of pixels whose alpha>0.5 differs; color = mean abs RGB difference over pixels opaque in both.");
            markdown.AppendLine();
            markdown.AppendLine("| clip sheet | worst cell | coverage diff | color diff |");
            markdown.AppendLine("|---|---|---|---|");
            for (int orderIndex = 0; orderIndex < order.Length; orderIndex++)
            {
                markdown.AppendLine(rowTexts[order[orderIndex]]);
            }

            markdown.AppendLine();
            markdown.AppendLine("## Missing files");
            for (int noteIndex = 0; noteIndex < missingNotes.Count; noteIndex++)
            {
                markdown.AppendLine("- " + missingNotes[noteIndex]);
            }

            string reportPath = OutputRoot + "/compare_" + SanitizeFileName(labelBefore) + "_" + SanitizeFileName(labelAfter) + ".md";
            Directory.CreateDirectory(OutputRoot);
            File.WriteAllText(reportPath, markdown.ToString());
            return reportPath;
        }

        private static void MeasureCell(Color[] beforePixels, Color[] afterPixels, out float coverageDifference, out float colorDifference)
        {
            int coverageMismatches = 0;
            int bothOpaqueCount = 0;
            float colorSum = 0f;
            for (int pixelIndex = 0; pixelIndex < beforePixels.Length; pixelIndex++)
            {
                Color beforePixel = beforePixels[pixelIndex];
                Color afterPixel = afterPixels[pixelIndex];
                bool beforeOpaque = beforePixel.a > 0.5f;
                bool afterOpaque = afterPixel.a > 0.5f;
                if (beforeOpaque != afterOpaque)
                {
                    coverageMismatches++;
                }
                else if (beforeOpaque)
                {
                    bothOpaqueCount++;
                    colorSum += (Mathf.Abs(beforePixel.r - afterPixel.r) + Mathf.Abs(beforePixel.g - afterPixel.g)
                        + Mathf.Abs(beforePixel.b - afterPixel.b)) / 3f;
                }
            }

            coverageDifference = coverageMismatches / (float)beforePixels.Length;
            colorDifference = bothOpaqueCount > 0 ? colorSum / bothOpaqueCount : 0f;
        }

        private static HashSet<string> ListPngNames(string folder)
        {
            HashSet<string> names = new HashSet<string>();
            if (Directory.Exists(folder))
            {
                foreach (string filePath in Directory.GetFiles(folder, "*.png"))
                {
                    names.Add(Path.GetFileName(filePath));
                }
            }

            return names;
        }

        private static Texture2D LoadSheet(string filePath)
        {
            Texture2D sheet = new Texture2D(2, 2, TextureFormat.ARGB32, false);
            sheet.LoadImage(File.ReadAllBytes(filePath));
            return sheet;
        }
    }
}
#endif
