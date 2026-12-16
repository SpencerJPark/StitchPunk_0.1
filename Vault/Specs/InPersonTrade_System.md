# In-person trade — walk up to someone, talk, trade

> Status: 🔨 2026-12-15: first slice written, offline gate and lint pass. Unity tests and the play check are still owed (§4).

Owner, 2026-12-15: "if you go up to someone you can trade with, being able to talk to them and do that would be good. So then we could really start to build out maybe like the storefront side of things."

## 1. What was there

The shop belonged to the wagon: E anywhere along a parked wagon opened a panel with the goods and the two thefts. The people beside it could not be spoken to, and the dialogue system (`DialogueUIManager`) had no link to trade.

## 2. What it does now

- Within 2.5 m of a trader or traveller standing by their parked wagon, "[E] Talk" shows over them. E opens a conversation low on the screen, so they stay in view.
- They greet the player by time of day. Answers: *Let's trade.* (traders only), *When are you moving on?* (the real hours left of their stay), *Goodbye*.
- *Let's trade.* shows the same goods and prices as the wagon's panel. *Back*, or the close button, returns to the answers.
- E at the wagon, away from its crew, still opens the wagon's panel with both thefts. Talking to a person never offers the thefts.
- Both panels now say why a trade is off (*Sold out*, *No room*, *You need 5*, *They can't pay*); before, two of those were presses that did nothing. Focus stays on the button just pressed.

## 3. How

| Piece | Job |
|---|---|
| `PlayerTalkTarget` (on the player) | the person in reach and their wagon, or `Entity.Null` |
| `CaravanTalkSystem` (before `CaravanTakeoverSystem`) | finds them in a job each frame; on E, enables `CaravanShopOpen { speaker }` |
| `CaravanShopOpen.speaker` | `Entity.Null` = opened from the wagon; otherwise a conversation |
| `CaravanShopSystem` | ends a conversation 5 m from the *person* (crew wander off from the wagon) or when they die; clears the speaker |
| `CaravanShopUI`, `CaravanTalkLines` | the pages, and placeholder words |

**The nearer thing wins E.** A node or a body nearer than the person keeps the press, and the prompt follows the same choice. The wagon is the exception: it is reached from anywhere along its side, so it would always count as nearer. So is a living bystander: every citizen is `PlayerInteractable`, but E does nothing with one who has no dialogue.

## 4. To check in play

- E beside a trader; buy, sell, back, goodbye; keyboard only.
- E beside a trader who stands by a resource node or a downed body.
- The prompt when the player walks away, and after a conversation ends.
- A traveller; a bandit (no prompt); the wagon's own panel unchanged.

## 5. Towards storefronts (not built)

- A shopkeeper needs goods that are not on a wagon. `CaravanCargo`, `CaravanShopRequest` and `CaravanShopOpen` are already separate from driving; the ties left are the `TravellingCaravan` phase and crew kind that `CaravanShopSystem` and `CaravanShopUI` read, and the crew slots `CaravanTalkSystem` searches.
- **IT-Q1:** should a story conversation (`DialogueSequenceSO`) be able to open a shop, so a named shopkeeper has written lines? Recommended: yes, through a dialogue event.
- **IT-Q2:** does a storefront sell to the player, or does the player run it and sell to walk-in customers?
- **IT-Q3:** do people have names? They are "Trader" and "Traveller" now.
