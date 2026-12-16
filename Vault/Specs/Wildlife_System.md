# Wildlife

Birds, rabbits, squirrels, deer, wolves and a bear that live in the world outside the game loop. Asked for by the owner on 2026-12-15: "other AIs ... that are kind of outside of our loop that just kind of exist in space", birds with "weird movements".

## What the player sees

| Animal | Groups | Habits |
|---|---|---|
| Birds | 3 flocks of 3–7 | Hop and peck. Come within 5.5 m and the flock goes up together, swerves about for 4.5–8.5 seconds, then lands at one shared spot. Sometimes leaves for no reason. |
| Rabbits | 2 groups of 1–3 | Graze and hop. Zigzag when they run. |
| Squirrels | 2 groups of 1–2 | Live by a tree and run up it when frightened. Come down after a few quiet seconds, or when the tree is felled. |
| Deer | 1 herd of 2–4 | Look up at 19 m, bolt at 12 m, and the whole herd goes. |
| Wolves | a pack of 3–4, now and then | By day they keep 10 m away and hunt deer and rabbits. At night a pack circles a lone player, then charges one at a time, the next only once the last has recovered. A wolf behind the player comes round to one side before it bites, so its tell is in view. Three or more zombies near the player keep them off. Hurting one makes the pack fight at any hour. One below 35% health runs. |
| Bear | one, now and then | Ignores you until you are within 7 m, stands and stares for 1.7 seconds, then charges. Gives up beyond 17 m or after 7 seconds without reaching you. |

Wolves and the bear rear back for half a second before a bite. Stepping back makes it miss, and it can be parried.

## Decisions

- **WL-D1 Not units.** No brain, pathfinding, collider or saved state. One small component, one job that decides and moves, one that draws.
- **WL-D2 They follow the player.** Groups appear out of view 30–56 m away and are forgotten beyond 85 m. The first fill may start at 13 m. At most one group of predators at a time: the first after 40 seconds, then 150 seconds after the last one has gone.
- **WL-D3 Harmless animals are ignored by aim assist** (`AimAssistIgnored`), so a deer never pulls a shot meant for a raider. They can still be hit on purpose.
- **WL-D4 Birds cannot be hit.** Shots ignore height, so a bird with health would stop bullets from the sky.
- **WL-D5 Predators are their own faction** (`FactionType.Predators`), on the zombies' attack list. Harmless animals have none.
- **WL-D8 They only start fights with the player.** A bear must not wander into camp and eat zombies the player paid for while they are away. Zombies told to defend still attack predators in reach, and then it is a fair fight.
- **WL-D6 Dead animals give Food** (owner, 2026-12-16: "Food resource"). A carcass lies there for 90 seconds. Hold E to butcher it: rabbit and squirrel 1, wolf 2, deer 3, bear 5, at the usual 2 seconds each. The squad's gather order works on it too, and a zombie carries the whole animal in one trip. It becomes a `ResourceNode` only at death (`CarcassFoodSystem`), so a living animal is never something to gather.
- **WL-D9 Food only heals the player** (owner's pick, 2026-12-16; not trade goods, not a need of the living). It shares the bandage's hold button: one food is half a heart, a bandage a whole one. The button takes a bandage when a whole heart or more is missing, otherwise food, or whichever there is (`HealingSupplyRules`).
- **WL-D10 Six directions, like a character** (owner, 2026-12-16: "also give them the 6 directions characters need"). Four drawn views, the side and the away view mirrored: front, side, away (from behind at an angle), back. `WildlifeRules.ChooseView` picks one from the heading, with a little hold at each edge. Dead and climbing animals always show the side.
- **WL-D7 Drawn frames, one draw.** In each of the four views an animal has three frames (stand, step A stretched out, step B feet gathered), the bird two more (wings up, wings down), and the deer and rabbit a head-down one for grazing: 88 drawings, all in one shape set. Code picks the frame and adds the hops and tilts. Drawn by a script; replace `Wildlife.png` to repaint them.

- **WL-D11 A wolf never bites from straight behind the player** (owner, 2026-12-16: yes to striking from a little to one side). Within 30 degrees of straight behind, seen from the camera, it first runs round to 45 degrees on its nearer side. Wolves only: a bear is wide enough to see.

## Where it lives

- Numbers: `ConstGameData.Wildlife`. Rules: `Utils/Wildlife/WildlifeRules.cs`.
- `WildlifeSpawnSystem` (Spawn) → `WildlifeBehaviourSystem` (CrowdLife) → `AnimalBiteSystem` (CombatExecution) → `AnimalPoseSystem` (Animation).
- Art: `Assets/Art/Wildlife`, built by `WildlifeArtBuilder` (notes in `Vault/Code/Editor.md`).
- Prefabs: `Assets/Prefabs/Wildlife`. A scene gets animals by having a `WildlifeAuthoring` object; only `OpenWorldSlice_Sub` does.

## Answered by the owner (2026-12-16)

- **WL-Q1** Food takes no caravan space.
- **WL-Q2** A store for food waits for the body cooler; they are to be done together.
- **WL-Q3** Wolves strike from a little to one side: WL-D11.

## Not done

- Sounds (owner, 2026-12-16: eventually).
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

### Food and six directions (2026-12-16, `Captures/WildlifeFood_2026-12-16`)

Played in OpenWorldSlice with input set on the player's components, not with keys (injected keys need Unity focused).

- All six animals in all six directions, a herd, rabbits and birds running off, and wolf and bear attacks from the front and back. Dead animals lie side on.
- A dead deer offers "[E] Butcher, Dead deer, 3 food". Holding E took one food every 2 seconds and the deer was gone after the third. Holding H at 3 of 6 health spent one food for half a heart.
- A zombie ordered to a dead bear walked over, took all 5 food in one trip and delivered it. Its hands look empty on the way back.
- A save from before food existed loaded with its 10 wood and 5 electricity, and 0 food.
- The sheet bakes 4 pixels to 1: 90 slices of 224 x 168, about 17 MB, where the 22 drawings before took 26 MB. Outlines look the same at twice the size they have on screen.
- EditMode 1871/1871, PlayMode 840/840.

Not played: real key presses, right-clicking the carcass to give the order (the order was given in code), a full caravan's effect on food, the 90 seconds before a carcass goes.

### Wolves strike from the side (2026-12-16)

Six charges started straight or nearly straight behind the player in OpenWorldSlice: each tell was 30 to 35 degrees to one side with the wolf in plain sight, and every bite landed. PlayMode 844/844, EditMode 1871/1871.
