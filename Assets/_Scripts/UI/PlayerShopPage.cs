using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

// What ShopUI shows at an empty shop and at the player's own (Shops_System.md SH-4, SH-5): take it over, put zombies up for sale and
// take them back, leave one in charge, empty the till. Every press is a ShopRequest; PlayerShopSystem does the work.
public sealed class PlayerShopPage
{
    private struct KindRow
    {
        public UnitType unitType;
        public int forSaleCount;
        public int nearbyCount;
        public int priceOfNext;
    }

    private readonly VisualElement list;
    private readonly Action<ShopRequest> request;
    private PlayerShopStock stock;

    public PlayerShopPage(EntityManager entityManager, VisualElement list, Action<ShopRequest> request)
    {
        stock = PlayerShopStock.Create(entityManager);
        this.list = list;
        this.request = request;
    }

    // Changes whenever something on the page would read differently.
    public uint Signature(EntityManager entityManager, Entity playerEntity, Entity counterEntity)
    {
        ShopCounter counter = entityManager.GetComponentData<ShopCounter>(counterEntity);
        uint signature = 23u + (uint)counter.owner * 7u + (uint)counter.server.Index * 131u;
        signature = signature * 31u + (uint)CoinsOf(entityManager, playerEntity);
        signature = signature * 31u + (uint)TillOf(entityManager, counterEntity);
        signature = signature * 31u + (uint)stock.MinderOf(entityManager, counter.spotId).Index;
        foreach (KindRow row in RowsFor(entityManager, counterEntity))
            signature = signature * 31u + (uint)row.unitType * 1009u + (uint)row.forSaleCount * 101u + (uint)row.nearbyCount * 11u + (uint)row.priceOfNext;
        return signature;
    }

    public void Build(EntityManager entityManager, Entity playerEntity, Entity counterEntity, float timeOfDay01, Label titleLabel, Label underTitleLabel)
    {
        ShopCounter counter = entityManager.GetComponentData<ShopCounter>(counterEntity);
        if (counter.owner == ShopOwner.ToLet)
        {
            titleLabel.text = "Empty shop";
            underTitleLabel.text = "Nobody works here. Take it over and sell your zombies from it. You have " + CoinsOf(entityManager, playerEntity) + " Currency.";
            bool canAfford = CoinsOf(entityManager, playerEntity) >= counter.priceToTakeOver;
            list.Add(MakeRequestButton(
                canAfford ? "Take over · " + counter.priceToTakeOver : "You need " + counter.priceToTakeOver, canAfford,
                new ShopRequest { kind = ShopRequestKind.TakeOver }));
            return;
        }

        titleLabel.text = "Your shop";
        underTitleLabel.text = ShopTalkLines.WhoServes(in counter, counter.server == playerEntity, timeOfDay01)
            + ". Customers come twice as often when you serve.";
        List<KindRow> rows = RowsFor(entityManager, counterEntity);
        int forSaleTotal = 0;
        foreach (KindRow row in rows) forSaleTotal += row.forSaleCount;
        bool hasAFreePlace = forSaleTotal < ConstGameData.Shops.MAXIMUM_ZOMBIES_FOR_SALE;
        foreach (KindRow row in rows) list.Add(BuildKindRow(row, hasAFreePlace));
        if (rows.Count == 0)
            list.Add(ShopUI.MakeLabel("Nothing for sale. Bring some zombies here and put them up.", 14, FontStyle.Italic, ShopUI.MutedInkColor));

        bool someoneIsInCharge = stock.MinderOf(entityManager, counter.spotId) != Entity.Null;
        NativeList<Entity> nearbyZombies = stock.NearbyArmy(entityManager, counterEntity);
        bool someoneIsNearby = nearbyZombies.Length > 0;
        nearbyZombies.Dispose();
        Button inChargeButton = someoneIsInCharge
            ? MakeRequestButton("Take your zombie off the counter", true, new ShopRequest { kind = ShopRequestKind.RelieveZombieInCharge })
            : MakeRequestButton(someoneIsNearby ? "Leave a zombie in charge" : "No zombie near to leave in charge", someoneIsNearby,
                new ShopRequest { kind = ShopRequestKind.LeaveZombieInCharge });
        inChargeButton.style.marginTop = 8f;
        list.Add(inChargeButton);

        int till = TillOf(entityManager, counterEntity);
        list.Add(MakeRequestButton(till > 0 ? "Empty the till · " + till : "The till is empty", till > 0, new ShopRequest { kind = ShopRequestKind.EmptyTill }));
    }

