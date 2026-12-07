# Merge groups

A cutout character is many small parts, and each part is an entity the toolkit samples and the transform system
moves every frame. A **merge group** turns the pieces that share one material (a jacket's torso, sleeves and
collar, say) into **one mesh on one entity**. The pieces' motion is baked into a small bone texture, and the
shader moves the vertices. The character looks the same and costs less, alive and dead.

Use it for characters that appear in crowds. A single hero character gains nothing from it.

## What you get

| | Layered (no groups) | Merged |
|---|---|---|
| Entities per garment | one per piece | one per group |
| Sampled every frame | every piece | nothing in the group |
| Ragdoll | each body moves its piece | each body writes one bone into a texture row |
| A corpse at rest | still rewrites every piece | holds its row, costs almost nothing |

## Making groups

Open the Clip Editor's **Rigs** tab and select the rig. The **Merge groups** section is under the target list.

1. Press **Suggest groups**. The toolkit proposes one group per material that two or more pieces share.
2. Or press **Add group**, pick the material, then add pieces with **Add piece** or by turning on
   **Pick pieces in preview** and clicking them on the character.
3. A piece belongs to one group. Adding it to another group moves it.

Pieces you leave out of every group keep working as before. Put a piece in **Draw layered (do not merge)** when it
must stay its own entity: a head that swaps sprites, a hand that holds a prop.

### What a group refuses

The section lists each refusal with its reason. The common ones:

- **Pieces with different materials.** One group is one draw, so one material.
- **A piece that swaps its sprite or mesh during a clip.** A merged mesh is fixed.
- **A piece with no mesh data.** The source mesh has no vertices to copy.
- **More than 64 bones on one actor.** All of an actor's groups share one row of 64 bones.

## Baking

Open the **Bake** tab. The **Merge Groups** card lists each group with its bone count, piece count and the size of
its bone texture, and **Bake** writes the merged meshes and bone textures into the clip set's VAT texture set.
A rig with merge groups and no skinned mesh can still bake.

Re-bake after you change a group, a member piece's mesh, or a clip that moves a member. The Bake tab's stale
warning covers merge groups too.

## Which animations a group shows

**A merge group draws one layer of the actor profile:** the VAT driving layer of its anchor target, which is the
Base layer unless you changed it. A clip playing on another layer moves the layered pieces and leaves the merged
ones where the driving layer has them. Put body animations a merged garment must show (walk, idle, death) on that
layer.

Parts that are not merged can ride a merged bone. A head parented under a merged neck follows it automatically. The follower samples its bone once per actor, on the actor's sample ticks, so with a reduced `SampleSettings` rate it steps with the merged body. It holds still while the actor is hidden, and a ragdolling actor's followers are moved every frame from the pose row as before.

## Holding the last frame

`LoopMode.Once` ends its layer when the clip ends, and layered parts then return to the layer below. Use
`LoopMode.Hold` for a clip that must stay on its last frame, such as a death: the layer stays active at the end
for merged and layered parts alike.

## Ragdolls and deaths

A merged actor ragdolls without splitting back into pieces. See [`ragdoll.md`](ragdoll.md), "Merged actors".

The **Deaths** card on the Bake tab generates death clips from the ragdoll itself: it drops the character a set
number of ways and records each fall as an ordinary clip (`Death_<direction>_<variant>`). A game can then play a
recorded fall for deaths beyond the number of live ragdolls it can afford. Generated clips are normal clips: put
them on the driving layer, set them to `Hold`, and re-bake.

## Limits

- One layer per group, as above. There is no per-bone layer blending inside a merged mesh.
- A merged piece cannot change its sprite, mesh or material at run time.
- Per-piece tint is per group: every piece in a group shares the group's material properties.
- The Bake tab's preview does not yet play merge groups; check them in Play mode.
- The generated deaths come from the 2D ragdoll, so they fall left or right in the character's plane.
