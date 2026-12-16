using Unity.Entities;
using UnityEngine;

public class SoundLibraryAuthoring : MonoBehaviour
{
    public SoundLibrarySO library;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<SoundLibraryAuthoring>
    {
        public override void Bake(SoundLibraryAuthoring authoring)
        {
            if (authoring.library == null) return;

            DependsOn(authoring.library);
            // The library asset only lists the sounds: without these, editing one sound would not rebake.
            foreach (SoundSO sound in authoring.library.sounds)
            {
                if (sound != null) DependsOn(sound);
            }

            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new SoundLibraryReference { library = authoring.library });
            AddComponent(entity, new SoundLibrary());
        }
    }
}
