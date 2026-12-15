using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

public class BuildGhostPresenter : MonoBehaviour
{
    [SerializeField] private BuildingLibrarySO buildingLibrary;
    [SerializeField] private Color validColor = new Color(0.3f, 1f, 0.4f, 0.5f);
    [SerializeField] private Color invalidColor = new Color(1f, 0.3f, 0.3f, 0.5f);

    private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");

    private readonly Dictionary<int, GameObject> ghostInstancesByDefinitionIndex = new Dictionary<int, GameObject>();
    private readonly List<Renderer> rendererScratch = new List<Renderer>();
    private EntityQuery playerQuery;
    private World queryWorld;
    private MaterialPropertyBlock propertyBlock;
    private GameObject shownGhost;
    private bool lastWasValid;
    private bool tintApplied;

    private void LateUpdate()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (buildingLibrary == null || world == null || !world.IsCreated)
        {
            HideShownGhost();
            return;
        }

        if (queryWorld != world)
        {
            queryWorld = world;
            playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
        }

        if (playerQuery.IsEmptyIgnoreFilter)
        {
            HideShownGhost();
            return;
        }

        EntityManager entityManager = world.EntityManager;
        Entity playerEntity = playerQuery.GetSingletonEntity();
        if (!entityManager.HasComponent<PlayerBuildMode>(playerEntity)
            || !entityManager.IsComponentEnabled<PlayerBuildMode>(playerEntity)
            || !entityManager.HasComponent<BuildPreview>(playerEntity))
        {
            HideShownGhost();
            return;
        }

        BuildPreview preview = entityManager.GetComponentData<BuildPreview>(playerEntity);
        GameObject ghost = preview.hasPreview ? GetOrCreateGhost(preview.definitionIndex) : null;
        if (ghost == null)
        {
            HideShownGhost();
            return;
        }

        if (shownGhost != ghost)
        {
            HideShownGhost();
            shownGhost = ghost;
            tintApplied = false;
            ghost.SetActive(true);
        }

        ghost.transform.SetPositionAndRotation(
            new Vector3(preview.ghostPosition.x, preview.ghostPosition.y, preview.ghostPosition.z),
            new Quaternion(preview.ghostRotation.value.x, preview.ghostRotation.value.y, preview.ghostRotation.value.z, preview.ghostRotation.value.w));

        if (tintApplied && lastWasValid == preview.isValid)
            return;

        if (propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();

        Color tint = preview.isValid ? validColor : invalidColor;
        propertyBlock.SetColor(BaseColorPropertyId, tint);
        propertyBlock.SetColor(ColorPropertyId, tint);
        ghost.GetComponentsInChildren(true, rendererScratch);
        for (int index = 0; index < rendererScratch.Count; index++)
        {
            rendererScratch[index].SetPropertyBlock(propertyBlock);
        }

        lastWasValid = preview.isValid;
        tintApplied = true;
    }

    private GameObject GetOrCreateGhost(int definitionIndex)
    {
        BuildingDefinitionSO[] definitions = buildingLibrary.definitions;
        if (definitions == null || definitionIndex < 0 || definitionIndex >= definitions.Length)
            return null;

        GameObject ghost;
        if (ghostInstancesByDefinitionIndex.TryGetValue(definitionIndex, out ghost))
            return ghost;

        GameObject ghostPrefab = definitions[definitionIndex] != null ? definitions[definitionIndex].ghost : null;
        if (ghostPrefab == null)
            return null;

        ghost = Instantiate(ghostPrefab);
        ghost.SetActive(false);
        // Ghosts must never block placement rays, units or physics.
        Collider[] colliders = ghost.GetComponentsInChildren<Collider>(true);
        for (int index = 0; index < colliders.Length; index++)
        {
            colliders[index].enabled = false;
        }

        ghostInstancesByDefinitionIndex[definitionIndex] = ghost;
        return ghost;
    }

    private void HideShownGhost()
    {
        if (shownGhost != null)
            shownGhost.SetActive(false);

        shownGhost = null;
        tintApplied = false;
    }

    private void OnDestroy()
    {
        foreach (KeyValuePair<int, GameObject> entry in ghostInstancesByDefinitionIndex)
        {
            if (entry.Value != null)
                Destroy(entry.Value);
        }

        ghostInstancesByDefinitionIndex.Clear();
    }
}
