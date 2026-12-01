// Order matches TerrainPalette.GetLayer and the splat mask channels (Dirt = black, then R, G, B).
// Special1 is a biome's spare slot: white in the mask (so alpha stays "painted here" in overlays and road masks),
// and the distance texture's alpha, stored inverted so every tile baked before it existed reads as "none".
public enum TerrainSplatLayer
{
    Dirt,
    Grass,
    Forest,
    Stone,
    Special1
}