    private VisualElement BuildKindRow(KindRow row, bool hasAFreePlace)
    {
        VisualElement kindRow = new VisualElement();
        kindRow.style.flexDirection = FlexDirection.Row;
        kindRow.style.alignItems = Align.Center;
        kindRow.style.marginBottom = 4f;
        Label nameLabel = ShopUI.MakeLabel(
            TradeTextLookup.UnitLabel(row.unitType) + "  ×" + row.forSaleCount + " for sale   (near: " + row.nearbyCount + ")", 15, FontStyle.Normal, ShopUI.InkColor);
        nameLabel.style.flexGrow = 1f;
        kindRow.Add(nameLabel);

        Button putUpButton = MakeRequestButton(
            !hasAFreePlace ? "No place left" : row.nearbyCount > 0 ? "Put up · " + row.priceOfNext : "None near", hasAFreePlace && row.nearbyCount > 0,
            new ShopRequest { kind = ShopRequestKind.PutZombieUpForSale, unitType = row.unitType });
        Button takeBackButton = MakeRequestButton(
            "Take back", row.forSaleCount > 0, new ShopRequest { kind = ShopRequestKind.TakeZombieBack, unitType = row.unitType });
        foreach (Button button in new[] { putUpButton, takeBackButton })
        {
            button.style.flexGrow = 0f;
            button.style.width = 120f;
            kindRow.Add(button);
        }
        return kindRow;
    }

    // One row for every kind that stands for sale or is near enough to put up.
    private List<KindRow> RowsFor(EntityManager entityManager, Entity counterEntity)
    {
        List<KindRow> rows = new List<KindRow>();
        NativeList<Entity> forSale = stock.ForSaleAt(entityManager, entityManager.GetComponentData<ShopCounter>(counterEntity).spotId);
        NativeList<Entity> nearbyZombies = stock.NearbyArmy(entityManager, counterEntity);
        foreach (Entity zombie in forSale) CountIn(rows, entityManager.GetComponentData<UnitData>(zombie).unitType, 1, 0, 0);
        foreach (Entity zombie in nearbyZombies)
            CountIn(rows, entityManager.GetComponentData<UnitData>(zombie).unitType, 0, 1, PlayerShopStock.PriceOf(entityManager, counterEntity, zombie));
        forSale.Dispose();
        nearbyZombies.Dispose();
        rows.Sort((KindRow left, KindRow right) => left.unitType.CompareTo(right.unitType));
        return rows;
    }

    private static void CountIn(List<KindRow> rows, UnitType unitType, int forSale, int nearby, int price)
    {
        int rowIndex = rows.FindIndex((KindRow candidate) => candidate.unitType == unitType);
        KindRow row = rowIndex >= 0 ? rows[rowIndex] : new KindRow { unitType = unitType };
        row.forSaleCount += forSale;
        row.nearbyCount += nearby;
        // Nearest first, and the nearest is the one a press takes.
        if (row.priceOfNext == 0) row.priceOfNext = price;
        if (rowIndex >= 0) rows[rowIndex] = row;
        else rows.Add(row);
    }

    private Button MakeRequestButton(string text, bool isEnabled, ShopRequest pressed)
    {
        Button button = ShopUI.MakeButton(text, 34f, () => request(pressed));
        button.name = pressed.kind + " " + pressed.unitType;
        button.SetEnabled(isEnabled);
        return button;
    }

    private static int CoinsOf(EntityManager entityManager, Entity playerEntity)
    {
        return ResourceLedger.AmountAfterPendingChanges(entityManager, ResourceLedger.HolderOf(entityManager, playerEntity), ResourceType.Currency);
    }

    private static int TillOf(EntityManager entityManager, Entity counterEntity)
    {
        DynamicBuffer<TradeGoods> goodsRows = entityManager.GetBuffer<TradeGoods>(counterEntity, true);
        int tillRowIndex = ShopRules.TillRowOf(goodsRows);
        return tillRowIndex < 0 ? 0 : goodsRows[tillRowIndex].amount;
    }
}
