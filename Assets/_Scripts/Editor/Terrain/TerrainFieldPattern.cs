#if UNITY_EDITOR
using Unity.Mathematics;

// Straight-edged farm fields: rows of rectangles, each row slid along by its own amount, with a track of other ground between them.
public static class TerrainFieldPattern
{
    public const float ValueOnTheTrackBetweenFields = -1f;

    private const float FieldLengthPerWidth = 1.7f;
    private const float TrackHalfWidthMetres = 1.5f;
    private const float MaximumFieldAngleDegrees = 50f;

    public static float ShareOfGroundInsideAField(float fieldWidthMetres)
    {
        float fieldLengthMetres = fieldWidthMetres * FieldLengthPerWidth;
        float plantedWidthMetres = math.max(0f, fieldWidthMetres - TrackHalfWidthMetres * 2f);
        float plantedLengthMetres = math.max(0f, fieldLengthMetres - TrackHalfWidthMetres * 2f);
        return plantedWidthMetres * plantedLengthMetres / (fieldWidthMetres * fieldLengthMetres);
    }

    // One value in 0..1 per field, the same over the whole field; ValueOnTheTrackBetweenFields on the track round it.
    public static float FieldValue01(float2 worldPositionXZ, float fieldWidthMetres, float2 seedOffset)
    {
        float fieldLengthMetres = fieldWidthMetres * FieldLengthPerWidth;
        int seedHash = (int)math.hash(seedOffset);

        // Every field in a world shares one heading, so neighbouring fields line up like ploughed land.
        float fieldAngleRadians = math.radians((seedHash & 0xFFFF) / 65535f * MaximumFieldAngleDegrees);
        float angleSine = math.sin(fieldAngleRadians);
        float angleCosine = math.cos(fieldAngleRadians);
        float2 alongAndAcross = new float2(
            worldPositionXZ.x * angleCosine - worldPositionXZ.y * angleSine,
            worldPositionXZ.x * angleSine + worldPositionXZ.y * angleCosine);

        int rowIndex = (int)math.floor(alongAndAcross.y / fieldWidthMetres);
        float rowSlideMetres = math.hash(new int2(rowIndex, seedHash)) / (float)uint.MaxValue * fieldLengthMetres;
        float alongInRowMetres = alongAndAcross.x + rowSlideMetres;
        int columnIndex = (int)math.floor(alongInRowMetres / fieldLengthMetres);

        float alongInFieldMetres = alongInRowMetres - columnIndex * fieldLengthMetres;
        float acrossInFieldMetres = alongAndAcross.y - rowIndex * fieldWidthMetres;
        bool isOnTheTrack =
            alongInFieldMetres < TrackHalfWidthMetres || alongInFieldMetres > fieldLengthMetres - TrackHalfWidthMetres ||
            acrossInFieldMetres < TrackHalfWidthMetres || acrossInFieldMetres > fieldWidthMetres - TrackHalfWidthMetres;
        if (isOnTheTrack) return ValueOnTheTrackBetweenFields;

        return math.hash(new int3(columnIndex, rowIndex, seedHash)) / (float)uint.MaxValue;
    }
}
#endif
