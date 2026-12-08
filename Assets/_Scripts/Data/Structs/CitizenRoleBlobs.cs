using Unity.Entities;

public struct ScheduleEntryBlob { public float startTimeOfDay01; public ScheduleBlock block; }

public struct CitizenRoleBlob
{
    public BlobArray<ScheduleEntryBlob> schedule;   // sorted by startTimeOfDay01
    public bool isHeroRole;
}

public struct CitizenRoleLibraryBlob { public BlobArray<CitizenRoleBlob> roles; }
