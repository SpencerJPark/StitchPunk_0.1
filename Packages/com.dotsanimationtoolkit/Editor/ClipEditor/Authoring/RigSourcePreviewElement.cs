// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>
    /// Viewport of the prefab a new rig is being cut from: an inert preview-scene copy the camera
    /// orbits, showing which of its nodes are ticked as targets and which one is being edited.
    /// Nodes are addressed by the same hierarchy path a <c>RigTargetDefinition</c> stores.
    /// </summary>
    public sealed class RigSourcePreviewElement : VisualElement, IDisposable
    {
        // One renderer of the preview copy, plus how the prefab author left it — restored whenever a
        // node goes back to being excluded, since including one forces it visible.
        private sealed class PreviewNode
        {
            public Renderer CopiedRenderer;
            public Material[] AuthoredMaterials;
            public bool AuthoredRendererEnabled;
            public bool AuthoredObjectActive;
        }

        private const string SourceCopyObjectName = "NewRigPreviewSourceCopy";

        // Copies a live preview still owns. A domain reload clears this while the HideAndDontSave
        // copies themselves survive in the preview scene, so anything named SourceCopyObjectName
        // that is missing from here is stranded and gets swept.
        private static readonly HashSet<GameObject> OwnedSourceCopies = new HashSet<GameObject>();

        private PreviewRenderUtility renderUtility;
        private readonly PreviewOrbitCameraRig cameraRig = new PreviewOrbitCameraRig();
        private readonly PreviewCameraNavigation cameraNavigation = new PreviewCameraNavigation();
        private readonly PreviewSceneGizmos sceneGizmos = new PreviewSceneGizmos();
        private bool sceneGizmosAdded;

        private Image viewportImage;
        private Label statusLabel;
        private ToolbarToggle showExcludedToggle;
        private ToolbarButton resetCameraButton;

        private GameObject prefabCopyRoot;
        private readonly Dictionary<string, PreviewNode> nodesBySourcePath =
            new Dictionary<string, PreviewNode>();
        private readonly HashSet<string> excludedNodePaths = new HashSet<string>();
        private string focusedNodePath;
        // One ghost material per source texture, so an untargeted part keeps its own silhouette.
        private readonly Dictionary<Texture, Material> excludedNodeMaterialsByTexture = new Dictionary<Texture, Material>();
        private bool showExcludedNodes = true;
        private float lastTickTimeSinceStartup;

        public RigSourcePreviewElement()
        {
            style.flexGrow = 1f;

            ViewportFrameElement frame = new ViewportFrameElement();

            resetCameraButton = frame.AddResetCameraButton(() => cameraNavigation.ResetView());
            resetCameraButton.name = "new-rig-reset-camera-button";
            resetCameraButton.tooltip = "Put the camera back head-on, framing the whole prefab.";

            showExcludedToggle = frame.AddRailToggle(
                "d_scenevis_visible",
                "Keep the nodes you have not ticked on screen, greyed out. Turn it off to see only "
                + "what the new rig will actually carry.",
                "Untargeted",
                true);
            showExcludedToggle.name = "new-rig-show-excluded-toggle";
            showExcludedToggle.RegisterValueChangedCallback(changeEvent =>
            {
                showExcludedNodes = changeEvent.newValue;
                RefreshNodeAppearance();
            });

            viewportImage = frame.ViewportImage;
            Add(frame);

            statusLabel = ToolkitChrome.MakeHint("Assign a source prefab to see it here.");
            statusLabel.name = "rig-preview-status";
            Add(statusLabel);

            cameraNavigation.Rig = cameraRig;
            cameraNavigation.AttachTo(viewportImage);
            AttachPiecePicking();

            RegisterCallback<AttachToPanelEvent>(attachEvent => EditorApplication.update += Tick);
            RegisterCallback<DetachFromPanelEvent>(detachEvent => EditorApplication.update -= Tick);
        }

        /// <summary>Raised on a plain left click with the node path of the front-most piece under the pointer.</summary>
        public event Action<string> PiecePicked;

        private const float ClickMoveTolerancePixels = 4f;

        // Observes the same events the orbit gesture uses without consuming them, so a drag still orbits.
        private void AttachPiecePicking()
        {
            Vector2 pressPosition = Vector2.zero;
            bool pressArmed = false;
            viewportImage.RegisterCallback<PointerDownEvent>(downEvent =>
            {
                pressArmed = downEvent.button == 0 && downEvent.clickCount < 2;
                pressPosition = downEvent.localPosition;
            });
            viewportImage.RegisterCallback<PointerUpEvent>(upEvent =>
            {
                bool wasClick = pressArmed && upEvent.button == 0
                    && Vector2.Distance(pressPosition, upEvent.localPosition) < ClickMoveTolerancePixels;
                pressArmed = false;
                if (!wasClick || PiecePicked == null)
                {
                    return;
                }
                string pickedPath = PickNodePathAt(upEvent.localPosition);
                if (!string.IsNullOrEmpty(pickedPath))
                {
                    PiecePicked(pickedPath);
                }
            });
        }

        // Nearest triangle hit along the camera ray wins, so layered cutout quads resolve to the top one.
        private string PickNodePathAt(Vector2 localPosition)
        {
            if (renderUtility == null || prefabCopyRoot == null)
            {
                return null;
            }
            Rect viewportRect = viewportImage.contentRect;
            if (viewportRect.width < 1f || viewportRect.height < 1f)
            {
                return null;
            }

            float normalizedX = (localPosition.x - viewportRect.x) / viewportRect.width;
            float normalizedY = 1f - (localPosition.y - viewportRect.y) / viewportRect.height;
            if (normalizedX < 0f || normalizedX > 1f || normalizedY < 0f || normalizedY > 1f)
            {
                return null;
            }

            cameraRig.ApplyTo(renderUtility.camera);
            Ray pointerRay = renderUtility.camera.ViewportPointToRay(new Vector3(normalizedX, normalizedY, 0f));

            string nearestPath = null;
            float nearestDistance = float.MaxValue;
            foreach (KeyValuePair<string, PreviewNode> nodeEntry in nodesBySourcePath)
            {
                Renderer candidate = nodeEntry.Value.CopiedRenderer;
                if (candidate == null || !candidate.enabled || !candidate.gameObject.activeInHierarchy)
                {
                    continue;
                }
                float boundsDistance;
                if (!candidate.bounds.IntersectRay(pointerRay, out boundsDistance))
                {
                    continue;
                }

                float hitDistance;
                if (!TryRayHitRendererMesh(pointerRay, candidate, boundsDistance, out hitDistance))
                {
                    continue;
                }
                if (hitDistance < nearestDistance)
                {
                    nearestDistance = hitDistance;
                    nearestPath = nodeEntry.Key;
                }
            }
            return nearestPath;
        }

        private static bool TryRayHitRendererMesh(Ray ray, Renderer candidate, float boundsDistance, out float hitDistance)
        {
            hitDistance = boundsDistance;
            Mesh mesh = null;
            if (candidate is SkinnedMeshRenderer skinned)
            {
                mesh = skinned.sharedMesh;
            }
            else
            {
                MeshFilter filter = candidate.GetComponent<MeshFilter>();
                mesh = filter != null ? filter.sharedMesh : null;
            }
            // Without readable geometry the bounds hit is the best answer available.
            if (mesh == null || !mesh.isReadable)
            {
                return true;
            }

            Matrix4x4 localToWorld = candidate.transform.localToWorldMatrix;
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            bool hasHit = false;
            float nearest = float.MaxValue;
            for (int triangleIndex = 0; triangleIndex + 2 < triangles.Length; triangleIndex += 3)
            {
                Vector3 cornerA = localToWorld.MultiplyPoint3x4(vertices[triangles[triangleIndex]]);
                Vector3 cornerB = localToWorld.MultiplyPoint3x4(vertices[triangles[triangleIndex + 1]]);
                Vector3 cornerC = localToWorld.MultiplyPoint3x4(vertices[triangles[triangleIndex + 2]]);
                float distance;
                if (TryRayHitTriangle(ray, cornerA, cornerB, cornerC, out distance) && distance < nearest)
                {
                    nearest = distance;
                    hasHit = true;
                }
            }
            hitDistance = nearest;
            return hasHit;
        }

        // Moller-Trumbore, double sided.
        private static bool TryRayHitTriangle(Ray ray, Vector3 cornerA, Vector3 cornerB, Vector3 cornerC, out float distance)
        {
            distance = 0f;
            Vector3 edgeAB = cornerB - cornerA;
            Vector3 edgeAC = cornerC - cornerA;
            Vector3 directionCrossEdge = Vector3.Cross(ray.direction, edgeAC);
            float determinant = Vector3.Dot(edgeAB, directionCrossEdge);
            if (Mathf.Abs(determinant) < 1e-8f)
            {
                return false;
            }
            float inverseDeterminant = 1f / determinant;
            Vector3 originToA = ray.origin - cornerA;
            float barycentricU = Vector3.Dot(originToA, directionCrossEdge) * inverseDeterminant;
            if (barycentricU < 0f || barycentricU > 1f)
            {
                return false;
            }
            Vector3 originCrossEdge = Vector3.Cross(originToA, edgeAB);
            float barycentricV = Vector3.Dot(ray.direction, originCrossEdge) * inverseDeterminant;
            if (barycentricV < 0f || barycentricU + barycentricV > 1f)
            {
                return false;
            }
            distance = Vector3.Dot(edgeAC, originCrossEdge) * inverseDeterminant;
            return distance > 0f;
        }

        /// <summary>Re-points the preview at a prefab, or clears it when given null.</summary>
        public void ShowPrefab(GameObject prefab)
        {
            RebuildPrefabCopy(prefab);

            if (prefab == null)
            {
                statusLabel.text = "Assign a source prefab to see it here.";
                cameraRig.ClearFrameTarget();
                cameraRig.ResetView();
                return;
            }

            int rendererCount = nodesBySourcePath.Count;
            statusLabel.text = prefab.name + " · " + rendererCount + (rendererCount == 1 ? " renderer" : " renderers");
            cameraRig.SetFrameTarget(MeasurePrefabCopyBounds());
            cameraRig.ResetView();
        }

        /// <summary>Marks whether a node is ticked as a rig target, which is what its shading shows.</summary>
        public void SetNodeIncluded(string sourceNodePath, bool isIncluded)
        {
            if (string.IsNullOrEmpty(sourceNodePath))
            {
                return;
            }
            if (isIncluded)
            {
                excludedNodePaths.Remove(sourceNodePath);
            }
            else
            {
                excludedNodePaths.Add(sourceNodePath);
            }
            RefreshNodeAppearance();
        }

        /// <summary>Boxes one node in the viewport and makes it what F frames. Unknown paths clear the box.</summary>
        public void FocusNode(string sourceNodePath)
        {
            focusedNodePath = sourceNodePath;

            PreviewNode focusedNode;
            if (string.IsNullOrEmpty(sourceNodePath)
                || !nodesBySourcePath.TryGetValue(sourceNodePath, out focusedNode)
                || focusedNode.CopiedRenderer == null)
            {
                ClearFocus();
                return;
            }

            Bounds focusedBounds = focusedNode.CopiedRenderer.bounds;
            sceneGizmos.EnsureBuilt();
            sceneGizmos.ShowSelection(focusedBounds.center, Quaternion.identity, focusedBounds.size);
            cameraRig.SetFrameTarget(focusedBounds);
        }

        /// <summary>Drops the focus box and puts F back on the whole prefab.</summary>
        public void ClearFocus()
        {
            focusedNodePath = null;
            sceneGizmos.HideSelection();
            if (prefabCopyRoot != null)
            {
                cameraRig.SetFrameTarget(MeasurePrefabCopyBounds());
            }
        }

        // Runs whether or not a prefab is assigned: an empty viewport still has to draw its grid, or
        // the pane opens looking broken rather than empty.
        private void Tick()
        {
            float nowSinceStartup = (float)EditorApplication.timeSinceStartup;
            float deltaSeconds = lastTickTimeSinceStartup > 0f
                ? nowSinceStartup - lastTickTimeSinceStartup
                : 0f;
            lastTickTimeSinceStartup = nowSinceStartup;

            cameraNavigation.StepFly(deltaSeconds);
            RenderViewport();
        }

        private void RenderViewport()
        {
            if (viewportImage == null)
            {
                return;
            }
            Rect viewportRect = viewportImage.contentRect;
            if (float.IsNaN(viewportRect.width) || viewportRect.width < 1f || viewportRect.height < 1f)
            {
                return;
            }

            EnsureRenderUtility();

            sceneGizmos.EnsureBuilt();
            if (!sceneGizmosAdded && sceneGizmos.GridObject != null && sceneGizmos.SelectionObject != null)
            {
                renderUtility.AddSingleGO(sceneGizmos.GridObject);
                renderUtility.AddSingleGO(sceneGizmos.SelectionObject);
                sceneGizmosAdded = true;
            }

            renderUtility.BeginPreview(viewportRect, GUIStyle.none);
            cameraRig.ApplyTo(renderUtility.camera);
            renderUtility.camera.Render();
            viewportImage.image = renderUtility.EndPreview();
            viewportImage.MarkDirtyRepaint();
        }

        private void EnsureRenderUtility()
        {
            if (renderUtility != null)
            {
                return;
            }
            renderUtility = new PreviewRenderUtility();
            renderUtility.camera.fieldOfView = 45f;
            renderUtility.camera.nearClipPlane = 0.1f;
            renderUtility.camera.farClipPlane = 200f;
            renderUtility.camera.clearFlags = CameraClearFlags.SolidColor;
            renderUtility.camera.backgroundColor = new Color(0.17f, 0.17f, 0.18f, 1f);
            renderUtility.ambientColor = new Color(0.45f, 0.45f, 0.45f, 1f);
            renderUtility.lights[0].intensity = 1.1f;
            renderUtility.lights[0].transform.rotation = Quaternion.Euler(40f, 40f, 0f);
            renderUtility.lights[1].intensity = 0.5f;
            renderUtility.lights[1].transform.rotation = Quaternion.Euler(-20f, -110f, 0f);
        }

        private void RebuildPrefabCopy(GameObject prefab)
        {
            DestroyPrefabCopy();
            SweepStrandedSourceCopies();
            excludedNodePaths.Clear();
            focusedNodePath = null;
            sceneGizmos.HideSelection();

            if (prefab == null)
            {
                return;
            }
            EnsureRenderUtility();

            prefabCopyRoot = UnityEngine.Object.Instantiate(prefab);
            prefabCopyRoot.name = SourceCopyObjectName;
            prefabCopyRoot.hideFlags = HideFlags.HideAndDontSave;
            OwnedSourceCopies.Add(prefabCopyRoot);
            // Put back at the origin so the copy stands on the grid rather than wherever the prefab
            // happens to have been authored, which is often hundreds of units out.
            prefabCopyRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            prefabCopyRoot.transform.localScale = prefab.transform.localScale;
            renderUtility.AddSingleGO(prefabCopyRoot);

            Renderer[] copiedRenderers = prefabCopyRoot.GetComponentsInChildren<Renderer>(true);
            for (int rendererIndex = 0; rendererIndex < copiedRenderers.Length; rendererIndex++)
            {
                Renderer copiedRenderer = copiedRenderers[rendererIndex];
                string nodePath = PrefabAuthoringBridge.GetHierarchyPath(
                    copiedRenderer.transform, prefabCopyRoot.transform);
                if (string.IsNullOrEmpty(nodePath) || nodesBySourcePath.ContainsKey(nodePath))
                {
                    continue;
                }
                nodesBySourcePath.Add(nodePath, new PreviewNode
                {
                    CopiedRenderer = copiedRenderer,
                    AuthoredMaterials = copiedRenderer.sharedMaterials,
                    AuthoredRendererEnabled = copiedRenderer.enabled,
                    AuthoredObjectActive = copiedRenderer.gameObject.activeSelf
                });
            }
        }

        // Three states per node, and the tick is what separates them: a target is shown as authored,
        // an untargeted node is greyed back, and with the rail toggle off it is gone entirely.
        private void RefreshNodeAppearance()
        {
            foreach (KeyValuePair<string, PreviewNode> nodeEntry in nodesBySourcePath)
            {
                PreviewNode node = nodeEntry.Value;
                if (node.CopiedRenderer == null)
                {
                    continue;
                }

                bool isExcluded = excludedNodePaths.Contains(nodeEntry.Key);
                if (!isExcluded)
                {
                    // Forced visible rather than left as authored: ticking a node the prefab had
                    // switched off is the author saying the rig carries it, and a target that draws
                    // nothing would read as a broken tick.
                    node.CopiedRenderer.gameObject.SetActive(true);
                    node.CopiedRenderer.enabled = true;
                    node.CopiedRenderer.sharedMaterials = node.AuthoredMaterials;
                    continue;
                }

                node.CopiedRenderer.gameObject.SetActive(node.AuthoredObjectActive);
                node.CopiedRenderer.enabled = showExcludedNodes && node.AuthoredRendererEnabled;
                if (!showExcludedNodes)
                {
                    continue;
                }

                Material[] greyedMaterials = new Material[node.AuthoredMaterials.Length];
                for (int slotIndex = 0; slotIndex < greyedMaterials.Length; slotIndex++)
                {
                    greyedMaterials[slotIndex] = EnsureExcludedNodeMaterial(node.AuthoredMaterials[slotIndex]);
                }
                node.CopiedRenderer.sharedMaterials = greyedMaterials;
            }
        }

        // A faint ghost of the part's own art. Setting _Surface alone does not make a URP material
        // transparent -- the blend state and keyword must follow, or it draws as an opaque grey box.
        private Material EnsureExcludedNodeMaterial(Material authoredMaterial)
        {
            Texture authoredTexture = ResolveMainTexture(authoredMaterial);
            Texture textureKey = authoredTexture != null ? authoredTexture : Texture2D.whiteTexture;
            Material ghostMaterial;
            if (excludedNodeMaterialsByTexture.TryGetValue(textureKey, out ghostMaterial) && ghostMaterial != null)
            {
                return ghostMaterial;
            }

            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlitShader == null)
            {
                unlitShader = Shader.Find("Unlit/Transparent");
            }
            ghostMaterial = new Material(unlitShader);
            ghostMaterial.hideFlags = HideFlags.HideAndDontSave;
            Color ghostTint = new Color(0.7f, 0.72f, 0.76f, 0.3f);
            ghostMaterial.SetColor("_BaseColor", ghostTint);
            ghostMaterial.SetColor("_Color", ghostTint);
            ghostMaterial.SetTexture("_BaseMap", textureKey);
            ghostMaterial.SetTexture("_MainTex", textureKey);
            ghostMaterial.SetFloat("_Surface", 1f);
            ghostMaterial.SetFloat("_Blend", 0f);
            ghostMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            ghostMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            ghostMaterial.SetFloat("_ZWrite", 0f);
            ghostMaterial.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            ghostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            // The painted art cuts its silhouette by alpha test, not blend; without the same clip the
            // part's transparent (black) texels still tint a full rectangle. The cutoff is scaled by
            // the ghost's 0.3 alpha, so it keeps texels the source shader would keep.
            ghostMaterial.SetFloat("_AlphaClip", 1f);
            ghostMaterial.SetFloat("_Cutoff", 0.15f);
            ghostMaterial.EnableKeyword("_ALPHATEST_ON");
            ghostMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            excludedNodeMaterialsByTexture[textureKey] = ghostMaterial;
            return ghostMaterial;
        }

        private static Texture ResolveMainTexture(Material authoredMaterial)
        {
            if (authoredMaterial == null)
            {
                return null;
            }
            if (authoredMaterial.HasProperty("_BaseMap") && authoredMaterial.GetTexture("_BaseMap") is Texture2D baseMap)
            {
                return baseMap;
            }
            if (authoredMaterial.HasProperty("_MainTex") && authoredMaterial.GetTexture("_MainTex") is Texture2D mainTexture)
            {
                return mainTexture;
            }
            return null;
        }

        // A prefab with no renderers, or one whose renderers are all switched off, measures as an
        // empty box; framing that would drop the camera a metre from the origin with nothing in it.
        private Bounds MeasurePrefabCopyBounds()
        {
            bool hasAnyBounds = false;
            Bounds combinedBounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (KeyValuePair<string, PreviewNode> nodeEntry in nodesBySourcePath)
            {
                Renderer copiedRenderer = nodeEntry.Value.CopiedRenderer;
                if (copiedRenderer == null)
                {
                    continue;
                }
                Bounds rendererBounds = copiedRenderer.bounds;
                if (rendererBounds.extents.sqrMagnitude < 0.0000001f)
                {
                    continue;
                }
                if (!hasAnyBounds)
                {
                    combinedBounds = rendererBounds;
                    hasAnyBounds = true;
                    continue;
                }
                combinedBounds.Encapsulate(rendererBounds);
            }
            return hasAnyBounds ? combinedBounds : new Bounds(new Vector3(0f, 1f, 0f), Vector3.one * 2f);
        }

        private void DestroyPrefabCopy()
        {
            nodesBySourcePath.Clear();
            if (prefabCopyRoot != null)
            {
                OwnedSourceCopies.Remove(prefabCopyRoot);
                UnityEngine.Object.DestroyImmediate(prefabCopyRoot);
                prefabCopyRoot = null;
            }
        }

        // GameObject.Find cannot see a HideAndDontSave object, so the stranded copies a domain
        // reload left behind are only reachable through Resources.FindObjectsOfTypeAll.
        private static void SweepStrandedSourceCopies()
        {
            OwnedSourceCopies.RemoveWhere(ownedCopy => ownedCopy == null);
            GameObject[] allObjects = Resources.FindObjectsOfTypeAll<GameObject>();
            for (int objectIndex = 0; objectIndex < allObjects.Length; objectIndex++)
            {
                GameObject candidate = allObjects[objectIndex];
                if (candidate != null
                    && candidate.name == SourceCopyObjectName
                    && !OwnedSourceCopies.Contains(candidate))
                {
                    UnityEngine.Object.DestroyImmediate(candidate);
                }
            }
        }

        public void Dispose()
        {
            EditorApplication.update -= Tick;
            DestroyPrefabCopy();
            foreach (Material ghostMaterial in excludedNodeMaterialsByTexture.Values)
            {
                if (ghostMaterial != null)
                {
                    UnityEngine.Object.DestroyImmediate(ghostMaterial);
                }
            }
            excludedNodeMaterialsByTexture.Clear();
            sceneGizmos.Dispose();
            sceneGizmosAdded = false;
            if (renderUtility != null)
            {
                renderUtility.Cleanup();
                renderUtility = null;
            }
        }
    }
}
