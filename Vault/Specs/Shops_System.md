# Shops — buy from shopkeepers, then run a shop of your own

> Status: 🔨 2026-12-16: answered by the owner (§6). SH-1, SH-2, SH-4 and SH-5 are built and played on Market Street; next are SH-6, then SH-3 and SH-7.

Owner, 2026-12-15 and 16: "start to build out maybe like the storefront side of things". Both directions: shops that sell to the player, and one the player runs. A story conversation may open a shop. People get names. The player's shop is a fixed shop in a town that they take over, served by them or an assigned minion.

## 1. What the player gets

**Buying.** A shopkeeper stands at their counter from 7 to 19 and goes home at night. Walk up, E to talk: they greet you by the hour, say their name, and show their goods. The panel is the one traders use. At night, or when the keeper is dead or away, the counter says "Closed, opens at 7".

**Names.** "Albert Pemberton, general store" in place of "Trader". The crew of a wagon and everyone in a household get names too; a family shares its surname. A keeper who is killed is replaced some days later, as already happens, by someone with a new name.

**Your own shop sells zombies** (owner, 2026-12-16: "The shops sell various good, player shop sells zombies"). An empty counter has a sign: "To let, 120 coins". Pay once and it is yours. Then:

1. Bring zombies and press E at the counter: the panel lists those standing near it, by kind, with what each will fetch. Put one up for sale and it leaves your army and takes a place in the row beside the counter. There are six places.
2. Serve behind the counter yourself, or right-click it with a zombie selected to leave that one in charge, as with the smelter. The one in charge is not for sale.
3. While someone is serving in opening hours, a customer comes now and then, pays, and leaves with a zombie. The coins collect in the till, also while you are away.
4. Come back, empty the till, bring more. An unsold zombie can be taken back into your army.

## 2. What is already there

| Exists | Use |
|---|---|
| `Shopkeeper` role (work 7 to 19, home, sleep), `HeroPostAuthoring`, `WorkPost.prefab`, six stalls in `Scenes/Sandbox/MarketStreet.unity` | The keeper, their hours, home, family and replacement. Saved in `PopulationSnapshot.heroSlots` |
| `InteractionAuthoring.SpotIdFor` | An id for a counter that survives a save |
| `CaravanCargo`, `CaravanCargoStock`, `CaravanShopOpen`, `CaravanShopRequest`, `CaravanShopSystem`, `CaravanShopUI` | Goods, prices, buying, selling, the panel. Tied to wagons only by `TravellingCaravan.phase` and `crewKind` |
| `CaravanTalkSystem`, `PlayerTalkTarget` | Finding the person in reach; what wins E |
| `GatherOrderWriter.AssignSmelterWorker`, `MinionSmelterWorkSystem` | The pattern for a minion who keeps a job until told otherwise |
| `PlayerCargo.Move`, `CampStore` | Moving goods between the caravan and a shelf |
| `DialogueEventNodeData`, `OnDialogueEvent`, `ActiveDialogue.speakerEntity` | A conversation that opens a shop |
| `Shopper` role | Townspeople who can come to the counter |

Townspeople and the player's zombies have no quarrel (`attackFactions`), so a zombie can stand in a shop without a fight starting.

**Missing:** goods that do not belong to a wagon, names, a shop that belongs to the player, and a town in `OpenWorldSlice` (it has none).

## 3. Decisions

- **SH-D1 One kind of shop underneath.** The four goods and panel types lose "Caravan" from their names (`TradeGoods`, `TradeGoodsStock`, `ShopOpen`, `ShopRequest`) and sit on a wagon or on a counter. Buying and selling stay one piece of code.
- **SH-D2 The shop is the counter, not the person.** Goods, till and owner live on the counter entity. Who is serving is worked out each time: the post holder, the player or a minion, alive and within reach of it. A dead keeper closes the shop and loses no goods.
- **SH-D3 Nobody may be able to trade in a circle.** The most anyone pays for a thing stays below the least anyone asks for it, over traders and shopkeepers. Traders ask 4, 6 and 25 for wood, scrap and revival rounds and pay 2, 3 and 12. Nobody sells bodies or finished zombies, so the player's shop cannot close a circle.
- **SH-D4 Food is not sold or bought.** The owner's answer: it only heals the player.
- **SH-D5 Sales follow the world clock.** A shop stores when it last settled. On each settle it adds the customers due since then, in opening hours only, until the shelf is empty. A shop left for three days gives the same result as one watched for three days.
- **SH-D6 Customers are visible when you are near.** Within 40 m a due customer is a real `Shopper` who walks to the counter, and the sale happens when they arrive. If they never arrive the sale goes through anyway after 20 s, so being near never costs money.
- **SH-D7 Names are worked out, not stored,** from the household and slot ids already saved. Wagon crews have no such id, so they get a saved seed in a snapshot of their own; adding it to `TravellingCaravanSnapshot` would make older saves lose their wagons.
- **SH-D8 First version has no rent, no wages, no price setting and no thieves.**
- **SH-D9 The player's shop sells zombies and nothing else** (owner, §6). A zombie put up for sale goes through the same release as one handed over for a letter order (`TradeDeliverySystem.ReleaseToClient`), so it leaves the squad, the group and the army count in one place.
- **SH-D10 A walk-in customer pays less than a letter.** The price is the letter's own formula (`TradeMath.UnitTierWeight` times `currencyPerDifficulty`) times 0.75, scaled by the zombie's health: about 20 for a plain one, 27 for a runner, 36 for a brute. A letter pays the full weight plus extra for deadline, danger and reputation, so it is always the better sale. The shop's use is that it takes whatever you have, whenever.
- **SH-D11 The bodies are the stock.** A zombie for sale carries `ZombieForSale` with the counter's spot id, and the save already holds every body, so there is no second list to fall out of step. One that is sold walks off. *(Changed while building: it was a list on the counter with bodies as decoration.)*

