using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public static class SimulationTierDebugCounts
{
    public static int Full;
    public static int Puppet;
    public static int Crowd;
}

// Debug only: a coloured post above every unit by simulation tier, and the three counts once a second.
[UpdateInGroup(typeof(PresentationSystemGroup))]
public partial struct SimulationTierDebugMarkerSystem : ISystem
{
    private double nextLogAtElapsedSeconds;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierDebug>();
    }

    public void OnUpdate(ref SystemState state)
    {
        int fullCount = 0;
        int puppetCount = 0;
        int crowdCount = 0;

        foreach ((RefRO<UnitSimulationTier> unitSimulationTier, RefRO<LocalTransform> localTransform)
                 in SystemAPI.Query<RefRO<UnitSimulationTier>, RefRO<LocalTransform>>())
        {
            Color markerColour;
            switch (unitSimulationTier.ValueRO.current)
            {
                case SimulationTier.Full:
                    markerColour = Color.green;
                    fullCount++;
                    break;
                case SimulationTier.Puppet:
                    markerColour = Color.yellow;
                    puppetCount++;
                    break;
                default:
                    markerColour = Color.grey;
                    crowdCount++;
                    break;
            }

            float3 position = localTransform.ValueRO.Position;
            float3 up = math.up();
            Debug.DrawLine(position + up * 2.2f, position + up * 4.2f, markerColour);
        }

        SimulationTierDebugCounts.Full = fullCount;
        SimulationTierDebugCounts.Puppet = puppetCount;
        SimulationTierDebugCounts.Crowd = crowdCount;

        double elapsedSeconds = SystemAPI.Time.ElapsedTime;
        if (elapsedSeconds >= nextLogAtElapsedSeconds)
        {
            Debug.Log($"[SimulationTiers] Full {fullCount}  Puppet {puppetCount}  Crowd {crowdCount}");
            nextLogAtElapsedSeconds = elapsedSeconds + 1.0;
        }
    }
}
