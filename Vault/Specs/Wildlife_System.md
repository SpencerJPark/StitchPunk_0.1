# Wildlife

Birds, rabbits, squirrels, deer, wolves and a bear that live in the world outside the game loop. Asked for by the owner on 2026-12-15: "other AIs ... that are kind of outside of our loop that just kind of exist in space", birds with "weird movements".

## What the player sees

| Animal | Groups | Habits |
|---|---|---|
| Birds | 3 flocks of 3–7 | Hop and peck. Come within 5.5 m and the flock goes up together, swerves about for 4.5–8.5 seconds, then lands at one shared spot. Sometimes leaves for no reason. |
| Rabbits | 2 groups of 1–3 | Graze and hop. Zigzag when they run. |
| Squirrels | 2 groups of 1–2 | Live by a tree and run up it when frightened. Come down after a few quiet seconds, or when the tree is felled. |
| Deer | 1 herd of 2–4 | Look up at 19 m, bolt at 12 m, and the whole herd goes. |
| Wolves | a pack of 3–4, now and then | By day they keep 10 m away and hunt deer and rabbits. At night a pack circles a lone player, then charges one at a time, the next only once the last has recovered. Three or more zombies near the player keep them off. Hurting one makes the pack fight at any hour. One below 35% health runs. |
| Bear | one, now and then | Ignores you until you are within 7 m, stands and stares for 1.7 seconds, then charges. Gives up beyond 17 m or after 7 seconds without reaching you. |

Wolves and the bear rear back for half a second before a bite. Stepping back makes it miss, and it can be parried.

## Decisions

- **WL-D1 Not units.** No brain, pathfinding, collider or saved state. One small component, one job that decides and moves, one that draws.
- **WL-D2 They follow the player.** Groups appear out of view 30–56 m away and are forgotten beyond 85 m. The first fill may start at 13 m. At most one group of predators at a time: the first after 40 seconds, then 150 seconds after the last one has gone.
- **WL-D3 Harmless animals are ignored by aim assist** (`AimAssistIgnored`), so a deer never pulls a shot meant for a raider. They can still be hit on purpose.
- **WL-D4 Birds cannot be hit.** Shots ignore height, so a bird with health would stop bullets from the sky.
- **WL-D5 Predators are their own faction** (`FactionType.Predators`), on the zombies' attack list. Harmless animals have none.
- **WL-D8 They only start fights with the player.** A bear must not wander into camp and eat zombies the player paid for while they are away. Zombies told to defend still attack predators in reach, and then it is a fair fight.
- **WL-D6 No loot yet.** A dead animal lies on its back for 30 seconds, then goes. Whether carcasses become bodies, food or hides is the owner's call.
- **WL-D7 Drawn frames, one draw.** Every animal has three frames (stand, step A stretched out, step B feet gathered) and the bird two more (wings up, wings down), all in one shape set. Code picks the frame and adds the hops and tilts. Drawn by a script; replace `Wildlife.png` to repaint them.

## Where it lives

- Numbers: `ConstGameData.Wildlife`. Rules: `Utils/Wildlife/WildlifeRules.cs`.
- `WildlifeSpawnSystem` (Spawn) → `WildlifeBehaviourSystem` (CrowdLife) → `AnimalBiteSystem` (CombatExecution) → `AnimalPoseSystem` (Animation).
- Art: `Assets/Art/Wildlife`, built by `WildlifeArtBuilder` (notes in `Vault/Code/Editor.md`).
- Prefabs: `Assets/Prefabs/Wildlife`. A scene gets animals by having a `WildlifeAuthoring` object; only `OpenWorldSlice_Sub` does.

## Not done

- Sounds and loot.
- A drawn head-down frame. Grazing tips the whole card, so a deer's front hooves dip into the ground and its hind ones lift.
- Animals do not walk round obstacles: a blocked one turns and tries another way.
- Wolves and bears ignore raiders and rival zombies.
- Deer and rabbits outrun wolves, so in the open a hunt ends in an escape.

## Played (2026-12-15, `Captures/Wildlife_2026-12-15`)

Flocks, the deer herd, rabbits, squirrels (also with the tree felled), wolves by day and night, the bear, parrying, sword and pistol kills, carcasses clearing, a pack turning up by itself.
A player who stands still loses 2 of 6 health about every 2.8 seconds to a pack. Two following zombies take a bear from 200 to 48 health before they fall.

Not played: dodging a bite by stepping back, three zombies keeping wolves off, a wolf making a kill (tests cover the first two).

### The drawn art (2026-12-15, `Captures/WildlifeArt_2026-12-15`)

All six animals standing and in both steps, flying birds, dead animals, a fleeing herd, a flock taking off, and wolf and bear attacks in OpenWorldSlice.
27 animals share one mesh, one material and one archetype: 15 draws over all passes, shadows included, and one set-pass call.
The bite distances still fit: the muzzle stops short of the player in the wind-up and overlaps them as the bite lands.
