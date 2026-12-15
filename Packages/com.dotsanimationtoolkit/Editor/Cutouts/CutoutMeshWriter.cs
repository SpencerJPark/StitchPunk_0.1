// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public static class CutoutMeshWriter
    {
        public const string MeshFolderPrefsKey = "DotsAnimationToolkit.Cutouts.MeshFolder";
        private const string FallbackFolder = "Assets";

        public static string RecallMeshFolder()
        {
            string storedFolder = EditorPrefs.GetString(MeshFolderPrefsKey, string.Empty);
            return !string.IsNullOrEmpty(storedFolder) && AssetDatabase.IsValidFolder(storedFolder)
                ? storedFolder
                : FallbackFolder;
        }

        public static void RememberMeshFolder(string projectRelativeFolder)
        {
            EditorPrefs.SetString(MeshFolderPrefsKey, projectRelativeFolder);
        }

        public static string DefaultMeshPathFor(UnityEngine.Object flipbookOrArray)
        {
            string sourceName = flipbookOrArray != null ? flipbookOrArray.name : "Cutout";
            char[] invalidFileNameCharacters = Path.GetInvalidFileNameChars();
            for (int characterIndex = 0; characterIndex < invalidFileNameCharacters.Length; characterIndex++)
            {
                sourceName = sourceName.Replace(invalidFileNameCharacters[characterIndex].ToString(), string.Empty);
            }

            if (string.IsNullOrWhiteSpace(sourceName))
            {
                sourceName = "Cutout";
            }

            return RecallMeshFolder() + "/" + sourceName + ".asset";
        }

        public static bool TrySave(
            CutoutAsset workingCopy, CutoutAsset existingCutout, out CutoutAsset savedCutout, out string failureReason)
        {
            savedCutout = null;
            if (workingCopy == null)
            {
                failureReason = "Nothing is loaded.";
                return false;
            }

            string outputPath = workingCopy.outputPath;
            if (string.IsNullOrEmpty(outputPath)
                || !outputPath.StartsWith("Assets/", System.StringComparison.Ordinal)
                || !outputPath.EndsWith(".asset", System.StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "The output path must be a project path ending in .asset.";
                return false;
            }

            if (!workingCopy.HasSource)
            {
                failureReason = "Pick a flipbook or an image first.";
                return false;
            }

            if (workingCopy.outputMesh != null)
            {
                string previousMeshPath = AssetDatabase.GetAssetPath(workingCopy.outputMesh);
                if (!string.IsNullOrEmpty(previousMeshPath) && previousMeshPath != outputPath)
                {
                    if (AssetDatabase.LoadMainAssetAtPath(outputPath) != null)
                    {
                        failureReason = "Another asset already uses that name.";
                        return false;
                    }

                    EnsureFolderExists(Path.GetDirectoryName(outputPath).Replace('\\', '/'));
                    string moveError = AssetDatabase.MoveAsset(previousMeshPath, outputPath);
                    if (!string.IsNullOrEmpty(moveError))
                    {
                        failureReason = moveError;
                        return false;
                    }
                }
            }

            Mesh existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(outputPath);
            Mesh targetMesh = existingMesh != null ? existingMesh : new Mesh();
            Texture sourceTexture = workingCopy.ResolveSourceTexture();
            bool built = CutoutMeshBuilder.TryBuild(
                workingCopy.outlinePixels, workingCopy.innerEdges, workingCopy.ResolveSourceRectPixels(),
                new Vector2Int(sourceTexture.width, sourceTexture.height), workingCopy.originPixels, workingCopy.rotationDegrees,
                workingCopy.pixelsPerUnit, workingCopy.facing, workingCopy.normalMode, workingCopy.roundness, targetMesh);
            failureReason = string.Empty;
            if (!built)
            {
                // The sheet overload drops the reason, so re-run the plain overload on a scratch mesh to report why.
                Mesh scratchMesh = new Mesh();
                CutoutMeshBuilder.TryBuild(
                    workingCopy.outlinePixels, workingCopy.FrameSize, workingCopy.originPixels, workingCopy.pixelsPerUnit,
                    workingCopy.facing, workingCopy.normalMode, workingCopy.roundness, workingCopy.innerEdges,
                    scratchMesh, out failureReason);
                UnityEngine.Object.DestroyImmediate(scratchMesh);
                if (string.IsNullOrEmpty(failureReason))
                {
                    failureReason = "The mesh could not be built.";
                }

                if (existingMesh == null)
                {
                    UnityEngine.Object.DestroyImmediate(targetMesh);
                }

                return false;
            }

            string meshFolder = Path.GetDirectoryName(outputPath).Replace('\\', '/');
            string meshFileName = Path.GetFileNameWithoutExtension(outputPath);
            if (existingMesh == null)
            {
                targetMesh.name = meshFileName;
                EnsureFolderExists(meshFolder);
                AssetDatabase.CreateAsset(targetMesh, outputPath);
            }
            else
            {
                // Same asset, same GUID: every MeshFilter using it updates.
                EditorUtility.SetDirty(existingMesh);
            }

            workingCopy.outputMesh = targetMesh;
            CutoutSkinBuilder.ApplySkin(workingCopy, targetMesh);
            EditorUtility.SetDirty(targetMesh);
            AssetDatabase.SaveAssetIfDirty(targetMesh);
            CutoutSkinBuilder.WriteBendablePrefab(workingCopy, targetMesh, outputPath);

            if (existingCutout == null)
            {
                CutoutAsset createdCutout = UnityEngine.Object.Instantiate(workingCopy);
                createdCutout.hideFlags = HideFlags.None;
                string cutoutPath = AssetDatabase.GenerateUniqueAssetPath(meshFolder + "/" + meshFileName + "_Cutout.asset");
                createdCutout.name = Path.GetFileNameWithoutExtension(cutoutPath);
                AssetDatabase.CreateAsset(createdCutout, cutoutPath);
                savedCutout = createdCutout;
            }
            else
            {
                workingCopy.name = existingCutout.name;
                EditorUtility.CopySerialized(workingCopy, existingCutout);
                EditorUtility.SetDirty(existingCutout);
                savedCutout = existingCutout;
            }

            AssetDatabase.SaveAssetIfDirty(savedCutout);
            RenameCutoutAssetToMatchMesh(savedCutout, meshFileName);
            failureReason = string.Empty;
            return true;
        }

        public static string DefaultCutMeshPathFor(CutoutAsset owner, CutoutCut cut)
        {
            string ownerOutputPath = owner.outputPath;
            bool hasProjectPath = !string.IsNullOrEmpty(ownerOutputPath)
                && ownerOutputPath.StartsWith("Assets/", System.StringComparison.Ordinal);
            string folder = hasProjectPath
                ? Path.GetDirectoryName(ownerOutputPath).Replace('\\', '/')
                : RecallMeshFolder();

            string baseName = string.IsNullOrEmpty(ownerOutputPath) ? string.Empty : Path.GetFileNameWithoutExtension(ownerOutputPath);
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = owner.flipbook != null && !string.IsNullOrWhiteSpace(owner.flipbook.name) ? owner.flipbook.name : "Cutout";
            }

            return folder + "/" + baseName + "_" + SanitizedForFileName(cut.sliceName) + "_" + SanitizedForFileName(cut.name) + ".asset";
        }

        public static bool TrySaveCutMesh(CutoutAsset owner, CutoutCut cut, out string failureReason)
        {
            if (owner == null || cut == null)
            {
                failureReason = "Nothing is loaded.";
                return false;
            }

            if (!owner.HasSource)
            {
                failureReason = "Pick a flipbook or an image first.";
                return false;
            }

            List<IReadOnlyList<Vector2>> shapeOutlines = new List<IReadOnlyList<Vector2>>();
            List<IReadOnlyList<Vector2Int>> shapeInnerEdges = new List<IReadOnlyList<Vector2Int>>();
            for (int shapeIndex = 0; shapeIndex < cut.ShapeCount; shapeIndex++)
            {
                List<Vector2> shapeOutline = cut.OutlineOfShape(shapeIndex);
                string shapeLabel = cut.ShapeCount > 1 ? "Shape " + shapeIndex + ": " : string.Empty;
                if (shapeOutline == null || shapeOutline.Count < 3)
                {
                    failureReason = shapeLabel + "The outline needs at least three points.";
                    return false;
                }

                if (PolygonTriangulator.IsSelfIntersecting(shapeOutline))
                {
                    failureReason = shapeLabel + "The outline crosses itself.";
                    return false;
                }

                shapeOutlines.Add(shapeOutline);
                shapeInnerEdges.Add(cut.InnerEdgesOfShape(shapeIndex));
            }

            string desiredPath = DefaultCutMeshPathFor(owner, cut);
            if (cut.outputMesh != null)
            {
                string previousMeshPath = AssetDatabase.GetAssetPath(cut.outputMesh);
                if (!string.IsNullOrEmpty(previousMeshPath) && previousMeshPath != desiredPath)
                {
                    if (AssetDatabase.LoadMainAssetAtPath(desiredPath) != null)
                    {
                        failureReason = "Another asset already uses that name.";
                        return false;
                    }

                    EnsureFolderExists(Path.GetDirectoryName(desiredPath).Replace('\\', '/'));
                    string moveError = AssetDatabase.MoveAsset(previousMeshPath, desiredPath);
                    if (!string.IsNullOrEmpty(moveError))
                    {
                        failureReason = moveError;
                        return false;
                    }
                }
            }

            Mesh existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(desiredPath);
            Mesh targetMesh = existingMesh != null ? existingMesh : new Mesh();
            bool built = CutoutMeshBuilder.TryBuildShapes(
                shapeOutlines, shapeInnerEdges, owner.FrameSize, cut.pivotPixels, owner.pixelsPerUnit, owner.facing,
                owner.normalMode, owner.roundness, targetMesh, out failureReason);
            if (!built)
            {
                if (string.IsNullOrEmpty(failureReason))
                {
                    failureReason = "The mesh could not be built.";
                }

                if (existingMesh == null)
                {
                    UnityEngine.Object.DestroyImmediate(targetMesh);
                }

                return false;
            }

            if (existingMesh == null)
            {
                targetMesh.name = Path.GetFileNameWithoutExtension(desiredPath);
                EnsureFolderExists(Path.GetDirectoryName(desiredPath).Replace('\\', '/'));
                AssetDatabase.CreateAsset(targetMesh, desiredPath);
            }
            else
            {
                // Same asset, same GUID: every MeshFilter using it updates.
                EditorUtility.SetDirty(existingMesh);
            }

            AssetDatabase.SaveAssetIfDirty(targetMesh);
            cut.outputMesh = targetMesh;
            cut.outputPath = desiredPath;
            failureReason = string.Empty;
            return true;
        }

        private static string SanitizedForFileName(string text)
        {
            string sanitized = text ?? string.Empty;
            char[] invalidFileNameCharacters = Path.GetInvalidFileNameChars();
            for (int characterIndex = 0; characterIndex < invalidFileNameCharacters.Length; characterIndex++)
            {
                sanitized = sanitized.Replace(invalidFileNameCharacters[characterIndex], '_');
            }

            return sanitized.Replace('/', '_');
        }

        private static void RenameCutoutAssetToMatchMesh(CutoutAsset savedCutout, string meshFileName)
        {
            string cutoutPath = AssetDatabase.GetAssetPath(savedCutout);
            string wantedName = meshFileName + "_Cutout";
            if (string.IsNullOrEmpty(cutoutPath) || savedCutout.name == wantedName)
            {
                return;
            }

            string renameError = AssetDatabase.RenameAsset(cutoutPath, wantedName);
            if (!string.IsNullOrEmpty(renameError))
            {
                Debug.LogWarning("Cutout asset was not renamed: " + renameError);
            }
        }

        private static void EnsureFolderExists(string projectRelativeFolder)
        {
            if (AssetDatabase.IsValidFolder(projectRelativeFolder))
            {
                return;
            }

            string parentFolder = Path.GetDirectoryName(projectRelativeFolder).Replace('\\', '/');
            if (!string.IsNullOrEmpty(parentFolder))
            {
                EnsureFolderExists(parentFolder);
            }

            AssetDatabase.CreateFolder(parentFolder, Path.GetFileName(projectRelativeFolder));
        }
    }
}
