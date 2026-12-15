// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // The Assemblies 3D viewport's floor grid and its 1-unit reference, as line meshes (no Handles in a package Editor).
    public sealed class SheetAssembly3DSceneFurniture : IDisposable
    {
        private const int GridHalfLineCount = 5;
        private const float FineCellSize = 0.25f;
        private const float FineHalfExtent = 1f;

        private static readonly Color FloorLineColor = new Color(0.24f, 0.24f, 0.26f, 1f);
        private static readonly Color FineLineColor = new Color(0.17f, 0.17f, 0.19f, 1f);
        private static readonly Color HorizontalAxisColor = new Color(0.68f, 0.32f, 0.30f, 1f);
        private static readonly Color DepthAxisColor = new Color(0.30f, 0.48f, 0.76f, 1f);
        private static readonly Color ReferenceColor = new Color(0.95f, 0.75f, 0.30f, 1f);

        private GameObject gridObject;
        private GameObject referenceObject;
        private Mesh gridMesh;
        private Mesh referenceMesh;
        private Material lineMaterial;

        public GameObject GridObject => gridObject;

        public GameObject ReferenceObject => referenceObject;

        public void EnsureBuilt()
        {
            if (lineMaterial == null)
            {
                lineMaterial = PreviewLineMaterial.Create("SheetAssembly3DLines");
            }

            if (gridObject == null)
            {
                DestroyIfPresent(gridMesh);
                gridMesh = BuildGridMesh();
                gridObject = BuildLineObject("SheetAssembly3DGrid", gridMesh);
            }

            if (referenceObject == null)
            {
                DestroyIfPresent(referenceMesh);
                referenceMesh = BuildReferenceMesh();
                referenceObject = BuildLineObject("SheetAssembly3DReference", referenceMesh);
            }
        }

        public void PlaceReferenceBeside(Bounds assemblyBounds)
        {
            EnsureBuilt();
            referenceObject.transform.position = new Vector3(assemblyBounds.max.x + 0.5f, 0f, assemblyBounds.center.z);
        }

        public void Dispose()
        {
            DestroyIfPresent(gridObject);
            gridObject = null;
            DestroyIfPresent(referenceObject);
            referenceObject = null;
            DestroyIfPresent(gridMesh);
            gridMesh = null;
            DestroyIfPresent(referenceMesh);
            referenceMesh = null;
            DestroyIfPresent(lineMaterial);
            lineMaterial = null;
        }

        private GameObject BuildLineObject(string objectName, Mesh mesh)
        {
            GameObject lineObject = new GameObject(objectName);
            lineObject.hideFlags = HideFlags.HideAndDontSave;

            MeshFilter meshFilter = lineObject.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = mesh;

            MeshRenderer meshRenderer = lineObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = lineMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            return lineObject;
        }

        private static Mesh BuildGridMesh()
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Color> colors = new List<Color>();
            List<int> indices = new List<int>();

            float extent = GridHalfLineCount;
            for (int lineIndex = -GridHalfLineCount; lineIndex <= GridHalfLineCount; lineIndex++)
            {
                float offset = lineIndex;
                bool isCentreLine = lineIndex == 0;
                AddLine(vertices, colors, indices,
                    new Vector3(offset, 0f, -extent), new Vector3(offset, 0f, extent),
                    isCentreLine ? DepthAxisColor : FloorLineColor);
                AddLine(vertices, colors, indices,
                    new Vector3(-extent, 0f, offset), new Vector3(extent, 0f, offset),
                    isCentreLine ? HorizontalAxisColor : FloorLineColor);
            }

            int fineHalfLineCount = Mathf.RoundToInt(FineHalfExtent / FineCellSize);
            for (int fineIndex = -fineHalfLineCount; fineIndex <= fineHalfLineCount; fineIndex++)
            {
                float fineOffset = fineIndex * FineCellSize;
                if (Mathf.Approximately(fineOffset, Mathf.Round(fineOffset)))
                {
                    continue;
                }
                AddLine(vertices, colors, indices,
                    new Vector3(fineOffset, 0f, -FineHalfExtent), new Vector3(fineOffset, 0f, FineHalfExtent),
                    FineLineColor);
                AddLine(vertices, colors, indices,
                    new Vector3(-FineHalfExtent, 0f, fineOffset), new Vector3(FineHalfExtent, 0f, fineOffset),
                    FineLineColor);
            }

            return BuildLineMesh("SheetAssembly3DGridMesh", vertices, colors, indices);
        }

        // Spans local x 0..1, y 0..1, z -0.5..0.5 so it stands on the floor with its left face at its origin.
        private static Mesh BuildReferenceMesh()
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Color> colors = new List<Color>();
            List<int> indices = new List<int>();

            Vector3[] corners = new Vector3[8];
            for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
            {
                corners[cornerIndex] = new Vector3(
                    (cornerIndex & 1) == 0 ? 0f : 1f,
                    (cornerIndex & 2) == 0 ? 0f : 1f,
                    (cornerIndex & 4) == 0 ? -0.5f : 0.5f);
            }

            for (int firstCorner = 0; firstCorner < 8; firstCorner++)
            {
                for (int bit = 1; bit <= 4; bit *= 2)
                {
                    int secondCorner = firstCorner | bit;
                    if (secondCorner == firstCorner)
                    {
                        continue;
                    }
                    AddLine(vertices, colors, indices, corners[firstCorner], corners[secondCorner], ReferenceColor);
                }
            }

            return BuildLineMesh("SheetAssembly3DReferenceMesh", vertices, colors, indices);
        }

        private static void AddLine(
            List<Vector3> vertices, List<Color> colors, List<int> indices,
            Vector3 start, Vector3 end, Color lineColor)
        {
            indices.Add(vertices.Count);
            vertices.Add(start);
            colors.Add(lineColor);

            indices.Add(vertices.Count);
            vertices.Add(end);
            colors.Add(lineColor);
        }

        private static Mesh BuildLineMesh(
            string meshName, List<Vector3> vertices, List<Color> colors, List<int> indices)
        {
            Mesh mesh = new Mesh();
            mesh.name = meshName;
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetIndices(indices, MeshTopology.Lines, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void DestroyIfPresent(UnityEngine.Object target)
        {
            if (target != null)
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
