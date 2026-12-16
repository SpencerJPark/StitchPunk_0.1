using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using UnityEngine;

// Main-thread only, no Burst (reflection, Marshal). Components are stored as raw struct bytes in Base64,
// so a struct layout change invalidates old saves (ApplyEntity skips on size mismatch).
public static class SaveSerialization
{
    private static readonly MethodInfo GetComponentDataOpen = ResolveEntityManagerMethod("GetComponentData", 1);
    private static readonly MethodInfo SetComponentDataOpen = ResolveEntityManagerMethod("SetComponentData", 2);
    private static readonly MethodInfo SizeOfOpen = typeof(UnsafeUtility).GetMethods()
        .First(method => method.Name == "SizeOf" && method.IsGenericMethodDefinition && method.GetParameters().Length == 0);

    private static readonly Dictionary<Type, MethodInfo> getByType = new Dictionary<Type, MethodInfo>();
    private static readonly Dictionary<Type, MethodInfo> setByType = new Dictionary<Type, MethodInfo>();
    private static readonly Dictionary<Type, int> sizeByType = new Dictionary<Type, int>();

    public static EntityRecord WriteEntity(EntityManager entityManager, Entity entity, string role)
    {
        List<ComponentRecord> records = new List<ComponentRecord>();
        HashSet<Type> recordedTypes = new HashSet<Type>();

        AppendSaveableComponentRecords(entityManager, entity, records, recordedTypes);

        // Design data lives on the linked design entity; the record stays per-root so old saves still load.
        if (TryGetDesignEntity(entityManager, entity, out Entity designEntity))
            AppendSaveableComponentRecords(entityManager, designEntity, records, recordedTypes);

        return new EntityRecord
        {
            role       = role,
            components = records.ToArray(),
        };
    }

    private static void AppendSaveableComponentRecords(
        EntityManager entityManager, Entity source, List<ComponentRecord> records, HashSet<Type> recordedTypes)
    {
        foreach (PersistRegistry.SaveableType saveable in PersistRegistry.SaveableTypes)
        {
            if (!entityManager.HasComponent(source, saveable.componentType))
                continue;
            if (!recordedTypes.Add(saveable.managedType))
                continue;

            // Entities throws on reading or writing the value of a tag such as Minion; only its enabled bit means anything.
            int size = SizeOf(saveable.managedType);
            byte[] bytes = saveable.componentType.IsZeroSized
                ? new byte[size]
                : StructToBytes(ClosedGet(saveable.managedType).Invoke(entityManager, new object[] { source }), size);

            bool enabled = !saveable.isEnableable
                || entityManager.IsComponentEnabled(source, saveable.componentType);

            records.Add(new ComponentRecord
            {
                type    = saveable.managedType.AssemblyQualifiedName,
                enabled = enabled,
                data    = Convert.ToBase64String(bytes),
            });
        }
    }

    private static bool TryGetDesignEntity(EntityManager entityManager, Entity root, out Entity designEntity)
    {
        designEntity = Entity.Null;
        if (!entityManager.Exists(root) || !entityManager.HasComponent<UnitDesignRef>(root))
            return false;

        designEntity = entityManager.GetComponentData<UnitDesignRef>(root).designEntity;
        return entityManager.Exists(designEntity);
    }

    // Records with an unresolvable type or a component the entity lacks are skipped, so old saves still load.
    // A component the root lacks but its linked design entity has is applied to the design entity.
    public static void ApplyEntity(EntityManager entityManager, Entity entity, EntityRecord record)
    {
        if (record?.components == null)
            return;

        bool hasDesignEntity = TryGetDesignEntity(entityManager, entity, out Entity designEntity);

        foreach (ComponentRecord component in record.components)
        {
            if (!PersistRegistry.TryResolveType(component.type, out Type type))
            {
                Debug.LogWarning($"[SaveSerialization] Unknown component type '{component.type}' — skipping.");
                continue;
            }

            ComponentType componentType = ComponentType.ReadWrite(type);
            Entity target = entity;
            if (!entityManager.HasComponent(entity, componentType))
            {
                if (hasDesignEntity && entityManager.HasComponent(designEntity, componentType))
                    target = designEntity;
                else
                    continue; // entity archetype no longer carries this component
            }

            byte[] bytes = Convert.FromBase64String(component.data);
            int size = SizeOf(type);
            if (bytes.Length < size && typeof(IPersistMayGrow).IsAssignableFrom(type)) Array.Resize(ref bytes, size);
            if (bytes.Length != size)
            {
                Debug.LogWarning(
                    $"[SaveSerialization] Size mismatch for '{type.FullName}' (saved {bytes.Length}, now {size}) — skipping. Struct layout changed since save.");
                continue;
            }

            if (!componentType.IsZeroSized)
                ClosedSet(type).Invoke(entityManager, new object[] { target, BytesToStruct(type, bytes) });

            if (typeof(IEnableableComponent).IsAssignableFrom(type))
                entityManager.SetComponentEnabled(target, componentType, component.enabled);
        }
    }

    // Used at minion-instantiate time to read LocalTransform before the deferred ApplyEntity runs.
    public static bool TryReadComponent<T>(EntityRecord record, out T value) where T : unmanaged
    {
        value = default;
        if (record?.components == null)
            return false;

        foreach (ComponentRecord component in record.components)
        {
            if (!PersistRegistry.TryResolveType(component.type, out Type type) || type != typeof(T))
                continue;

            byte[] bytes = Convert.FromBase64String(component.data);
            if (bytes.Length != SizeOf(type))
                return false;

            value = (T)BytesToStruct(type, bytes);
            return true;
        }
        return false;
    }

    private static byte[] StructToBytes(object boxedStruct, int size)
    {
        byte[] bytes = new byte[size];
        GCHandle handle = GCHandle.Alloc(boxedStruct, GCHandleType.Pinned);
        try
        {
            Marshal.Copy(handle.AddrOfPinnedObject(), bytes, 0, size);
        }
        finally
        {
            handle.Free();
        }
        return bytes;
    }

    private static object BytesToStruct(Type type, byte[] bytes)
    {
        object boxed = Activator.CreateInstance(type);
        GCHandle handle = GCHandle.Alloc(boxed, GCHandleType.Pinned);
        try
        {
            Marshal.Copy(bytes, 0, handle.AddrOfPinnedObject(), bytes.Length);
        }
        finally
        {
            handle.Free();
        }
        return boxed;
    }

    private static MethodInfo ClosedGet(Type type)
    {
        if (!getByType.TryGetValue(type, out MethodInfo closed))
        {
            closed = GetComponentDataOpen.MakeGenericMethod(type);
            getByType[type] = closed;
        }
        return closed;
    }

    private static MethodInfo ClosedSet(Type type)
    {
        if (!setByType.TryGetValue(type, out MethodInfo closed))
        {
            closed = SetComponentDataOpen.MakeGenericMethod(type);
            setByType[type] = closed;
        }
        return closed;
    }

    private static int SizeOf(Type type)
    {
        if (!sizeByType.TryGetValue(type, out int size))
        {
            size = (int)SizeOfOpen.MakeGenericMethod(type).Invoke(null, null);
            sizeByType[type] = size;
        }
        return size;
    }

    private static MethodInfo ResolveEntityManagerMethod(string name, int parameterCount)
    {
        return typeof(EntityManager).GetMethods()
            .First(method => method.Name == name
                && method.IsGenericMethodDefinition
                && method.GetParameters().Length == parameterCount
                && method.GetParameters()[0].ParameterType == typeof(Entity));
    }
}
