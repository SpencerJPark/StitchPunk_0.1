// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Graphics;
using Unity.Rendering;
using UnityEngine;

namespace DotsAnimationToolkit
{
    /// <summary>Shape set objects that share one draw per pass: one mesh, one material, the same filter settings and the same per-instance data.</summary>
    public sealed class ShapeSetDrawFamily
    {
        public Mesh templateMesh;
        public Material material;
        public int instanceCount;

        /// <summary>Instances on each row of the shape table; the index is the shape index.</summary>
        public readonly List<int> instanceCountByShape = new List<int>();

        internal int filterSettingsIndex;
        internal ulong instanceDataHash;
    }

    /// <summary>Counts shape set draws from the entities themselves, for tools and debug overlays. Reads only; not for every frame.</summary>
    public static class ShapeSetDrawApi
    {
        private static readonly Dictionary<TypeIndex, bool> isInstancedPropertyByType = new Dictionary<TypeIndex, bool>();

        /// <summary>The query <see cref="CollectFamilies"/> reads. The caller disposes it.</summary>
        public static EntityQuery CreateQuery(EntityManager entityManager)
        {
            return entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<ShapeIndexProperty>(),
                ComponentType.ReadOnly<MaterialMeshInfo>(),
                ComponentType.ReadOnly<RenderMeshArray>(),
                ComponentType.ReadOnly<RenderFilterSettings>());
        }

        /// <summary>Fills <paramref name="families"/> with every family in the world, seen by a camera or not.</summary>
        public static void CollectFamilies(EntityManager entityManager, EntityQuery shapeQuery, List<ShapeSetDrawFamily> families)
        {
            families.Clear();
            entityManager.CompleteDependencyBeforeRO<ShapeIndexProperty>();
            entityManager.CompleteDependencyBeforeRO<MaterialMeshInfo>();
            ComponentTypeHandle<ShapeIndexProperty> shapeIndexHandle = entityManager.GetComponentTypeHandle<ShapeIndexProperty>(true);
            ComponentTypeHandle<MaterialMeshInfo> materialMeshHandle = entityManager.GetComponentTypeHandle<MaterialMeshInfo>(true);
            SharedComponentTypeHandle<RenderMeshArray> meshArrayHandle = entityManager.GetSharedComponentTypeHandle<RenderMeshArray>();
            SharedComponentTypeHandle<RenderFilterSettings> filterHandle = entityManager.GetSharedComponentTypeHandle<RenderFilterSettings>();

            NativeArray<ArchetypeChunk> chunks = shapeQuery.ToArchetypeChunkArray(Allocator.Temp);
            for (int chunkIndex = 0; chunkIndex < chunks.Length; chunkIndex++)
            {
                ArchetypeChunk chunk = chunks[chunkIndex];
                RenderMeshArray meshArray = chunk.GetSharedComponentManaged(meshArrayHandle, entityManager);
                int filterSettingsIndex = chunk.GetSharedComponentIndex(filterHandle);
                ulong instanceDataHash = HashInstancedProperties(chunk);
                NativeArray<ShapeIndexProperty> shapeIndices = chunk.GetNativeArray(ref shapeIndexHandle);
                NativeArray<MaterialMeshInfo> materialMeshes = chunk.GetNativeArray(ref materialMeshHandle);
                for (int entityIndex = 0; entityIndex < chunk.Count; entityIndex++)
                {
                    if (!chunk.IsComponentEnabled(ref materialMeshHandle, entityIndex))
                    {
                        continue;
                    }

                    Mesh mesh = meshArray.GetMesh(materialMeshes[entityIndex]);
                    Material material = meshArray.GetMaterial(materialMeshes[entityIndex]);
                    ShapeSetDrawFamily family = FindOrAddFamily(families, mesh, material, filterSettingsIndex, instanceDataHash);
                    family.instanceCount++;
                    int shapeIndex = Mathf.Max(0, Mathf.RoundToInt(shapeIndices[entityIndex].Value));
                    while (family.instanceCountByShape.Count <= shapeIndex)
                    {
                        family.instanceCountByShape.Add(0);
                    }

                    family.instanceCountByShape[shapeIndex]++;
                }
            }

            chunks.Dispose();
        }

        private static ShapeSetDrawFamily FindOrAddFamily(List<ShapeSetDrawFamily> families, Mesh mesh, Material material,
            int filterSettingsIndex, ulong instanceDataHash)
        {
            for (int familyIndex = 0; familyIndex < families.Count; familyIndex++)
            {
                ShapeSetDrawFamily candidate = families[familyIndex];
                if (candidate.templateMesh == mesh && candidate.material == material
                    && candidate.filterSettingsIndex == filterSettingsIndex && candidate.instanceDataHash == instanceDataHash)
                {
                    return candidate;
                }
            }

            ShapeSetDrawFamily addedFamily = new ShapeSetDrawFamily
            {
                templateMesh = mesh,
                material = material,
                filterSettingsIndex = filterSettingsIndex,
                instanceDataHash = instanceDataHash,
            };
            families.Add(addedFamily);
            return addedFamily;
        }

        // Entities Graphics batches by the instanced properties an archetype has. Any other component makes another chunk, not another draw.
        private static ulong HashInstancedProperties(ArchetypeChunk chunk)
        {
            NativeArray<ComponentType> componentTypes = chunk.Archetype.GetComponentTypes(Allocator.Temp);
            ulong combinedHash = 0UL;
            for (int typePosition = 0; typePosition < componentTypes.Length; typePosition++)
            {
                TypeIndex typeIndex = componentTypes[typePosition].TypeIndex;
                if (!isInstancedPropertyByType.TryGetValue(typeIndex, out bool isInstancedProperty))
                {
                    Type managedType = TypeManager.GetType(typeIndex);
                    isInstancedProperty = managedType != null && managedType.GetCustomAttribute<MaterialPropertyAttribute>() != null;
                    isInstancedPropertyByType[typeIndex] = isInstancedProperty;
                }

                if (isInstancedProperty)
                {
                    // A sum, because an archetype's type order is not fixed between archetypes.
                    combinedHash += TypeManager.GetTypeInfo(typeIndex).StableTypeHash;
                }
            }

            componentTypes.Dispose();
            return combinedHash;
        }
    }
}
