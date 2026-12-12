public static class ScheduleQuery
{
    public static ScheduleBlock CurrentBlock(ref CitizenRoleLibraryBlob library, byte roleIndex, float timeOfDay01)
    {
        // A body with no role (a mob reinforcement after the mob is gone) is always on its way out: it heads for a gate and is recycled there.
        if (roleIndex == PopulationSlotKeys.NoRoleIndex)
            return ScheduleBlock.Travel;

        if (roleIndex >= library.roles.Length)
            return ScheduleBlock.None;

        ref CitizenRoleBlob role = ref library.roles[roleIndex];
        int entryCount = role.schedule.Length;
        if (entryCount == 0)
            return ScheduleBlock.None;

        // Before the first entry the previous day's last block is still running.
        ScheduleBlock current = role.schedule[entryCount - 1].block;
        for (int entryIndex = 0; entryIndex < entryCount; entryIndex++)
        {
            if (role.schedule[entryIndex].startTimeOfDay01 > timeOfDay01)
                break;
            current = role.schedule[entryIndex].block;
        }
        return current;
    }

    public static bool IsInBlock(ref CitizenRoleLibraryBlob library, byte roleIndex, float timeOfDay01, ScheduleBlock block)
    {
        if (roleIndex >= library.roles.Length)
            return false;
        return CurrentBlock(ref library, roleIndex, timeOfDay01) == block;
    }

    // How much of a day is left before this role's next schedule entry starts; 1 (a whole day) for a role with fewer than two entries.
    public static float FractionOfDayUntilNextEntry(ref CitizenRoleLibraryBlob library, byte roleIndex, float timeOfDay01)
    {
        if (roleIndex >= library.roles.Length)
            return 1f;

        ref CitizenRoleBlob role = ref library.roles[roleIndex];
        int entryCount = role.schedule.Length;
        if (entryCount < 2)
            return 1f;

        for (int entryIndex = 0; entryIndex < entryCount; entryIndex++)
        {
            float startTimeOfDay01 = role.schedule[entryIndex].startTimeOfDay01;
            if (startTimeOfDay01 > timeOfDay01)
                return startTimeOfDay01 - timeOfDay01;
        }
        // Past the last entry: the next one is tomorrow's first.
        return role.schedule[0].startTimeOfDay01 + 1f - timeOfDay01;
    }
}
