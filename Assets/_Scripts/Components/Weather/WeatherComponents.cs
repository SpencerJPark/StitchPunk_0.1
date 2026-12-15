using Unity.Entities;
using Unity.Mathematics;

// cloudCover and cloudSpeed are multipliers on the terrain grade's cloud values; 1 = unchanged.
// The one weather (Weather_System.md 3.1): WorldAtmosphereDriver reads rain, lightning and light from here when the singleton exists.
public struct WeatherState : IComponentData
{
    public float2 windDirection;
    public float windStrength;
    public float gustiness;
    public float cloudCover;
    public float cloudSpeed;
    public float rain01;                 // 0 dry, 1 downpour (the driver's 6,500 particles a second)
    public float lightningMinSeconds;    // snaps to the target when a blend starts; max 0 = no lightning
    public float lightningMaxSeconds;
    public float ambientScale;           // 1 = unchanged
    public float saturation;             // 1 = unchanged
    public float wetness01;              // never blended: WeatherWetnessSystem integrates it from rain01
}

// One-frame signal entity (Weather_System.md 3.3): LightningStrikeSystem creates it and destroys it on its next update, so every
// system after it this frame and WorldAtmosphereDriver next frame see it once. strikeSequence lets the driver skip one it already showed.
public struct LightningStrike : IComponentData
{
    public float3 position;
    public float energy;                 // 1 = an ordinary strike; scales nothing yet
    public Entity struckEntity;          // the rod's caravan on a rod catch, else Entity.Null
    public byte wasRodCatch;
    public int strikeSequence;
}

// On the WeatherState entity, added by LightningStrikeSystem on its first update. Counts game time like WeatherSchedule.
public struct LightningStrikeTimer : IComponentData
{
    public float secondsUntilNextStrike;         // < 0 = roll a fresh interval on the next update
    public int strikeCounter;                    // mixed with the world seed for every roll
    public double lastSeenTotalWorldSeconds;     // < 0 = resync on the next update
}

// One-frame signal entity, consumed and destroyed by WeatherBlendSystem.
public struct WeatherChangeRequest : IComponentData
{
    public WeatherPresetType preset;
    public float blendSeconds;
}

// On the WeatherState entity. WeatherScheduleSystem counts down game time (WorldClock.totalWorldSeconds) and sends WeatherChangeRequest.
public struct WeatherSchedule : IComponentData
{
    public float secondsUntilNextChange;
    public int changeCounter;                    // mixed with the world seed, so a reload replays the same weather
    public WeatherPresetType currentPreset;      // also written by WeatherBlendSystem for any accepted request, so a forced preset counts
    public byte countdownStarted;                // 0 = the first countdown is rolled once a world seed is known
    public double lastSeenTotalWorldSeconds;     // < 0 = resync on the next update (baked, and after a load)
}

// On GameData, like RaidAndRivalSnapshot: only GameData and minions are written by PersistentSaveSystem. 16 bytes.
public struct WeatherSnapshot : IComponentData, IPersist
{
    public byte hasData;
    public byte currentPreset;                   // WeatherPresetType
    public float secondsUntilNextChange;
    public int changeCounter;
    public float wetness01;
}

// Lives on the WeatherState singleton entity. durationSeconds 0 = idle.
public struct WeatherBlend : IComponentData
{
    public WeatherState from;
    public WeatherState target;
    public float elapsedSeconds;
    public float durationSeconds;
}

public struct GrassTrampleStamp : IComponentData
{
    public float radiusMetres;
    public float2 previousPositionXZ;
    public float2 directionXZ;
    public byte hasPrevious;
    // A corpse presses while it is thrown and once more where it comes to rest, then stops so the grass can stand back up.
    public byte deadRestingPressDone;
}

// Written by the GrassTrampleFieldRenderer MonoBehaviour onto the singleton; sizeMetres 0 = no window, collect nothing.
public struct GrassTrampleWindowRequest : IComponentData
{
    public float2 originXZ;
    public float sizeMetres;
}

// The stamp buffer singleton's rows.
public struct GrassTrampleStampEntry : IBufferElementData
{
    public float2 positionXZ;
    public float2 directionXZ;
    public float radiusMetres;
}
