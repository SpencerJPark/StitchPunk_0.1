---
title: Body sacks
status: active
created: 2026-12-16
area: code
---

# Body sacks

Owner, 2026-12-16: "when you kill an NPC, you should have the option to either revive them there, or you can bag them up. And so you put them in essentially like a burlap sack, and then you're able to pick them up and carry them. And if you carry them back to your caravan, you can load them into the caravan. [...] If you're carrying a body, you aren't able to attack. If you want to attack, you have to drop the body."

Everything below the quote is the director's choice and free to change. Numbers: `ConstGameData.Gathering` (`BAG_BODY_SECONDS`, `BODY_SACK_*`).

## What the player does

| Where | Key | Result |
|---|---|---|
| At a dead NPC | hold E, 1.5 s | The body becomes a sack on the ground |
| At a dead NPC | reviver slot (4) | Revived on the spot for one round, as before |
| At a sack | E | Over the shoulder |
| Carrying, behind the caravan within 3 m of its back edge | E | 1 Corpse into the caravan (3 space). Full: refused, the sack stays on the shoulder |
| Carrying, at a body store | E | Into the store |
| Carrying, at a camp workstation with no caravan | E | Counted with the player's own goods |
| Carrying, anywhere | G | Put down in front. Dying drops it too |
| Carrying, anywhere | attack, shoot, aim, throw, parry | Nothing; an attack or shot says to put the body down first |

- Carrying makes the player 15% slower (owner, 2026-12-16: "slow you down just slightly", never sluggish). `BODY_SACK_CARRY_SPEED_MULTIPLIER`, applied by `TerrainSurfaceSpeedApplySystem` and undone after the mover, so a save or a roll cannot leave them slow. Rolls keep their full distance.
- While carrying, every E press is taken, so nobody drives off, sits down at the work table or starts a conversation with a body in hand.
- Not baggable: the player's own fallen zombies, animals (a carcass is food), and a body that is already being revived.
- A bagged body cannot be revived in the field. It counts as a Corpse.
- Zombies told to gather bodies take sacks as well: a sack is a `ResourceNode` with 1 Corpse, and 0 while carried.

## Code

- `BodySack` on the sack; `PlayerBagging` and `PlayerBodyCarry` (enableable) on the player, added at runtime so old saves get them.
- `BodySackPrefab` sits on the unit library's entity, from `UnitLibrarySO.bodySackPrefab`. Not on the player: a loaded save brings the player back with prefab links empty.
- `PlayerCarryBlocksAttackSystem` (PlayerInput, first) switches the attack inputs off before anything reads them.
- `PlayerBodyCarrySystem` (WorkstationInput, before `ShopTalkSystem`): load, put down.
- `PlayerBagBodySystem` (GatherInput, before `PlayerHarvestSystem`): bag, pick up.
- `PlayerTargetingSystem` picks a body or sack within 1.5 m before anything else; the caravan, measured from its surface, hid every body beside it.
- `BodySackRules` holds the questions the systems and `InteractPromptPresenter` both ask.
- A carried sack is moved to another physics world, so its collider cannot push the player.
- The carried sack is turned side-on to the camera every frame; seen from its end it looks like a box.
- Art: `Tools/world_card_art/draw_body_sack.py` draws the burlap into the `Sack` cell; `WorldCardArtLayouts` cuts it and folds it into the `BodySack` shape.
