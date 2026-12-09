using NUnit.Framework;
using Unity.Mathematics;

public sealed class CameraSidePlanesTests
{
    // A view looking down +z from the origin, 45 degrees to each side and up and down.
    private static CameraSidePlanes ViewDownPositiveZ()
    {
        float diagonal = math.sqrt(0.5f);
        return new CameraSidePlanes
        {
            leftPlane = new float4(diagonal, 0f, diagonal, 0f),
            rightPlane = new float4(-diagonal, 0f, diagonal, 0f),
            bottomPlane = new float4(0f, diagonal, diagonal, 0f),
            topPlane = new float4(0f, -diagonal, diagonal, 0f),
            hasBeenWritten = true,
        };
    }

    [Test]
    public void APointAheadIsInsideAndAPointBehindOrBesideIsOutsideByItsDistance()
    {
        CameraSidePlanes planes = ViewDownPositiveZ();

        Assert.Greater(planes.SignedDistanceInsideMetres(new float3(0f, 0f, 10f)), 0f);
        Assert.Less(planes.SignedDistanceInsideMetres(new float3(0f, 0f, -10f)), 0f);
        // 20 m to the right at 10 m ahead is 10 m past the right plane's line, about 7.07 m along its normal.
        Assert.AreEqual(-7.07f, planes.SignedDistanceInsideMetres(new float3(20f, 0f, 10f)), 0.01f);
    }
}
