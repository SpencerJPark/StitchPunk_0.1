using System;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "Interaction", menuName = "AI/Interaction")]
public class InteractionSO : ScriptableObject
{
    [SearchableEnum] public ActionType interactionActionType;
    
    public int priority;

    public int maxOccupants;
    
    [Header("Motivation Satisfaction")]
    [Tooltip("Which NPC motivations this interaction satisfies and by how much (flat units, 0–100). " +
             "An entry with value 0 is skipped.")]
    public MotivationEntry motivationSatisfaction;
    
    [SearchableEnum] public FactionType[] factionsThatCanInteractWith;

    [Tooltip("How close to perform interaction")]
    public float range;

    [Tooltip("How long the interaction takes in seconds")]
    public float duration = 4f;

    [Header("Schedule (Simulation Tiers)")]
    [Tooltip("Which part of the day this spot serves. None = not a schedule spot.")]
    public ScheduleBlock scheduleBlock;

    [Tooltip("The occupant keeps the spot for the whole block (a vendor at a stall) instead of 'duration' seconds (a chair).")]
    public bool isLongStay;

    [Tooltip("A door or a gate: the unit that arrives goes out of sight here (fillers are recycled, residents are indoors).")]
    public bool hidesOccupant;
}

[Serializable]
public struct MotivationEntry
{
    [FormerlySerializedAs("motivationType")]
    [SearchableEnum] public NeedType needType;
    public int value;
}