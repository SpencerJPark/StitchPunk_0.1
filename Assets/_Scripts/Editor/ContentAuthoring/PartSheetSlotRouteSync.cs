using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // After a part sheet is built, every prefab object that draws it gets its clip routes rewritten from the set:
    // "this part is animated by that rig target" becomes a RigSlotTracksAuthoring entry, so nobody types a slot number.
    public static class PartSheetSlotRouteSync
    {
        private static readonly string[] PrefabSearchFolders = { "Assets/Prefabs" };

        // Returns a sentence to append to the Build message; empty when the set routes nothing and nothing changed.
        public static string ApplyRoutesToPrefabsUsing(PartSheetSet set)
        {
            if (set == null || set.material == null)
            {
                return string.Empty;
            }

            string materialPath = AssetDatabase.GetAssetPath(set.material);
            int objectsUpdated = 0;
            List<string> problems = new List<string>();

            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", PrefabSearchFolders);
            for (int guidIndex = 0; guidIndex < prefabGuids.Length; guidIndex++)
            {
                string prefabPath = AssetDatabase.GUIDToAssetPath(prefabGuids[guidIndex]);
                if (System.Array.IndexOf(AssetDatabase.GetDependencies(prefabPath, true), materialPath) < 0)
                {
                    continue;
                }

                GameObject prefabContents = PrefabUtility.LoadPrefabContents(prefabPath);
                bool prefabChanged = false;
                Renderer[] renderers = prefabContents.GetComponentsInChildren<Renderer>(true);
                for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
                {
                    Renderer partRenderer = renderers[rendererIndex];
                    if (partRenderer.sharedMaterial != set.material)
                    {
                        continue;
                    }
                    // An object that comes from a nested prefab or a variant's base is written in that prefab, not here.
                    if (PrefabUtility.IsPartOfPrefabInstance(partRenderer.gameObject))
                    {
                        continue;
                    }
                    if (WriteRoutesOn(partRenderer.gameObject, set, prefabPath, problems))
                    {
                        prefabChanged = true;
                        objectsUpdated++;
                    }
                }

                if (prefabChanged)
                {
                    PrefabUtility.SaveAsPrefabAsset(prefabContents, prefabPath);
                }
                PrefabUtility.UnloadPrefabContents(prefabContents);
            }

            string summary = objectsUpdated > 0 ? " Clip routes written on " + objectsUpdated + " prefab object(s)." : string.Empty;
            if (problems.Count > 0)
            {
                summary += " " + string.Join(" ", problems);
            }
            return summary;
        }

        private static bool WriteRoutesOn(GameObject partObject, PartSheetSet set, string prefabPath, List<string> problems)
        {
            RigAsset rig = FindRigFor(partObject);
            List<RigSlotTrackEntry> wantedEntries = new List<RigSlotTrackEntry>();
            for (int slotIndex = 0; slotIndex < set.slots.Length; slotIndex++)
            {
                PartSheetSlot slot = set.slots[slotIndex];
                if (string.IsNullOrEmpty(slot.animatedByTargetName))
                {
                    continue;
                }
                if (rig == null)
                {
                    problems.Add("'" + partObject.name + "' in " + prefabPath + " has no rig, so '" + slot.name + "' cannot be animated by '" + slot.animatedByTargetName + "'.");
                    continue;
                }
                if (!TryFindTargetStableId(rig, slot.animatedByTargetName, out uint targetStableId))
                {
                    problems.Add("Rig '" + rig.name + "' has no target named '" + slot.animatedByTargetName + "' for part '" + slot.name + "'.");
                    continue;
                }
                wantedEntries.Add(new RigSlotTrackEntry
                {
                    slotLabel = slot.name,
                    targetStableId = targetStableId,
                    slotIndex = slotIndex,
                    restFrame = slot.restFrame,
                });
            }

            RigSlotTracksAuthoring slotTracks = partObject.GetComponent<RigSlotTracksAuthoring>();
            if (wantedEntries.Count == 0)
            {
                if (slotTracks == null)
                {
                    return false;
                }
                Object.DestroyImmediate(slotTracks, true);
                return true;
            }

            if (slotTracks == null)
            {
                slotTracks = partObject.AddComponent<RigSlotTracksAuthoring>();
            }
            else if (EntriesMatch(slotTracks.slotTracks, wantedEntries))
            {
                return false;
            }
            slotTracks.slotTracks = wantedEntries;
            return true;
        }

        private static RigAsset FindRigFor(GameObject partObject)
        {
            RigTargetAuthoring rigTarget = partObject.GetComponent<RigTargetAuthoring>();
            if (rigTarget != null && rigTarget.rig != null)
            {
                return rigTarget.rig;
            }
            ActorAuthoring actor = partObject.GetComponentInParent<ActorAuthoring>(true);
            return actor != null && actor.profile != null ? actor.profile.rig : null;
        }

        private static bool TryFindTargetStableId(RigAsset rig, string targetName, out uint targetStableId)
        {
            for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
            {
                if (rig.targets[targetIndex].displayName == targetName)
                {
                    targetStableId = rig.targets[targetIndex].Id.Value;
                    return true;
                }
            }
            targetStableId = 0;
            return false;
        }

        private static bool EntriesMatch(List<RigSlotTrackEntry> existing, List<RigSlotTrackEntry> wanted)
        {
            if (existing == null || existing.Count != wanted.Count)
            {
                return false;
            }
            for (int entryIndex = 0; entryIndex < wanted.Count; entryIndex++)
            {
                if (existing[entryIndex].slotLabel != wanted[entryIndex].slotLabel
                    || existing[entryIndex].targetStableId != wanted[entryIndex].targetStableId
                    || existing[entryIndex].slotIndex != wanted[entryIndex].slotIndex
                    || existing[entryIndex].restFrame != wanted[entryIndex].restFrame)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
