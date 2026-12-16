using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// A SoundType with no clip plays nothing and logs nothing. Most of the game was silent that way until 2026-12-16.
public sealed class SoundLibraryContentTests
{
    // Nothing asks for these yet. Take one off the list when something does.
    private static readonly HashSet<SoundType> NotMadeYet = new HashSet<SoundType>
    {
        SoundType.None, SoundType.Pickup, SoundType.Equip, SoundType.Consume, SoundType.MachineHum, SoundType.Wind, SoundType.AmbientCrowd,
    };

    [Test]
    public void EverySoundTheGameAsksFor_HasClipsInTheLibrary()
    {
        SoundLibrarySO library = AssetDatabase.LoadAssetAtPath<SoundLibrarySO>("Assets/ScriptableObjects/Sounds/_SoundLibrary.asset");
        Assert.IsNotNull(library);

        foreach (SoundType type in Enum.GetValues(typeof(SoundType)))
        {
            if (NotMadeYet.Contains(type)) continue;
            SoundSO sound = library.GetSoundSO(type);
            Assert.IsNotNull(sound, $"{type} is not in the library");
            Assert.IsNotEmpty(sound.clipVariations, $"{type} has no clips");
            foreach (AudioClip clip in sound.clipVariations)
                Assert.IsNotNull(clip, $"{type} has a missing clip");
        }
    }

    [TestCase(1.1f)]
    [TestCase(3.6f)]
    public void ABeat_FallsAtItsRate_WhateverTheFrameRate(float beatsPerSecond)
    {
        const float seconds = 60f;
        foreach (float deltaSeconds in new[] { 1f / 30f, 1f / 144f })
        {
            int beats = 0;
            int frameCount = Mathf.RoundToInt(seconds / deltaSeconds);
            for (int frameIndex = 1; frameIndex <= frameCount; frameIndex++)
            {
                if (SoundMixRules.BeatFallsThisFrame(1000.0 + frameIndex * (double)deltaSeconds, deltaSeconds, beatsPerSecond, 7u)) beats++;
            }
            Assert.That(beats, Is.EqualTo(Mathf.RoundToInt(seconds * beatsPerSecond)).Within(2));
        }
    }
}
