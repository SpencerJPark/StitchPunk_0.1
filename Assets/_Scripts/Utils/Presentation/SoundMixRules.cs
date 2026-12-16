using Unity.Mathematics;

// The arithmetic behind what is heard: how loud with distance, and when a repeated sound (a footstep, an axe stroke) falls. Burst-callable.
public static class SoundMixRules
{
    // 1 up to fullVolumeWithinMetres, then easing to 0 at silentFromMetres.
    public static float DistanceVolume(float distanceMetres, float fullVolumeWithinMetres, float silentFromMetres)
    {
        if (distanceMetres <= fullVolumeWithinMetres) return 1f;
        if (distanceMetres >= silentFromMetres) return 0f;
        float remaining = 1f - (distanceMetres - fullVolumeWithinMetres) / (silentFromMetres - fullVolumeWithinMetres);
        return remaining * remaining;
    }

    // The ground the camera looks at, or a point in the air on the way there once the camera is zoomed out.
    public static float3 ListeningPoint(float3 cameraPosition, float3 cameraForward)
    {
        float metresInFront = ConstGameData.Sound.LISTENING_POINT_IN_FRONT_OF_CAMERA_METRES;
        if (cameraForward.y < -0.001f && cameraPosition.y > 0f)
            metresInFront = math.min(metresInFront, cameraPosition.y / -cameraForward.y);
        return cameraPosition + cameraForward * metresInFront;
    }

    // True on the frames a steady beat falls. Needs no timer on the entity: the seed gives each one its own place in the beat,
    // so a crowd does not step in time.
    public static bool BeatFallsThisFrame(double elapsedSeconds, float deltaSeconds, float beatsPerSecond, uint seed)
    {
        double offset = SeedFraction(seed);
        return math.floor(elapsedSeconds * beatsPerSecond + offset) > math.floor((elapsedSeconds - deltaSeconds) * beatsPerSecond + offset);
    }

    // 0 to 1, the same every time for the same seed.
    public static float SeedFraction(uint seed)
    {
        return (math.hash(new uint2(seed, 0x9E3779B9u)) & 0xFFFFu) / 65536f;
    }

    public static float FootstepsPerSecond(float metresPerSecond)
    {
        return math.clamp(metresPerSecond / ConstGameData.Sound.FOOTSTEP_STRIDE_METRES,
            ConstGameData.Sound.SLOWEST_FOOTSTEPS_PER_SECOND, ConstGameData.Sound.FASTEST_FOOTSTEPS_PER_SECOND);
    }

    public static float FootstepPitch(bool isUndead)
    {
        return isUndead ? ConstGameData.Sound.UNDEAD_FOOTSTEP_PITCH : 1f;
    }

    // What gathering this resource sounds like. None = silent work.
    public static SoundType GatherStroke(ResourceType resourceType)
    {
        switch (resourceType)
        {
            case ResourceType.Wood:       return SoundType.ChopWood;
            case ResourceType.Ore:        return SoundType.MineRock;
            case ResourceType.Corpse:     return SoundType.DigEarth;
            case ResourceType.ScrapMetal: return SoundType.ScrapRattle;
            default:                      return SoundType.None;
        }
    }
}
