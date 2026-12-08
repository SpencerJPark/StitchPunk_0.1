using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct ScheduleEntryAuthoring
{
    [Range(0f, 24f)] public float startHour;
    public ScheduleBlock block;
}

[CreateAssetMenu(fileName = "CitizenRole", menuName = "Stitch Punk/AI/Citizen Role")]
public class CitizenRoleSO : ScriptableObject
{
    [Tooltip("Hero roles hold one fixed person tied to a work post; the rest are loose fillers.")]
    public bool isHeroRole;
    [Tooltip("When each part of the day starts. Order does not matter; the bake sorts by hour.")]
    public List<ScheduleEntryAuthoring> schedule = new List<ScheduleEntryAuthoring>();
}
