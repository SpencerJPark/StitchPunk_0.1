# Shops — buy from shopkeepers, then run a shop of your own

> Status: 📝 2026-12-16: spec written, nothing built. Waiting for the owner's answers in §6.

Owner, 2026-12-15 and 16: "start to build out maybe like the storefront side of things". Both directions: shops that sell to the player, and one the player runs. A story conversation may open a shop. People get names. The player's shop is a fixed shop in a town that they take over, served by them or an assigned minion.

## 1. What the player gets

**Buying.** A shopkeeper stands at their counter from 7 to 19 and goes home at night. Walk up, E to talk: they greet you by the hour, say their name, and show their goods. The panel is the one traders use. At night, or when the keeper is dead or away, the counter says "Closed, opens at 7".

**Names.** "Albert Pemberton, general store" in place of "Trader". The crew of a wagon and everyone in a household get names too; a family shares its surname. A keeper who is killed is replaced some days later, as already happens, by someone with a new name.

**Your own shop.** An empty counter in the town has a sign: "To let, 120 coins". Pay once and it is yours. Then:

1. Put goods on the shelf out of your caravan, with E, as with a camp store.
2. Stand behind the counter yourself, or right-click it with a minion selected to leave them in charge, as with the smelter.
3. While someone is serving in opening hours, townspeople buy. Coins collect in the till, also while you are away.
4. Come back, empty the till and refill the shelf.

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
- **SH-D3 Nobody may be able to trade in a circle.** The most anyone pays for a thing stays below the least anyone asks for it, over traders, shopkeepers and the player's own customers. Traders ask 4, 6 and 25 for wood, scrap and revival rounds and pay 2, 3 and 12, so the player's customers pay 3, 4 and 18. A test reads all the price tables and fails if this breaks.
- **SH-D4 Food is not sold or bought.** The owner's answer: it only heals the player.
- **SH-D5 Sales follow the world clock.** A shop stores when it last settled. On each settle it adds the customers due since then, in opening hours only, until the shelf is empty. A shop left for three days gives the same result as one watched for three days.
- **SH-D6 Customers are visible when you are near.** Within 40 m a due customer is a real `Shopper` who walks to the counter, and the sale happens when they arrive. If they never arrive the sale goes through anyway after 20 s, so being near never costs money.
- **SH-D7 Names are worked out, not stored,** from the household and slot ids already saved. Wagon crews have no such id, so they get a saved seed in a snapshot of their own; adding it to `TravellingCaravanSnapshot` would make older saves lose their wagons.
- **SH-D8 First version has no rent, no wages, no price setting and no thieves.**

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
    public Entity minionInCharge;         // Player shops only; Entity.Null = nobody assigned
    public int till;
    public double settledWorldSeconds;
    public uint customerSeed;
}
public struct PlayerServing : IComponentData, IEnableableComponent { public Entity counter; }   // on the player
public struct ShopLink : IComponentData { public Entity counter; }                              // on a story NPC
public struct ShopsSnapshot : IComponentData, IPersistMayGrow { public FixedList512Bytes<ShopSnapshotEntry> shops; }
```

A saved minion in charge is found again by the counter's spot id when the player's minions are restored; if it is gone, the shop loads with nobody in charge.

| System | Group | Job |
|---|---|---|
| `ShopServiceSystem` | `TradeSystemGroup` | who is serving at each counter; open or closed |
| `ShopRestockSystem` | `TradeSystemGroup` | a keeper's goods and purse go back to full at opening time |
| `ShopSalesSystem` | `TradeSystemGroup` | SH-D5 for the player's shops |
| `ShopCustomerSystem` | `CrowdLifeSystemGroup` | SH-D6 |
| `ShopTradeSystem` | was `CaravanShopSystem` | buy, sell, put on the shelf, take back, empty the till, take over |
| `DialogueShopSystem` | `DialogueSystemGroup` | `DialogueIds.Events.OpenShop`: opens the speaker's `ShopLink` counter once the conversation ends |
| `MinionShopWorkSystem` | `MinionActionSelectionSystemGroup` | walks the assigned minion to its place and keeps it there |

`CaravanTalkSystem` also looks at counters with someone serving. Rules that can be tested alone go in `Utils/Economy/ShopRules.cs` (customers due, what they buy, price check) and `Utils/PersonNames.cs`. Numbers go in `ConstGameData.Shops`: 1 customer an hour with a minion serving, 2 with the player, a shelf of 20, 120 coins to take over.

With those numbers a minion sells 12 things a day. A shelf of wood alone makes 36 coins a day; a letter order pays roughly 50 to 130. A shop is steady side money, not a reason to stop taking orders.

## 5. Build order

Each phase ends with a play check and pictures.

| Phase | What | Play check |
|---|---|---|
| **SH-1** | Names, on wagon crews and keepers | Two traders have different names, and the same ones after save and load |
| **SH-2** | The renaming of SH-D1, `ShopCounter`, keepers' shops, hours, restock, save | Buy a bandage in Market Street; come back at night: closed; wagons still trade as before |
| **SH-3** | A conversation opens a shop | A story NPC's answer opens their goods; *Back* ends cleanly |
| **SH-4** | Take over an empty shop, shelf, till, serving it yourself | Pay, stock 10 wood, serve, sell, empty the till, save and load |
| **SH-5** | A minion in charge, sales while away | Assign one, drive off for a day, come back to coins; killing the minion stops sales |
| **SH-6** | Visible customers | Shoppers walk up, buy and leave; none get stuck |
| **SH-7** | Shops in `OpenWorldSlice`, with drawn counters in the shared building set | The whole loop in the owner's scene |

Tests worth having: no circular trade (SH-D3); three days in one settle equals three days in small steps; nothing sells when closed, unserved or empty; an older save loads with no shops; a family shares a surname.

## 6. Open for the owner

- **SH-Q1 How do you take over a shop?** Recommended: pay 120 coins for an empty one. Others: drive out or kill a keeper and take theirs, or earn one through a story job.
- **SH-Q2 Where should the first shops stand?** Your main scene has no town. Recommended: build and test on Market Street, then put a short street of two shops and one empty one near the start of your scene.
- **SH-Q3 What do shops sell?** Recommended: a general store (wood, scrap) and a gunsmith who also has medical goods (revival rounds, pistol, rifle and blunderbuss rounds, bandages).
- **SH-Q4 Do your takings come to you, or wait in the till?** Recommended: they wait in the till, so there is a reason to go back.
- **SH-Q5 Should it matter who serves?** Recommended: twice as many customers when you stand there yourself.
- **SH-Q6 Can you rob a shop, as you can a wagon?** Recommended: not in the first version.

## 7. Later

Setting your own prices; rent or protection money; raids on your shop; a smith who sells caravan upgrades (`Roadmap.md` M2-8), which is another counter with different goods; a district's anger closing its shops to you.
