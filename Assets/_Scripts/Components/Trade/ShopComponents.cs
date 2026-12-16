using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Anything that trades carries these four: a travelling wagon or a shop counter (Shops_System.md SH-D1).

// What is for sale. The Currency row is the purse: the owner pays from it and is paid into it.
// A price of 0 means that side of the trade is not offered.
[InternalBufferCapacity(4)]
public struct TradeGoods : IBufferElementData
{
    public ResourceType resourceType;
    public int amount;
    public int priceToBuyOne;
    public int pricePaidForOne;
}

// What it is topped back up to: a wagon at a town or city stop (CaravanCargoRestockSystem).
[InternalBufferCapacity(4)]
public struct TradeGoodsStock : IBufferElementData
{
    public ResourceType resourceType;
    public int amount;
    public int priceToBuyOne;
    public int pricePaidForOne;
}

// Enabled while the player has the panel up: CaravanTakeoverSystem opens it from a wagon, ShopTalkSystem from a person,
// ShopTradeSystem closes it.
public struct ShopOpen : IComponentData, IEnableableComponent
{
    public Entity speaker;   // who is being talked to; Entity.Null = opened from the wagon itself
}

// What the player pressed in the panel. ShopTradeSystem applies and clears it.
[InternalBufferCapacity(0)]
public struct ShopRequest : IBufferElementData
{
    public ShopRequestKind kind;
    public ResourceType resourceType;
    public int quantity;
    public UnitType unitType;   // PutZombieUpForSale and TakeZombieBack
}

// A place in a street where someone sells over a counter. On a work post; its blue arrow (+Z) points at the customers.
public struct ShopCounter : IComponentData
{
    public int spotId;                   // InteractionAuthoring.SpotIdFor: how the save finds it, and the keeper's workSpotId
    public FixedString64Bytes shopName;
    public ShopOwner owner;
    public int priceToTakeOver;          // ToLet only
    public float opensAtHour;
    public float closesAtHour;
    public Entity server;                // who is behind the counter now; Entity.Null = closed or nobody there (ShopServiceSystem)
    public int restockedOnWorldDay;
    public float secondsUntilKeeperIsCalled;
    public float customersDue;           // the player's shop: grows with the hours it is served; each whole one buys (ShopSalesSystem)
    public Entity customerOnTheWay;      // a townsperson walking up; the sale waits for them while the player is near
    public float secondsCustomerHasWalked;
}

// What a customer at the player's shop pays for each kind in full health (Shops_System.md SH-D10). The first row also prices any
// kind that has none of its own.
[InternalBufferCapacity(0)]
public struct ZombiePrice : IBufferElementData
{
    public UnitType unitType;
    public int priceInFullHealth;
}

// On a zombie standing at the player's shop to be sold. These bodies are the stock, so the save carries it with them. The counter
// is named by its spot id because a load breaks links to scene objects.
public struct ZombieForSale : IComponentData
{
    public int counterSpotId;
    public int placeIndex;
    public float3 standPoint;
    public float secondsSincePutUp;
    public bool walkOrdered;
}

// On a story character who sells for a shop without standing behind it: a conversation that raises DialogueIds.Events.OpenShop opens
// its goods (DialogueShopSystem).
public struct ShopLink : IComponentData
{
    public int counterSpotId;
}

// On the player's zombie left in charge of their shop. Goes with any other order it is given (MinionShopWorkSystem).
public struct ShopMinder : IComponentData
{
    public int counterSpotId;
}

// One shop in the save, packed small: GameData has little room left in its chunk.
public struct ShopSnapshotEntry
{
    public int spotId;
    public int restockedOnWorldDay;
    public FixedList32Bytes<ushort> amounts;   // in the order of the counter's TradeGoods rows
}

public struct ShopsSnapshot : IComponentData, IPersist
{
    public byte hasData;
    public FixedList512Bytes<ShopSnapshotEntry> shops;   // a dozen shops
}

// Who owns each shop the player can take over. Beside ShopsSnapshot, whose rows have no room to grow.
public struct PlayerShopSnapshotEntry
{
    public int spotId;
    public ShopOwner owner;
    public float customersDue;
}

public struct PlayerShopsSnapshot : IComponentData, IPersist
{
    public byte hasData;
    public FixedList128Bytes<PlayerShopSnapshotEntry> shops;
}
