using System;
using System.Collections.Generic;
using UnityEngine;

// What a shopkeeper's shop sells and when it is open (Shops_System.md). The keeper's own working hours are their role's schedule.
[CreateAssetMenu(menuName = "Stitch Punk/Trade/Shop")]
public class ShopSO : ScriptableObject
{
    [Serializable]
    public struct GoodsRow
    {
        public ResourceType resourceType;
        [Tooltip("How many are on the shelf each morning. For Currency: what the keeper can spend that day.")]
        public int amount;
        [Tooltip("What the player pays for one. 0 = not for sale.")]
        public int priceToBuyOne;
        [Tooltip("What the keeper pays the player for one. 0 = they do not buy it. Must stay below every price anyone sells it for.")]
        public int pricePaidForOne;
    }

    [Tooltip("As it follows the keeper's name: general store")]
    public string shopName = "general store";
    [Range(0f, 24f)] public float opensAtHour = 7f;
    [Range(0f, 24f)] public float closesAtHour = 19f;
    [Tooltip("At most eight rows: a save holds that many.")]
    public List<GoodsRow> goods = new List<GoodsRow>();
}
