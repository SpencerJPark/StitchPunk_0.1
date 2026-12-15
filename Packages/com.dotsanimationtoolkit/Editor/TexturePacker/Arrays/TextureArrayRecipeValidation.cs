// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Slice-name rules for an array recipe: names are how cuts, assemblies and shapes find a slice, so a bad one refuses the bake.</summary>
    public static class TextureArrayRecipeValidation
    {
        // Cuts are addressed as "slice/cut", so a slash would make the address ambiguous.
        public const char ReservedNameSeparator = '/';

        // Stable ids of slices whose name is empty, reserved or shared with another slice (case-insensitive).
        public static HashSet<string> FindSlicesWithInvalidNames(IReadOnlyList<TextureArraySliceRecipe> slices)
        {
            HashSet<string> invalidSliceIds = new HashSet<string>();
            Dictionary<string, List<string>> sliceIdsByName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            for (int slicePosition = 0; slicePosition < slices.Count; slicePosition++)
            {
                TextureArraySliceRecipe slice = slices[slicePosition];
                if (slice == null)
                {
                    continue;
                }

                string trimmedName = slice.name != null ? slice.name.Trim() : string.Empty;
                if (trimmedName.Length == 0 || trimmedName.IndexOf(ReservedNameSeparator) >= 0)
                {
                    invalidSliceIds.Add(slice.stableId);
                    continue;
                }

                if (!sliceIdsByName.TryGetValue(trimmedName, out List<string> sliceIdsWithName))
                {
                    sliceIdsWithName = new List<string>();
                    sliceIdsByName[trimmedName] = sliceIdsWithName;
                }

                sliceIdsWithName.Add(slice.stableId);
            }

            foreach (KeyValuePair<string, List<string>> nameEntry in sliceIdsByName)
            {
                if (nameEntry.Value.Count < 2)
                {
                    continue;
                }

                foreach (string duplicateSliceId in nameEntry.Value)
                {
                    invalidSliceIds.Add(duplicateSliceId);
                }
            }

            return invalidSliceIds;
        }

        // Every reason the recipe cannot bake, one sentence each; empty means it can.
        public static List<string> CollectBakeErrors(TextureArrayRecipeAsset recipe)
        {
            List<string> bakeErrors = new List<string>();
            if (recipe == null)
            {
                bakeErrors.Add("No array recipe is open.");
                return bakeErrors;
            }

            if (recipe.slices == null || recipe.slices.Count == 0)
            {
                bakeErrors.Add("The array has no slices. Drop images on the slice list to add some.");
                return bakeErrors;
            }

            List<string> emptyNamePositions = new List<string>();
            List<string> reservedNames = new List<string>();
            Dictionary<string, int> nameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int slicePosition = 0; slicePosition < recipe.slices.Count; slicePosition++)
            {
                TextureArraySliceRecipe slice = recipe.slices[slicePosition];
                string trimmedName = slice != null && slice.name != null ? slice.name.Trim() : string.Empty;
                if (trimmedName.Length == 0)
                {
                    emptyNamePositions.Add((slicePosition + 1).ToString());
                    continue;
                }

                if (trimmedName.IndexOf(ReservedNameSeparator) >= 0)
                {
                    reservedNames.Add(trimmedName);
                    continue;
                }

                nameCounts.TryGetValue(trimmedName, out int existingCount);
                nameCounts[trimmedName] = existingCount + 1;
            }

            if (emptyNamePositions.Count > 0)
            {
                bakeErrors.Add("Slices " + string.Join(", ", emptyNamePositions) + " have no name.");
            }

            if (reservedNames.Count > 0)
            {
                bakeErrors.Add("Slice names cannot contain '/': " + string.Join(", ", reservedNames) + ".");
            }

            List<string> duplicateNames = new List<string>();
            foreach (KeyValuePair<string, int> nameCount in nameCounts)
            {
                if (nameCount.Value > 1)
                {
                    duplicateNames.Add(nameCount.Key);
                }
            }

            if (duplicateNames.Count > 0)
            {
                bakeErrors.Add("Two or more slices share a name: " + string.Join(", ", duplicateNames) + ".");
            }

            return bakeErrors;
        }

        // "Base", "Base 2", "Base 3"…: the first that no slice already uses (case-insensitive).
        public static string MakeUniqueSliceName(string preferredName, IReadOnlyList<TextureArraySliceRecipe> slices)
        {
            string baseName = string.IsNullOrWhiteSpace(preferredName) ? "Slice" : preferredName.Trim().Replace(ReservedNameSeparator, '_');
            HashSet<string> takenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int slicePosition = 0; slicePosition < slices.Count; slicePosition++)
            {
                if (slices[slicePosition] != null && slices[slicePosition].name != null)
                {
                    takenNames.Add(slices[slicePosition].name.Trim());
                }
            }

            if (!takenNames.Contains(baseName))
            {
                return baseName;
            }

            int suffix = 2;
            while (takenNames.Contains(baseName + " " + suffix))
            {
                suffix++;
            }

            return baseName + " " + suffix;
        }
    }
}
