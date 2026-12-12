#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

// A hidden, never-saved holder for the ground meshes and materials of every tile and strategic chunk the Editor has drawn.
// A native object with HideAndDontSave outlives a domain reload, and its serialized references keep those assets out of the
// unused-asset sweep that runs right after one, so the ground can be drawn on the first frame and is not re-read from YAML.
public class TerrainEditorGroundKeepAlive : ScriptableObject
{
    [Serializable]
    public struct GroundPart
    {
        public Mesh mesh;
        public Material material;
        public int subMeshIndex;
        public Matrix4x4 localToWorld;
    }

    [Serializable]
    public class SceneGround
    {
        public uint4 sceneGuidValue;
        public string ownerScenePath;
        public List<GroundPart> parts = new List<GroundPart>();
    }

    public List<SceneGround> scenes = new List<SceneGround>();
}
#endif
