using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public sealed class SelectionRingPoolTests
{
    private const float ShowScale = 1.5f;

    private World testWorld;
    private EntityManager entityManager;
    private Entity ringPrefab;
    private quaternion prefabRotation;
    private float3 prefabOffset;

    [SetUp]
    public void SetUp()
    {
        testWorld = new World("SelectionRingPoolTests");
        entityManager = testWorld.EntityManager;

        Entity sceneTagEntity = entityManager.CreateEntity();
        entityManager.AddComponent<GameSceneTag>(sceneTagEntity);
        testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();

        prefabOffset = new float3(0f, 0.05f, 0f);
        prefabRotation = quaternion.RotateX(math.radians(90f));
        ringPrefab = entityManager.CreateEntity();
        entityManager.AddComponent<Prefab>(ringPrefab);
        entityManager.AddComponentData(ringPrefab, LocalTransform.FromPositionRotationScale(prefabOffset, prefabRotation, 1f));
        entityManager.AddComponentData(ringPrefab, new LocalToWorld { Value = float4x4.identity });
        entityManager.AddComponentData(ringPrefab, new SelectionColor { Value = new float4(1f) });
        entityManager.AddComponentData(ringPrefab, new SelectionRing { unit = Entity.Null });
    }

    [TearDown]
    public void TearDown()
    {
        if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
        testWorld = null;
    }

    private Entity CreateSelectedUnit(float3 position)
    {
        Entity unitEntity = entityManager.CreateEntity();
        entityManager.AddComponentData(unitEntity, LocalTransform.FromPosition(position));
        entityManager.AddComponentData(unitEntity, new Selected { ringPrefab = ringPrefab, showScale = ShowScale });
        entityManager.SetComponentEnabled<Selected>(unitEntity, true);
        return unitEntity;
    }

    private void UpdateOnce()
    {
        testWorld.GetOrCreateSystem<SelectedVisualSystem>().Update(testWorld.Unmanaged);
        testWorld.GetExistingSystemManaged<EndSimulationEntityCommandBufferSystem>().Update();
        entityManager.CompleteAllTrackedJobs();
    }

    private void UpdateTwice()
    {
        UpdateOnce();
        UpdateOnce();
    }

    private NativeArray<Entity> AllRings()
    {
        EntityQuery ringQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SelectionRing>());
        NativeArray<Entity> rings = ringQuery.ToEntityArray(Allocator.Temp);
        ringQuery.Dispose();
        return rings;
    }

    private Entity RingHeldBy(Entity unitEntity)
    {
        NativeArray<Entity> rings = AllRings();
        for (int ringIndex = 0; ringIndex < rings.Length; ringIndex++)
            if (entityManager.GetComponentData<SelectionRing>(rings[ringIndex]).unit == unitEntity)
                return rings[ringIndex];
        return Entity.Null;
    }

    [Test]
    public void Select_PlacesOneRingAtUnitPlusPrefabOffset()
    {
        Entity unitEntity = CreateSelectedUnit(new float3(3f, 0f, 4f));
        UpdateTwice();

        Assert.AreEqual(1, AllRings().Length);
        Entity ringEntity = RingHeldBy(unitEntity);
        Assert.AreNotEqual(Entity.Null, ringEntity);
        LocalTransform ringTransform = entityManager.GetComponentData<LocalTransform>(ringEntity);
        Assert.AreEqual(new float3(3f, 0.05f, 4f).x, ringTransform.Position.x, 0.0001f);
        Assert.AreEqual(0.05f, ringTransform.Position.y, 0.0001f);
        Assert.AreEqual(4f, ringTransform.Position.z, 0.0001f);
        Assert.AreEqual(ShowScale, ringTransform.Scale, 0.0001f);
        Assert.AreEqual(prefabRotation.value.x, ringTransform.Rotation.value.x, 0.0001f);
        Assert.AreEqual(prefabRotation.value.w, ringTransform.Rotation.value.w, 0.0001f);
    }

    [Test]
    public void Deselect_FreesRingButKeepsEntity()
    {
        Entity unitEntity = CreateSelectedUnit(float3.zero);
        UpdateTwice();
        Entity ringEntity = RingHeldBy(unitEntity);

        entityManager.SetComponentEnabled<Selected>(unitEntity, false);
        UpdateOnce();

        Assert.IsTrue(entityManager.Exists(ringEntity));
        Assert.AreEqual(Entity.Null, entityManager.GetComponentData<SelectionRing>(ringEntity).unit);
        Assert.AreEqual(0f, entityManager.GetComponentData<LocalTransform>(ringEntity).Scale, 0.0001f);
    }

    [Test]
    public void SelectAgain_ReusesTheSameRingEntity()
    {
        Entity unitEntity = CreateSelectedUnit(float3.zero);
        UpdateTwice();
        Entity ringEntity = RingHeldBy(unitEntity);
        entityManager.SetComponentEnabled<Selected>(unitEntity, false);
        UpdateOnce();

        entityManager.SetComponentEnabled<Selected>(unitEntity, true);
        UpdateTwice();

        Assert.AreEqual(ringEntity, RingHeldBy(unitEntity));
        Assert.AreEqual(1, AllRings().Length);
    }

    [Test]
    public void TwoSelectedUnits_HoldDifferentRings()
    {
        Entity firstUnit = CreateSelectedUnit(float3.zero);
        Entity secondUnit = CreateSelectedUnit(new float3(5f, 0f, 0f));
        UpdateTwice();

        Entity firstRing = RingHeldBy(firstUnit);
        Entity secondRing = RingHeldBy(secondUnit);
        Assert.AreNotEqual(Entity.Null, firstRing);
        Assert.AreNotEqual(Entity.Null, secondRing);
        Assert.AreNotEqual(firstRing, secondRing);
    }

    [Test]
    public void DestroyedUnit_FreesItsRing()
    {
        Entity unitEntity = CreateSelectedUnit(float3.zero);
        UpdateTwice();
        Entity ringEntity = RingHeldBy(unitEntity);

        entityManager.DestroyEntity(unitEntity);
        UpdateOnce();

        Assert.IsTrue(entityManager.Exists(ringEntity));
        Assert.AreEqual(Entity.Null, entityManager.GetComponentData<SelectionRing>(ringEntity).unit);
    }

    [Test]
    public void ReplacedUnitEntity_GetsTheOldRingBack()
    {
        Entity oldUnit = CreateSelectedUnit(float3.zero);
        UpdateTwice();
        Entity ringEntity = RingHeldBy(oldUnit);

        entityManager.DestroyEntity(oldUnit);
        Entity newUnit = CreateSelectedUnit(new float3(1f, 0f, 1f));
        UpdateTwice();

        Assert.AreEqual(ringEntity, RingHeldBy(newUnit));
        Assert.AreEqual(1, AllRings().Length);
    }
}
