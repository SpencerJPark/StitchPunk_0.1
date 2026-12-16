// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public static class SheetAssemblyCutPartEditing
    {
        private const string UnionOutlineLabel = "Union outline (no cut)";

        public static FlipbookAsset ResolveFlipbookForCutout(CutoutAsset cutout)
        {
            if (cutout == null)
            {
                return null;
            }

            FlipbookAsset directFlipbook = cutout.flipbook as FlipbookAsset;
            if (directFlipbook != null)
            {
                return directFlipbook;
            }

            Texture2DArray cutoutArray = cutout.ResolveArray();
            if (cutoutArray == null)
            {
                return null;
            }

            string[] guids = AssetDatabase.FindAssets("t:FlipbookAsset");
            for (int guidIndex = 0; guidIndex < guids.Length; guidIndex++)
            {
                FlipbookAsset candidate = AssetDatabase.LoadAssetAtPath<FlipbookAsset>(AssetDatabase.GUIDToAssetPath(guids[guidIndex]));
                if (candidate != null && candidate.texture == cutoutArray)
                {
                    return candidate;
                }
            }

            return null;
        }

        // A cut anchors at its own pivot, a whole slice at its centre. Every view's pose moves by the difference, so the art
        // stays where it was and only the point it turns about changes.
        public static void SetPartShapeInPlace(SheetAssemblyAsset assembly, int partIndex, CutoutAsset cutout, string cutAddress)
        {
            SheetAssemblyPart part = assembly.parts[partIndex];
            bool knowsOldAnchor = TryGetAnchorInUnitSlice(part, out Vector2 oldAnchor);
            part.cutout = cutout;
            part.cutAddress = cutAddress;
            if (!knowsOldAnchor || !TryGetAnchorInUnitSlice(part, out Vector2 newAnchor) || oldAnchor == newAnchor)
            {
                return;
            }

            Vector3 anchorMoveInPieceSpace = newAnchor - oldAnchor;
            for (int viewIndex = 0; viewIndex < assembly.views.Count; viewIndex++)
            {
                List<SheetAssemblyPose> poses = assembly.views[viewIndex].poses;
                if (partIndex >= poses.Count)
                {
                    continue;
                }

                SheetAssemblyPose pose = poses[partIndex];
                Vector3 anchorMove = pose.PieceToAssemblyMatrix(false).MultiplyVector(anchorMoveInPieceSpace);
                pose.centre += new Vector2(anchorMove.x, anchorMove.y);
                pose.forward -= anchorMove.z;
            }
        }

        private static bool TryGetAnchorInUnitSlice(SheetAssemblyPart part, out Vector2 anchor)
        {
            anchor = new Vector2(0.5f, 0.5f);
            if (!part.UsesCut)
            {
                return true;
            }

            if (!CutoutCutLookupApi.TryResolve(part.cutout, part.cutAddress, out CutoutCutResolution resolution, out string _)
                || resolution.frameSize.x <= 0 || resolution.frameSize.y <= 0)
            {
                return false;
            }

            anchor = new Vector2(resolution.pivotPixels.x / resolution.frameSize.x, resolution.pivotPixels.y / resolution.frameSize.y);
            return true;
        }

        public static void AddCutItems(GenericMenu menu, string rootPath, Action<CutoutAsset, string> onPicked)
        {
            string[] guids = AssetDatabase.FindAssets("t:CutoutAsset");
            List<CutoutAsset> cutouts = new List<CutoutAsset>();
            for (int guidIndex = 0; guidIndex < guids.Length; guidIndex++)
            {
                CutoutAsset cutout = AssetDatabase.LoadAssetAtPath<CutoutAsset>(AssetDatabase.GUIDToAssetPath(guids[guidIndex]));
                if (cutout != null && cutout.IsCutsMode)
                {
                    cutouts.Add(cutout);
                }
            }

            cutouts.Sort((CutoutAsset left, CutoutAsset right) => string.Compare(left.name, right.name, StringComparison.OrdinalIgnoreCase));
            int itemCount = 0;
            for (int cutoutIndex = 0; cutoutIndex < cutouts.Count; cutoutIndex++)
            {
                CutoutAsset chosenCutout = cutouts[cutoutIndex];
                List<string> addresses = CutoutCutLookupApi.ListAddresses(chosenCutout);
                for (int addressIndex = 0; addressIndex < addresses.Count; addressIndex++)
                {
                    string chosenAddress = addresses[addressIndex];
                    menu.AddItem(new GUIContent(rootPath + "/" + chosenCutout.name + "/" + chosenAddress), false, () => onPicked(chosenCutout, chosenAddress));
                    itemCount++;
                }
            }

            if (itemCount == 0)
            {
                menu.AddDisabledItem(new GUIContent(rootPath + "/No cutouts in Cuts mode"));
            }
        }

        public static void AddCutChoiceItems(GenericMenu menu, CutoutAsset cutout, string currentAddress, Action<string> onPicked)
        {
            bool unionCurrent = string.IsNullOrEmpty(currentAddress);
            menu.AddItem(new GUIContent(UnionOutlineLabel), unionCurrent, () => onPicked(string.Empty));
            menu.AddSeparator(string.Empty);
            List<string> addresses = CutoutCutLookupApi.ListAddresses(cutout);
            for (int addressIndex = 0; addressIndex < addresses.Count; addressIndex++)
            {
                string chosenAddress = addresses[addressIndex];
                menu.AddItem(new GUIContent(chosenAddress), chosenAddress == currentAddress, () => onPicked(chosenAddress));
            }
        }
    }
}
