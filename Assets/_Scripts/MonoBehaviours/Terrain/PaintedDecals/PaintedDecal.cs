using UnityEngine;

namespace PaintedGround
{
    /// One projected decal. The transform is the volume: X/Z footprint, Y depth reach.
    /// Sets the atlas tile per instance through a MaterialPropertyBlock so hundreds of
    /// decals can share two materials (one Multiply, one Normal).
    [ExecuteAlways]
    [RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
    public class PaintedDecal : MonoBehaviour
    {
        public int tile;
        [Range(0f, 1f)] public float opacity = 1f;
        public Color tint = Color.white;

        static readonly int TileId = Shader.PropertyToID("_Tile");
        static readonly int TintId = Shader.PropertyToID("_Tint");
        static MaterialPropertyBlock _mpb;

        void OnEnable()  { Apply(); }
        void OnValidate() { Apply(); }

        public void Apply()
        {
            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
            if (meshRenderer == null) return;
            _mpb ??= new MaterialPropertyBlock();
            meshRenderer.GetPropertyBlock(_mpb);
            _mpb.SetFloat(TileId, tile);
            Color tintWithOpacity = tint; tintWithOpacity.a *= opacity;
            _mpb.SetColor(TintId, tintWithOpacity);
            meshRenderer.SetPropertyBlock(_mpb);
        }

        /// Create a decal at a world point on the ground.
        public static PaintedDecal Create(Material mat, Mesh cube, Vector3 pos, float yaw, float size, float depth, int tile, Transform parent, string name = "Decal")
        {
            GameObject decalObject = new GameObject(name);
            decalObject.transform.SetParent(parent, false);
            decalObject.transform.position = pos;
            decalObject.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            decalObject.transform.localScale = new Vector3(size, depth, size);
            MeshFilter meshFilter = decalObject.AddComponent<MeshFilter>(); meshFilter.sharedMesh = cube;
            MeshRenderer meshRenderer = decalObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = mat;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            PaintedDecal decal = decalObject.AddComponent<PaintedDecal>();
            decal.tile = tile;
            decal.Apply();
            return decal;
        }
    }
}
