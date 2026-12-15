// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotsAnimationToolkit.Editor
{
    // Owns one PreviewRenderUtility and draws a view's posed pieces into it, each piece a mesh textured with its slice.
    // Whoever creates one disposes it (the 3D viewport, the 2D canvas); a static cache would leak across a domain reload.
    public sealed class SheetAssemblyPieceRenderer : IDisposable
    {
        private const int SixteenBitIndexPointLimit = 65000;

        private sealed class PieceSlot
        {
            public GameObject slotObject;
            public Mesh mesh;
            public Material material;
        }

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly List<SheetAssemblyPosedPiece> pieces = new List<SheetAssemblyPosedPiece>();
        private readonly List<string> problems = new List<string>();
        private readonly List<PieceSlot> slots = new List<PieceSlot>();
        private readonly HashSet<GameObject> addedSceneObjects = new HashSet<GameObject>();
        private readonly FlipbookLayerThumbnailCache thumbnailCache = new FlipbookLayerThumbnailCache();
        private PreviewRenderUtility renderUtility;

        public IReadOnlyList<SheetAssemblyPosedPiece> Pieces => pieces;

        public IReadOnlyList<string> Problems => problems;

        public Camera Camera
        {
            get
            {
                EnsureRenderUtility();
                return renderUtility.camera;
            }
        }

        public void Rebuild(SheetAssemblyAsset assembly, int facingIndex)
        {
            pieces.Clear();
            problems.Clear();
            if (assembly != null)
            {
                SheetAssemblyPieceGeometry.BuildPosedPieces(assembly, facingIndex, pieces, problems);
            }

            EnsureRenderUtility();
            while (slots.Count < pieces.Count)
            {
                slots.Add(CreateSlot());
            }

            for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
            {
                PieceSlot slot = slots[slotIndex];
                if (slotIndex >= pieces.Count)
                {
                    slot.slotObject.SetActive(false);
                    continue;
                }
                FillSlot(slot, assembly, pieces[slotIndex]);
                slot.slotObject.SetActive(true);
            }
        }

        public Bounds MeasureAssemblyBounds()
        {
            bool hasPoint = false;
            Bounds assemblyBounds = new Bounds(Vector3.zero, Vector3.one);
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                SheetAssemblyPosedPiece piece = pieces[pieceIndex];
                for (int pointIndex = 0; pointIndex < piece.piecePositions.Count; pointIndex++)
                {
                    Vector3 point = piece.AssemblyPosition(pointIndex);
                    if (!hasPoint)
                    {
                        assemblyBounds = new Bounds(point, Vector3.zero);
                        hasPoint = true;
                    }
                    else
                    {
                        assemblyBounds.Encapsulate(point);
                    }
                }
            }
            return assemblyBounds;
        }

        public void AddSceneObject(GameObject sceneObject)
        {
            if (sceneObject == null)
            {
                return;
            }
            EnsureRenderUtility();
            if (addedSceneObjects.Add(sceneObject))
            {
                renderUtility.AddSingleGO(sceneObject);
            }
        }

        public Texture Render(Rect viewportRect)
        {
            if (float.IsNaN(viewportRect.width) || float.IsNaN(viewportRect.height)
                || viewportRect.width < 1f || viewportRect.height < 1f)
            {
                return null;
            }
            EnsureRenderUtility();
            renderUtility.BeginPreview(viewportRect, GUIStyle.none);
            renderUtility.camera.Render();
            return renderUtility.EndPreview();
        }

        public void Dispose()
        {
            for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
            {
                PieceSlot slot = slots[slotIndex];
                if (slot.slotObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(slot.slotObject);
                }
                if (slot.mesh != null)
                {
                    UnityEngine.Object.DestroyImmediate(slot.mesh);
                }
                if (slot.material != null)
                {
                    UnityEngine.Object.DestroyImmediate(slot.material);
                }
            }
            slots.Clear();
            pieces.Clear();
            problems.Clear();
            thumbnailCache.Dispose();
            addedSceneObjects.Clear();
            if (renderUtility != null)
            {
                renderUtility.Cleanup();
                renderUtility = null;
            }
        }

        private void EnsureRenderUtility()
        {
            if (renderUtility != null)
            {
                return;
            }
            renderUtility = new PreviewRenderUtility();
            renderUtility.camera.fieldOfView = 45f;
            renderUtility.camera.nearClipPlane = 0.01f;
            renderUtility.camera.farClipPlane = 200f;
            renderUtility.camera.clearFlags = CameraClearFlags.SolidColor;
            renderUtility.camera.backgroundColor = new Color(0.17f, 0.17f, 0.18f, 1f);
            renderUtility.ambientColor = Color.white;
        }

        private PieceSlot CreateSlot()
        {
            PieceSlot slot = new PieceSlot();
            slot.mesh = new Mesh();
            slot.mesh.name = "SheetAssemblyPieceMesh";
            slot.mesh.hideFlags = HideFlags.HideAndDontSave;
            slot.mesh.MarkDynamic();
            slot.material = CreatePieceMaterial();

            slot.slotObject = new GameObject("SheetAssemblyPiece");
            slot.slotObject.hideFlags = HideFlags.HideAndDontSave;
            MeshFilter meshFilter = slot.slotObject.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = slot.mesh;
            MeshRenderer meshRenderer = slot.slotObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = slot.material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            slot.slotObject.SetActive(false);
            renderUtility.AddSingleGO(slot.slotObject);
            return slot;
        }

        private void FillSlot(PieceSlot slot, SheetAssemblyAsset assembly, SheetAssemblyPosedPiece piece)
        {
            int pointCount = piece.piecePositions.Count;
            Vector3[] vertices = new Vector3[pointCount];
            for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
            {
                vertices[pointIndex] = piece.AssemblyPosition(pointIndex);
            }

            slot.mesh.Clear();
            slot.mesh.indexFormat = pointCount > SixteenBitIndexPointLimit ? IndexFormat.UInt32 : IndexFormat.UInt16;
            slot.mesh.SetVertices(vertices);
            slot.mesh.SetUVs(0, piece.sliceUvs);
            slot.mesh.SetTriangles(piece.triangles, 0);
            slot.mesh.RecalculateBounds();

            FlipbookReadMode readMode = FlipbookReadMode.Colour;
            if (piece.partIndex >= 0 && piece.partIndex < assembly.parts.Count && assembly.parts[piece.partIndex].flipbook != null)
            {
                readMode = assembly.parts[piece.partIndex].flipbook.readMode;
            }

            Texture2D sliceTexture = null;
            if (piece.array != null)
            {
                sliceTexture = thumbnailCache.GetLayerThumbnail(piece.array, piece.sliceIndex, readMode);
            }
            if (slot.material.HasProperty(BaseMapId))
            {
                slot.material.SetTexture(BaseMapId, sliceTexture);
            }
            if (slot.material.HasProperty(MainTexId))
            {
                slot.material.SetTexture(MainTexId, sliceTexture);
            }
        }

        private static Material CreatePieceMaterial()
        {
            Shader pieceShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (pieceShader == null)
            {
                pieceShader = Shader.Find("Unlit/Transparent Cutout");
            }
            if (pieceShader == null)
            {
                return PreviewSurfaceMaterialResolver.CreateNeutralSurfaceMaterial();
            }

            Material pieceMaterial = new Material(pieceShader);
            pieceMaterial.name = "SheetAssemblyPiece";
            pieceMaterial.hideFlags = HideFlags.HideAndDontSave;
            if (pieceMaterial.HasProperty(BaseColorId))
            {
                pieceMaterial.SetColor(BaseColorId, Color.white);
            }
            if (pieceMaterial.HasProperty(ColorId))
            {
                pieceMaterial.SetColor(ColorId, Color.white);
            }
            pieceMaterial.SetFloat("_AlphaClip", 1f);
            pieceMaterial.SetFloat("_Cutoff", 0.5f);
            pieceMaterial.EnableKeyword("_ALPHATEST_ON");
            pieceMaterial.SetFloat("_Cull", 0f);
            return pieceMaterial;
        }
    }
}