## 4. Design

```csharp
// Components/Trade/ShopComponents.cs
public struct ShopCounter : IComponentData
{
    public int spotId;                    // InteractionAuthoring.SpotIdFor: the id in the save
    public ShopOwner owner;               // Keeper, ToLet, Player
    public FixedString32Bytes shopName;   // "general store"
    public float opensAtHour, closesAtHour;
    public int priceToTakeOver;
    public float customersDue;            // the till is the Currency row of TradeGoods
}
public struct ZombieForSale : IComponentData { public int counterSpotId; /* place, stand point */ }
public struct ShopMinder : IComponentData { public int counterSpotId; }                         // the zombie in charge
public struct ShopLink : IComponentData { public Entity counter; }                              // on a story NPC
public struct ShopsSnapshot : IComponentData, IPersistMayGrow { public FixedList512Bytes<ShopSnapshotEntry> shops; }
```

A saved minion in charge carries the counter's spot id, so it is still in charge after a load.

| System | Group | Job |
|---|---|---|
| `ShopServiceSystem` ✅ | `TradeSystemGroup` | who is serving at each counter; a keeper's goods and purse go back to full at opening time; an absent keeper is sent to their post |
| `PlayerShopSystem` ✅ | `TradeSystemGroup` | take over, put up for sale, take back, empty the till, leave a zombie in charge |
| `ShopSalesSystem` ✅ | `TradeSystemGroup` | SH-D5 for the player's shops |
| `ShopSalesSystem` ✅ (no system of its own) | `TradeSystemGroup` | SH-D6 |
| `ShopTradeSystem` ✅ | `TradeSystemGroup` | buy and sell |
| `DialogueShopSystem` ✅ | `DialogueSystemGroup` | `DialogueIds.Events.OpenShop`: opens the speaker's `ShopLink` counter once the conversation ends |
| `MinionShopWorkSystem` ✅ | `MinionActionSelectionSystemGroup` | walks the assigned minion to its place and keeps it there |

`ShopTalkSystem` also looks at counters. Rules that can be tested alone go in `Utils/Economy/ShopRules.cs` (customers due, what they buy, price check) and `Utils/PersonNames.cs`. Numbers go in `ConstGameData.Shops`.

With a zombie in charge one customer comes every two hours of the world clock, with the player every hour, over a twelve hour day: a full row of six plain zombies is gone in a day and makes about 120 coins. Digging the bodies is the limit, not the customers.

## 5. Build order

Each phase ends with a play check and pictures.

| Phase | What | Play check |
|---|---|---|
| **SH-1** ✅ | Names, on wagon crews and keepers | Two traders have different names, and the same ones after save and load |
| **SH-2** ✅ | The renaming of SH-D1, `ShopCounter`, keepers' shops, hours, restock, save | Buy a bandage in Market Street; come back at night: closed; wagons still trade as before |
| **SH-3** ✅ (the event and panel; no story dialogue uses it yet) | A conversation opens a shop | A story NPC's answer opens their goods; *Back* ends cleanly |
| **SH-4** ✅ | Take over an empty shop, put zombies up for sale, till, serving it yourself | Pay, put up two zombies, serve, sell one, take one back, empty the till, save and load |
| **SH-5** ✅ | A minion in charge, sales while away | Assign one, drive off for a day, come back to coins; killing the minion stops sales |
| **SH-6** ✅ | Visible customers | Shoppers walk up, buy and leave; none get stuck |
| **SH-7** ✅ | Shops in `OpenWorldSlice`, with drawn counters in the shared building set | The whole loop in the owner's scene |

Tests worth having: no circular trade (SH-D3); three days in one settle equals three days in small steps; nothing sells when closed, unserved or empty; an older save loads with no shops; a family shares a surname.

## 6. Answered by the owner (2026-12-16)

Their words: "1. Works for now 2. Sounds good 3. The shops sell various good, player shop sells zombies 4. Sounds good 5. Sounds good 6. Leave out for now".

- **SH-Q1 How do you take over a shop?** Pay 120 coins for an empty one. "Works for now."
- **SH-Q2 Where do the first shops stand?** Built and tested on Market Street, then two shops and an empty one near the start of `OpenWorldSlice`.
- **SH-Q3 What do shops sell?** Shopkeepers: a general store (wood, scrap) and a gunsmith with medical goods (revival rounds, ammunition, bandages). The player's shop: zombies (SH-D9).
- **SH-Q4 Where do the takings go?** They wait in the till.
- **SH-Q5 Does it matter who serves?** Twice as many customers when the player does.
- **SH-Q6 Can you rob a shop?** Not yet.

## 7. Later

Setting your own prices; rent or protection money; raids on your shop; a smith who sells caravan upgrades (`Roadmap.md` M2-8), which is another counter with different goods; a district's anger closing its shops to you.
