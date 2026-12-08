// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // Where a part's art is solid, so a click on the canvas grabs the drawing under the pointer and not its empty square.
    public sealed class SheetPartAlphaMaskCache : IDisposable
    {
        private const int LongestMaskSidePixels = 128;
        private const byte SolidAlphaThreshold = 24;

        private sealed class AlphaMask
        {
            public int width;
            public int height;
            public byte[] alpha;
        }

        private readonly Dictionary<Texture, AlphaMask> masksByTexture = new Dictionary<Texture, AlphaMask>();

        // unitPoint is a place in the art's square, (0,0) bottom-left. reachInUnits widens the test so thin art is still easy to hit.
        public bool IsSolidNear(Texture partTexture, Vector2 unitPoint, float reachInUnits)
        {
            if (partTexture == null)
            {
                return false;
            }

            AlphaMask mask;
            if (!masksByTexture.TryGetValue(partTexture, out mask))
            {
                mask = ReadMask(partTexture);
                masksByTexture[partTexture] = mask;
            }

            int reachX = Mathf.CeilToInt(reachInUnits * mask.width);
            int reachY = Mathf.CeilToInt(reachInUnits * mask.height);
            int centreX = Mathf.FloorToInt(unitPoint.x * mask.width);
            int centreY = Mathf.FloorToInt(unitPoint.y * mask.height);
            for (int pixelY = Mathf.Max(0, centreY - reachY); pixelY <= Mathf.Min(mask.height - 1, centreY + reachY); pixelY++)
            {
                for (int pixelX = Mathf.Max(0, centreX - reachX); pixelX <= Mathf.Min(mask.width - 1, centreX + reachX); pixelX++)
                {
                    if (mask.alpha[pixelY * mask.width + pixelX] >= SolidAlphaThreshold)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public void Clear()
        {
            masksByTexture.Clear();
        }

        public void Dispose()
        {
            Clear();
        }

        // Drawn into a render texture first: the art may be compressed or not readable from script.
        private static AlphaMask ReadMask(Texture partTexture)
        {
            float shrink = Mathf.Min(1f, LongestMaskSidePixels / (float)Mathf.Max(partTexture.width, partTexture.height));
            int width = Mathf.Max(1, Mathf.RoundToInt(partTexture.width * shrink));
            int height = Mathf.Max(1, Mathf.RoundToInt(partTexture.height * shrink));
            RenderTexture scratch = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture previousActive = RenderTexture.active;
            Graphics.Blit(partTexture, scratch);
            RenderTexture.active = scratch;
            Texture2D readback = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            readback.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            readback.Apply(false, false);
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(scratch);

            Color32[] pixels = readback.GetPixels32();
            UnityEngine.Object.DestroyImmediate(readback);
            AlphaMask mask = new AlphaMask { width = width, height = height, alpha = new byte[pixels.Length] };
            for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
            {
                mask.alpha[pixelIndex] = pixels[pixelIndex].a;
            }

            return mask;
        }
    }
}
