using Unity.Entities;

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
}
