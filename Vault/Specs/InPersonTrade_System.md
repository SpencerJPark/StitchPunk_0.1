# In-person trade — walk up to someone, talk, trade

> Status: 🔨 2026-12-15: first slice built and played with injected keys in `TerrainWorld` (§4). `OpenWorldSlice` has no travelling wagons yet, so it cannot be tried there.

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

## 4. Played, 2026-12-15 (injected keys, `TerrainWorld`)

- Talk, sell, buy, *No room* with a full caravan, ask when they leave, back, goodbye: all from the keyboard. One E press never both opens and closes.
- A traveller talks but does not trade. The wagon's own panel still opens away from its crew; both thefts work.
- A scrap heap or a body nearer than the trader keeps E, and harvesting is the same with a trader beside you. A living bystander does not keep it. The prompt goes when the player walks off.
- A crew member who sees the player as a threat (robbed or hit) does not talk until the threat goes stale. Covered by a test, not seen in play.
- Found there: crew of a wagon parked where no tile is loaded can fall through the ground at the start of Play. Not from this work; next branch.
- Captures: `Vault/Captures/InPersonTrade_2026-12-15/`.

## 5. Towards storefronts (not built)

- A wagon placed in a scene with no `TravellingCaravanSettings` stays parked for good, which is the cheapest stand-in for a shop. It needs `UnitDataLibrary` and `WorldClock` in the scene for its crew to appear, and a `CaravanShopUI` object. It never restocks (that needs a town or city stop), and its trader says they are not planning to leave.
- A shopkeeper needs goods that are not on a wagon. `CaravanCargo`, `CaravanShopRequest` and `CaravanShopOpen` are already separate from driving; the ties left are the `TravellingCaravan` phase and crew kind that `CaravanShopSystem` and `CaravanShopUI` read, and the crew slots `CaravanTalkSystem` searches.

The shops now have their own spec: [`Shops_System.md`](Shops_System.md).

Owner's answers, 2026-12-16 (next after the animals):

- **IT-Q1:** may a story conversation (`DialogueSequenceSO`) open a shop? "Yes." Planned as a dialogue event.
- **IT-Q2:** does a storefront sell to the player, or does the player run it? "Both." Their picks on the player's own: a fixed shop in a town that the player takes over (not a camp building, not the caravan), served by the player or an assigned minion.
- **IT-Q3:** do people have names? "Yes." They are "Trader" and "Traveller" now.
