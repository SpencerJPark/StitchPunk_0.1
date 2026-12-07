#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Entities.LowLevel.Unsafe;
using Unity.Rendering;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Writes what one live unit is made of (every entity, its bytes, its chunk capacity, the root's components) to
    // Logs/UnitEntityLayout.md. Play mode only: a unit's baked entities exist only in a running world.
    public static class UnitEntityLayoutDump
    {
        public const string OutputPath = "Logs/UnitEntityLayout.md";

        [MenuItem("Stitch Punk/Diagnostics/Dump Unit Entity Layout (Play mode)")]
        public static void DumpFirstUnitFromMenu()
        {
            Debug.Log(DumpFirstUnit());
        }

        public static string DumpFirstUnit()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (!EditorApplication.isPlaying || world == null || !world.IsCreated)
            {
                return "Unit entity layout: enter Play mode first.";
            }

            EntityManager entityManager = world.EntityManager;
            EntityQuery unitQuery = entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<Unit>(), ComponentType.ReadOnly<LinkedEntityGroup>());
            NativeArray<Entity> unitEntities = unitQuery.ToEntityArray(Allocator.Temp);
            if (unitEntities.Length == 0)
            {
                return "Unit entity layout: no unit with a LinkedEntityGroup in the world.";
            }

            string report = BuildReport(entityManager, unitEntities[0], unitEntities.Length);
            File.WriteAllText(OutputPath, report);
            return "Unit entity layout written to " + OutputPath;
        }

        private static string BuildReport(EntityManager entityManager, Entity rootEntity, int unitCount)
        {
            DynamicBuffer<LinkedEntityGroup> linkedGroup = entityManager.GetBuffer<LinkedEntityGroup>(rootEntity);
            List<Entity> unitEntities = new List<Entity>();
            for (int linkedIndex = 0; linkedIndex < linkedGroup.Length; linkedIndex++)
            {
                unitEntities.Add(linkedGroup[linkedIndex].Value);
            }

            Dictionary<Entity, string> entityLabels = new Dictionary<Entity, string>();
            for (int entityIndex = 0; entityIndex < unitEntities.Count; entityIndex++)
            {
                entityLabels[unitEntities[entityIndex]] =
                    "#" + entityIndex + " " + DescribeEntity(entityManager, unitEntities[entityIndex], entityIndex == 0);
            }

            StringBuilder report = new StringBuilder();
            report.AppendLine("# Unit entity layout");
            report.AppendLine();
            report.AppendLine("Units in the world: " + unitCount + ". Entities in this unit: " + unitEntities.Count + ".");
            report.AppendLine();
            report.AppendLine("| Entity | Parent | Children | Types | Bytes | Chunk capacity | Role |");
            report.AppendLine("|---|---|---|---|---|---|---|");

            int totalBytes = 0;
            int childrenInHierarchy = 0;
            int sampledParts = 0;
            int boneFollowers = 0;
            int mergeGroups = 0;
            for (int entityIndex = 0; entityIndex < unitEntities.Count; entityIndex++)
            {
                Entity entity = unitEntities[entityIndex];
                EntityArchetype archetype = entityManager.GetChunk(entity).Archetype;
                NativeArray<ComponentType> componentTypes = archetype.GetComponentTypes(Allocator.Temp);
                int entityBytes = SumBytes(componentTypes);
                totalBytes += entityBytes;

                string parentLabel = "none";
                if (entityManager.HasComponent<Parent>(entity))
                {
                    childrenInHierarchy++;
                    Entity parentEntity = entityManager.GetComponentData<Parent>(entity).Value;
                    parentLabel = entityLabels.TryGetValue(parentEntity, out string knownLabel) ? knownLabel : "outside the unit";
                }

                int childCount = entityManager.HasBuffer<Child>(entity) ? entityManager.GetBuffer<Child>(entity).Length : 0;
                List<string> roles = new List<string>();
                if (entityManager.HasComponent<MergedGroup>(entity)) { roles.Add("merge group"); mergeGroups++; }
                if (entityManager.HasComponent<TargetPose>(entity)) { roles.Add("sampled"); sampledParts++; }
                if (entityManager.HasComponent<SocketFollow>(entity)) { roles.Add("bone follower"); boneFollowers++; }
                if (entityManager.HasComponent<MaterialMeshInfo>(entity)) { roles.Add("draws"); }
                if (entityManager.HasComponent<PostTransformMatrix>(entity)) { roles.Add("post-transform matrix"); }
                if (roles.Count == 0) { roles.Add(entityIndex == 0 ? "simulation" : "transform only"); }

                report.AppendLine("| " + entityLabels[entity] + " | " + parentLabel + " | " + childCount + " | " + componentTypes.Length
                    + " | " + entityBytes + " | " + archetype.ChunkCapacity + " | " + string.Join(", ", roles) + " |");
            }

            report.AppendLine();
            report.AppendLine("| Total | Value |");
            report.AppendLine("|---|---|");
            report.AppendLine("| Bytes a unit | " + totalBytes + " |");
            report.AppendLine("| Entities in the transform hierarchy (have a Parent) | " + childrenInHierarchy + " |");
            report.AppendLine("| Merge groups | " + mergeGroups + " |");
            report.AppendLine("| Sampled parts | " + sampledParts + " |");
            report.AppendLine("| Bone followers | " + boneFollowers + " |");
            report.AppendLine();
            AppendRootComponents(report, entityManager, rootEntity);
            return report.ToString();
        }

        private static void AppendRootComponents(StringBuilder report, EntityManager entityManager, Entity rootEntity)
        {
            EntityArchetype rootArchetype = entityManager.GetChunk(rootEntity).Archetype;
            NativeArray<ComponentType> rootTypes = rootArchetype.GetComponentTypes(Allocator.Temp);
            List<KeyValuePair<int, string>> rows = new List<KeyValuePair<int, string>>();
            int dataCount = 0;
            int bufferCount = 0;
            int tagCount = 0;
            int bufferBytes = 0;
            foreach (ComponentType componentType in rootTypes)
            {
                TypeManager.TypeInfo typeInfo = TypeManager.GetTypeInfo(componentType.TypeIndex);
                string kind;
                if (componentType.IsBuffer)
                {
                    DynamicBufferLengthProbe.TryGetLength(entityManager, rootEntity, componentType, out int liveLength);
                    kind = "buffer, " + typeInfo.BufferCapacity + " inline x " + typeInfo.ElementSize + " bytes, live length " + liveLength;
                    bufferCount++;
                    bufferBytes += typeInfo.SizeInChunk;
                }
                else if (componentType.IsZeroSized)
                {
                    kind = "tag";
                    tagCount++;
                }
                else
                {
                    kind = "data";
                    dataCount++;
                }

                if (componentType.IsEnableable) { kind += ", enableable"; }
                if (componentType.IsSharedComponent) { kind += ", shared"; }
                rows.Add(new KeyValuePair<int, string>(typeInfo.SizeInChunk, "`" + componentType.GetManagedType().Name + "` | " + kind));
            }

            rows.Sort((KeyValuePair<int, string> left, KeyValuePair<int, string> right) => right.Key.CompareTo(left.Key));
            report.AppendLine("## Root components");
            report.AppendLine();
            report.AppendLine("Chunk capacity " + rootArchetype.ChunkCapacity + ". " + dataCount + " data, " + bufferCount
                + " buffers (" + bufferBytes + " bytes), " + tagCount + " tags.");
            report.AppendLine();
            report.AppendLine("| Bytes | Component | Kind |");
            report.AppendLine("|---|---|---|");
            foreach (KeyValuePair<int, string> row in rows)
            {
                report.AppendLine("| " + row.Key + " | " + row.Value + " |");
            }
        }

        internal static int SumBytes(NativeArray<ComponentType> componentTypes)
        {
            int bytes = 0;
            foreach (ComponentType componentType in componentTypes)
            {
                bytes += TypeManager.GetTypeInfo(componentType.TypeIndex).SizeInChunk;
            }
            return bytes;
        }

        // Entity names are blank for baked entities in Play mode, so a drawn entity is labelled by its material.
        private static string DescribeEntity(EntityManager entityManager, Entity entity, bool isRoot)
        {
            if (isRoot) { return "root"; }
            if (entityManager.HasComponent<MaterialMeshInfo>(entity) && entityManager.HasComponent<RenderMeshArray>(entity))
            {
                RenderMeshArray renderMeshArray = entityManager.GetSharedComponentManaged<RenderMeshArray>(entity);
                Material material = renderMeshArray.GetMaterial(entityManager.GetComponentData<MaterialMeshInfo>(entity));
                if (material != null) { return material.name; }
            }
            if (entityManager.HasComponent<VisualBillboard>(entity)) { return "Visual"; }
            if (entityManager.HasComponent<HealthBarOverlayVisual>(entity)) { return "HealthBar"; }
            return "(no mesh)";
        }
    }

    internal static class DynamicBufferLengthProbe
    {
        // Untyped buffer length: the dump walks every buffer type on the root without knowing them at compile time.
        public static bool TryGetLength(EntityManager entityManager, Entity entity, ComponentType bufferType, out int length)
        {
            length = 0;
            ArchetypeChunk chunk = entityManager.GetChunk(entity);
            DynamicComponentTypeHandle typeHandle = entityManager.GetDynamicComponentTypeHandle(ComponentType.ReadOnly(bufferType.TypeIndex));
            if (!chunk.Has(ref typeHandle)) { return false; }
            NativeArray<Entity> chunkEntities = chunk.GetNativeArray(entityManager.GetEntityTypeHandle());
            UnsafeUntypedBufferAccessor accessor = chunk.GetUntypedBufferAccessor(ref typeHandle);
            for (int indexInChunk = 0; indexInChunk < chunkEntities.Length; indexInChunk++)
            {
                if (chunkEntities[indexInChunk] == entity)
                {
                    length = accessor.GetBufferLength(indexInChunk);
                    return true;
                }
            }
            return false;
        }
    }
}
#endif
