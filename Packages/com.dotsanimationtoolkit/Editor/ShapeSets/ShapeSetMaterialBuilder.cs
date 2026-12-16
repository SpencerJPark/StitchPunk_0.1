// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.IO;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // A set is one draw only while every instance uses one material, so the set owns it.
    public static class ShapeSetMaterialBuilder
    {
        public const string UnlitShaderPath = "Packages/com.dotsanimationtoolkit/Shaders/ToolkitShapeSetUnlit.shadergraph";

        private static readonly int MainTexArrayId = Shader.PropertyToID("_MainTexArray");
        private static readonly int ShapeTableId = Shader.PropertyToID("_ShapeTable");
        private static readonly int ShapeTableParamsId = Shader.PropertyToID("_ShapeTableParams");
        private static readonly int SliceReadModeId = Shader.PropertyToID("_SliceReadMode");

        public static Material CreateMaterialBeside(ShapeSetAsset set)
        {
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(set)).Replace('\\', '/');
            string materialPath = folder + "/" + set.name + "_Material.mat";
            Material existingMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (existingMaterial != null)
            {
                return existingMaterial;
            }

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(UnlitShaderPath);
            if (shader == null)
            {
                Debug.LogError("[DOTS Animation Toolkit] '" + UnlitShaderPath + "' did not import, so '" + set.name + "' has no material.");
                return null;
            }

            Material createdMaterial = new Material(shader);
            AssetDatabase.CreateAsset(createdMaterial, materialPath);
            return createdMaterial;
        }

        // Only what the bake decides. Tints, cutoff and the shader itself stay as the owner left them.
        public static void WriteBakedProperties(ShapeSetAsset set)
        {
            Material material = set.material;
            if (material == null)
            {
                return;
            }

            Undo.RecordObject(material, "Bake shape set");
            SetTextureIfPresent(material, MainTexArrayId, set.array);
            SetTextureIfPresent(material, ShapeTableId, set.shapeTable);
            if (material.HasProperty(ShapeTableParamsId))
            {
                material.SetVector(ShapeTableParamsId, set.TableTexelParams);
            }

            FlipbookAsset flipbook = set.array != null ? FlipbookAssetUtility.FindFlipbookForArray(set.array) : null;
            if (flipbook != null && material.HasProperty(SliceReadModeId))
            {
                material.SetFloat(SliceReadModeId, (float)flipbook.readMode);
            }

            EditorUtility.SetDirty(material);
        }

        private static void SetTextureIfPresent(Material material, int propertyId, Texture texture)
        {
            if (material.HasProperty(propertyId))
            {
                material.SetTexture(propertyId, texture);
            }
        }
    }
}
