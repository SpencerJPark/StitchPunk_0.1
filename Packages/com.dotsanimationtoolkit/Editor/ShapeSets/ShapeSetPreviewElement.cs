// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Previews a shape set: two shapes picked from the set, blended on the CPU, orbitable by dragging.</summary>
    public sealed class ShapeSetPreviewElement : VisualElement, IDisposable
    {
        private const string ShaderName = "Hidden/DotsAnimationToolkit/ShapeSetPreview";
        private const float FieldOfView = 30f;
        private const float DragDegreesPerPixel = 0.4f;
        private const float MaximumPitchDegrees = 80f;
        private const float MinimumViewportSize = 2f;
        private const float ViewportHeight = 260f;

        private static readonly int SliceReadModeId = Shader.PropertyToID("_SliceReadMode");
        private static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
        private static readonly int[] TintColourIds =
        {
            Shader.PropertyToID("_BaseColor"),
            Shader.PropertyToID("_SecondaryColor"),
            Shader.PropertyToID("_TertiaryColor"),
        };

        private readonly VisualElement controlsColumn;
        private readonly DropdownField shapeADropdown;
        private readonly DropdownField shapeBDropdown;
        private readonly Slider blendSlider;
        private readonly Image viewportImage;
        private readonly VisualElement emptyState;

        private readonly List<ShapeSetCorner> paddedShapeA = new List<ShapeSetCorner>();
        private readonly List<ShapeSetCorner> paddedShapeB = new List<ShapeSetCorner>();
        private readonly List<ShapeSetCorner> blendedCorners = new List<ShapeSetCorner>();
        private readonly List<Vector3> meshPositions = new List<Vector3>();
        private readonly List<Vector3> meshNormals = new List<Vector3>();
        private readonly List<Vector2> meshUvs = new List<Vector2>();
        private readonly List<Vector2> meshSlices = new List<Vector2>();
        private readonly List<int> meshIndices = new List<int>();

        private ShapeSetAsset shapeSet;
        private PreviewRenderUtility renderUtility;
        private Mesh mesh;
        private Material material;
        private Texture2DArray materialArray;
        private float yawDegrees = -20f;
        private float pitchDegrees = 10f;
        private int draggingPointerId = -1;

        public ShapeSetPreviewElement()
        {
            style.flexGrow = 1f;

            controlsColumn = new VisualElement();
            controlsColumn.style.flexShrink = 0f;
            controlsColumn.style.paddingLeft = 12f;
            controlsColumn.style.paddingRight = 12f;

            // One row each: side by side, the label column leaves a dropdown two letters wide in an Inspector.
            shapeADropdown = MakeShapeDropdown();
            shapeBDropdown = MakeShapeDropdown();

            blendSlider = new Slider(0f, 1f) { showInputField = true };
            blendSlider.style.flexGrow = 1f;
            blendSlider.RegisterValueChangedCallback(changeEvent => RenderViewport());
            VisualElement blendRow = ToolkitChrome.MakePropertyRow("Blend", blendSlider, "0 shows A, 1 shows B; the texture switches at halfway");
            blendRow.style.flexShrink = 0f;
            blendRow.style.height = 24f;
            blendRow.style.marginBottom = 4f;

            controlsColumn.Add(ToolkitChrome.MakePropertyRow("Shape A", shapeADropdown, "Shape on the blend's start"));
            controlsColumn.Add(ToolkitChrome.MakePropertyRow("Shape B", shapeBDropdown, "Shape on the blend's end"));
            controlsColumn.Add(blendRow);
            Add(controlsColumn);

            viewportImage = new Image();
            viewportImage.scaleMode = ScaleMode.StretchToFill;
            // Fixed: an Image sizes itself to its texture, and the texture is rendered at the Image's size. Left to grow,
            // each repaint makes the next one taller until the editor hangs.
            viewportImage.style.height = ViewportHeight;
            viewportImage.style.flexGrow = 0f;
            viewportImage.style.flexShrink = 0f;
            viewportImage.RegisterCallback<GeometryChangedEvent>(changeEvent => RenderViewport());
            viewportImage.RegisterCallback<PointerDownEvent>(OnViewportPointerDown);
            viewportImage.RegisterCallback<PointerMoveEvent>(OnViewportPointerMove);
            viewportImage.RegisterCallback<PointerUpEvent>(OnViewportPointerUp);
            Add(viewportImage);

            emptyState = ToolkitChrome.MakeEmptyState(
                "ShapeSetPreviewEmpty",
                "No shapes yet",
                "Fuse an assembly view, or add a cut from the Cutouts tab.",
                null,
                null);
            Add(emptyState);

            RegisterCallback<DetachFromPanelEvent>(changeEvent => ReleaseResources());
            RegisterCallback<AttachToPanelEvent>(changeEvent => RenderViewport());

            Refresh();
        }

        public void SetShapeSet(ShapeSetAsset set)
        {
            shapeSet = set;
            DestroyMaterial();
            Refresh();
        }

        public void Refresh()
        {
            int shapeCount = shapeSet != null ? shapeSet.shapes.Count : 0;
            bool hasShapes = shapeCount >= 1;
            controlsColumn.style.display = hasShapes ? DisplayStyle.Flex : DisplayStyle.None;
            viewportImage.style.display = hasShapes ? DisplayStyle.Flex : DisplayStyle.None;
            emptyState.style.display = hasShapes ? DisplayStyle.None : DisplayStyle.Flex;

            if (hasShapes)
            {
                List<string> shapeNames = new List<string>(shapeCount);
                for (int shapeIndex = 0; shapeIndex < shapeCount; shapeIndex++)
                {
                    ShapeSetShape shape = shapeSet.shapes[shapeIndex];
                    bool hasName = shape != null && !string.IsNullOrEmpty(shape.name);
                    shapeNames.Add(hasName ? shape.name : "Shape " + shapeIndex);
                }

                int defaultB = shapeCount > 1 ? 1 : 0;
                ApplyChoices(shapeADropdown, shapeNames, 0);
                ApplyChoices(shapeBDropdown, shapeNames, defaultB);
            }

            RenderViewport();
        }

        public void Dispose()
        {
            ReleaseResources();
        }

        public static void BlendCorners(
            IReadOnlyList<ShapeSetCorner> shapeA,
            IReadOnlyList<ShapeSetCorner> shapeB,
            float blend,
            List<ShapeSetCorner> blendedCorners)
        {
            List<ShapeSetCorner> paddedA = new List<ShapeSetCorner>();
            List<ShapeSetCorner> paddedB = new List<ShapeSetCorner>();
            BlendPadded(shapeA, shapeB, blend, paddedA, paddedB, blendedCorners);
        }

        private static void BlendPadded(
            IReadOnlyList<ShapeSetCorner> shapeA,
            IReadOnlyList<ShapeSetCorner> shapeB,
            float blend,
            List<ShapeSetCorner> paddedA,
            List<ShapeSetCorner> paddedB,
            List<ShapeSetCorner> blendedCorners)
        {
            int triangleBudget = Mathf.Max(shapeA.Count, shapeB.Count) / 3;
            ShapeSetTableMath.PadToBudget(shapeA, triangleBudget, paddedA);
            ShapeSetTableMath.PadToBudget(shapeB, triangleBudget, paddedB);

            // AS-Q2: the texture switches at halfway.
            bool useShapeBTexture = blend >= 0.5f;
            blendedCorners.Clear();
            for (int cornerIndex = 0; cornerIndex < paddedA.Count; cornerIndex++)
            {
                ShapeSetCorner cornerA = paddedA[cornerIndex];
                ShapeSetCorner cornerB = paddedB[cornerIndex];
                ShapeSetCorner textureSource = useShapeBTexture ? cornerB : cornerA;
                Vector3 blendedNormal = Vector3.Lerp(cornerA.normal, cornerB.normal, blend);
                blendedCorners.Add(new ShapeSetCorner
                {
                    position = Vector3.Lerp(cornerA.position, cornerB.position, blend),
                    normal = blendedNormal.sqrMagnitude > 1e-8f ? blendedNormal.normalized : new Vector3(0f, 0f, -1f),
                    partId = cornerA.partId,
                    uv = textureSource.uv,
                    sliceIndex = textureSource.sliceIndex,
                });
            }
        }

        private static DropdownField MakeShapeDropdown()
        {
            DropdownField dropdown = new DropdownField(new List<string>(), 0);
            dropdown.style.flexGrow = 1f;
            return dropdown;
        }

        private void ApplyChoices(DropdownField dropdown, List<string> shapeNames, int defaultIndex)
        {
            int previousIndex = dropdown.choices != null && dropdown.choices.Count > 0 ? dropdown.index : defaultIndex;
            dropdown.UnregisterValueChangedCallback(OnShapeChanged);
            dropdown.choices = new List<string>(shapeNames);
            int clampedIndex = Mathf.Clamp(previousIndex, 0, shapeNames.Count - 1);
            dropdown.SetValueWithoutNotify(shapeNames[clampedIndex]);
            dropdown.RegisterValueChangedCallback(OnShapeChanged);
        }

        private void OnShapeChanged(ChangeEvent<string> changeEvent)
        {
            RenderViewport();
        }

        private void OnViewportPointerDown(PointerDownEvent pointerEvent)
        {
            if (draggingPointerId >= 0)
            {
                return;
            }

            draggingPointerId = pointerEvent.pointerId;
            viewportImage.CapturePointer(draggingPointerId);
            pointerEvent.StopPropagation();
        }

        private void OnViewportPointerMove(PointerMoveEvent pointerEvent)
        {
            if (pointerEvent.pointerId != draggingPointerId)
            {
                return;
            }

            yawDegrees += pointerEvent.deltaPosition.x * DragDegreesPerPixel;
            pitchDegrees = Mathf.Clamp(
                pitchDegrees + pointerEvent.deltaPosition.y * DragDegreesPerPixel,
                -MaximumPitchDegrees,
                MaximumPitchDegrees);
            RenderViewport();
            pointerEvent.StopPropagation();
        }

        private void OnViewportPointerUp(PointerUpEvent pointerEvent)
        {
            if (pointerEvent.pointerId != draggingPointerId)
            {
                return;
            }

            viewportImage.ReleasePointer(draggingPointerId);
            draggingPointerId = -1;
            pointerEvent.StopPropagation();
        }

        private void RenderViewport()
        {
            if (shapeSet == null || shapeSet.shapes.Count < 1 || panel == null)
            {
                return;
            }

            Rect viewportRect = viewportImage.contentRect;
            if (float.IsNaN(viewportRect.width) || viewportRect.width < MinimumViewportSize || viewportRect.height < MinimumViewportSize)
            {
                return;
            }

            ShapeSetShape shapeA = FindShape(shapeADropdown.index);
            ShapeSetShape shapeB = FindShape(shapeBDropdown.index);
            if (shapeA == null || shapeB == null)
            {
                return;
            }

            BlendPadded(shapeA.corners, shapeB.corners, blendSlider.value, paddedShapeA, paddedShapeB, blendedCorners);
            RebuildMesh();
            EnsureMaterial();
            CopyBakedMaterialLook();
            EnsureRenderUtility();

            Bounds unionBounds = ShapeSetFuseBuilder.MeasureBounds(shapeA.corners);
            if (shapeB.corners.Count > 0)
            {
                Bounds boundsB = ShapeSetFuseBuilder.MeasureBounds(shapeB.corners);
                unionBounds = shapeA.corners.Count > 0 ? Encapsulated(unionBounds, boundsB) : boundsB;
            }

            float maximumExtent = Mathf.Max(unionBounds.extents.x, unionBounds.extents.y, unionBounds.extents.z, 0.001f);
            float distance = maximumExtent / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad) * 1.3f;
            Quaternion orbitRotation = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
            Camera previewCamera = renderUtility.camera;
            previewCamera.transform.position = unionBounds.center + orbitRotation * Vector3.back * distance;
            previewCamera.transform.rotation = orbitRotation;
            previewCamera.nearClipPlane = Mathf.Max(distance * 0.02f, 0.001f);
            previewCamera.farClipPlane = distance + maximumExtent * 4f;

            renderUtility.BeginPreview(viewportRect, GUIStyle.none);
            if (mesh.vertexCount > 0 && material != null)
            {
                renderUtility.DrawMesh(mesh, Matrix4x4.identity, material, 0);
            }

            previewCamera.Render();
            viewportImage.image = renderUtility.EndPreview();
            viewportImage.MarkDirtyRepaint();
        }

        private static Bounds Encapsulated(Bounds first, Bounds second)
        {
            first.Encapsulate(second);
            return first;
        }

        private ShapeSetShape FindShape(int shapeIndex)
        {
            if (shapeIndex < 0 || shapeIndex >= shapeSet.shapes.Count)
            {
                return null;
            }

            return shapeSet.shapes[shapeIndex];
        }

        private void RebuildMesh()
        {
            if (mesh == null)
            {
                mesh = new Mesh { name = "ShapeSetPreview", hideFlags = HideFlags.HideAndDontSave };
            }

            meshPositions.Clear();
            meshNormals.Clear();
            meshUvs.Clear();
            meshSlices.Clear();
            meshIndices.Clear();
            for (int cornerIndex = 0; cornerIndex < blendedCorners.Count; cornerIndex++)
            {
                ShapeSetCorner corner = blendedCorners[cornerIndex];
                meshPositions.Add(corner.position);
                meshNormals.Add(corner.normal);
                meshUvs.Add(corner.uv);
                meshSlices.Add(new Vector2(corner.sliceIndex, 0f));
                meshIndices.Add(cornerIndex);
            }

            mesh.Clear();
            mesh.indexFormat = blendedCorners.Count > 65535
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(meshPositions);
            mesh.SetNormals(meshNormals);
            mesh.SetUVs(0, meshUvs);
            mesh.SetUVs(2, meshSlices);
            mesh.SetIndices(meshIndices, MeshTopology.Triangles, 0);
            mesh.RecalculateBounds();
        }

        private void EnsureMaterial()
        {
            if (material != null && materialArray == shapeSet.array)
            {
                return;
            }

            DestroyMaterial();
            Shader previewShader = Shader.Find(ShaderName);
            if (previewShader != null && shapeSet.array != null)
            {
                material = new Material(previewShader) { hideFlags = HideFlags.HideAndDontSave };
                material.SetTexture("_MainTexArray", shapeSet.array);
                FlipbookAsset flipbook = FlipbookAssetUtility.FindFlipbookForArray(shapeSet.array);
                material.SetFloat(SliceReadModeId, flipbook != null ? (float)flipbook.readMode : 0f);
            }
            else
            {
                // R19: a missing shader or array shows neutral grey, never magenta.
                material = PreviewSurfaceMaterialResolver.CreateNeutralSurfaceMaterial();
                if (material != null)
                {
                    material.hideFlags = HideFlags.HideAndDontSave;
                }
            }

            materialArray = shapeSet.array;
        }

        // Copied on every render, so a tint or cutoff edited on the baked material shows at the next repaint.
        private void CopyBakedMaterialLook()
        {
            Material bakedMaterial = shapeSet.material;
            if (bakedMaterial == null || material == null)
            {
                return;
            }

            foreach (int colourId in TintColourIds)
            {
                if (bakedMaterial.HasProperty(colourId) && material.HasProperty(colourId))
                {
                    material.SetColor(colourId, bakedMaterial.GetColor(colourId));
                }
            }

            if (bakedMaterial.HasProperty(CutoffId) && material.HasProperty(CutoffId))
            {
                material.SetFloat(CutoffId, bakedMaterial.GetFloat(CutoffId));
            }
        }

        private void EnsureRenderUtility()
        {
            if (renderUtility != null)
            {
                return;
            }

            renderUtility = new PreviewRenderUtility();
            renderUtility.camera.fieldOfView = FieldOfView;
            renderUtility.camera.clearFlags = CameraClearFlags.SolidColor;
            renderUtility.camera.backgroundColor = new Color(0.17f, 0.17f, 0.18f, 1f);
        }

        private void DestroyMaterial()
        {
            if (material != null)
            {
                UnityEngine.Object.DestroyImmediate(material);
            }

            material = null;
            materialArray = null;
        }

        private void ReleaseResources()
        {
            if (renderUtility != null)
            {
                renderUtility.Cleanup();
                renderUtility = null;
            }

            viewportImage.image = null;
            draggingPointerId = -1;
            if (mesh != null)
            {
                UnityEngine.Object.DestroyImmediate(mesh);
                mesh = null;
            }

            DestroyMaterial();
        }
    }
}
