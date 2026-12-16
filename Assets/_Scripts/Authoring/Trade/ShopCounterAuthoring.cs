using Unity.Entities;
using UnityEngine;

// Goes on a WorkPost beside its HeroPostAuthoring: the post's keeper sells over this counter (Shops_System.md). An empty shop has no
// HeroPostAuthoring: the player takes it over.
[RequireComponent(typeof(InteractionAuthoring))]
public class ShopCounterAuthoring : MonoBehaviour
{
    public ShopSO shop;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<ShopCounterAuthoring>
    {
        public override void Bake(ShopCounterAuthoring authoring)
        {
            DependsOn(authoring.shop);
            InteractionAuthoring workPost = GetComponent<InteractionAuthoring>();
            if (authoring.shop == null || workPost == null) return;

            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new ShopCounter
            {
                spotId = InteractionAuthoring.SpotIdFor(GetComponent<Transform>().position, workPost.actionType),
                shopName = authoring.shop.shopName,
                opensAtHour = authoring.shop.opensAtHour,
                closesAtHour = authoring.shop.closesAtHour,
                restockedOnWorldDay = -1,
                owner = authoring.shop.isToLet ? ShopOwner.ToLet : ShopOwner.Keeper,
                priceToTakeOver = authoring.shop.priceToTakeOver,
            });
            if (authoring.shop.isToLet)
            {
                DynamicBuffer<ZombiePrice> zombiePrices = AddBuffer<ZombiePrice>(entity);
                foreach (ShopSO.ZombiePriceRow row in authoring.shop.zombiePrices)
                    zombiePrices.Add(new ZombiePrice { unitType = row.unitType, priceInFullHealth = row.priceInFullHealth });
            }
            DynamicBuffer<TradeGoods> goodsRows = AddBuffer<TradeGoods>(entity);
            foreach (ShopSO.GoodsRow row in authoring.shop.goods)
            {
                goodsRows.Add(new TradeGoods
                {
                    resourceType = row.resourceType, amount = row.amount, priceToBuyOne = row.priceToBuyOne, pricePaidForOne = row.pricePaidForOne,
                });
            }
            DynamicBuffer<TradeGoodsStock> stockRows = AddBuffer<TradeGoodsStock>(entity);
            foreach (ShopSO.GoodsRow row in authoring.shop.goods)
            {
                stockRows.Add(new TradeGoodsStock
                {
                    resourceType = row.resourceType, amount = row.amount, priceToBuyOne = row.priceToBuyOne, pricePaidForOne = row.pricePaidForOne,
                });
            }
            AddComponent<ShopOpen>(entity);
            SetComponentEnabled<ShopOpen>(entity, false);
            AddBuffer<ShopRequest>(entity);
        }
    }
}
