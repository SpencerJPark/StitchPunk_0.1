using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Tests
{
    public sealed class ShopPricesTests
    {
        // Shops_System.md SH-D3. Reads the real shops and the trader wagons, so a price changed in the Inspector is caught too.
        [Test]
        public void NothingCanBeBoughtSomewhereAndSoldElsewhereForAProfit()
        {
            Dictionary<ResourceType, int> lowestPriceToBuy = new Dictionary<ResourceType, int>();
            Dictionary<ResourceType, int> highestPricePaid = new Dictionary<ResourceType, int>();
            foreach (string shopGuid in AssetDatabase.FindAssets("t:ShopSO"))
            {
                foreach (ShopSO.GoodsRow row in AssetDatabase.LoadAssetAtPath<ShopSO>(AssetDatabase.GUIDToAssetPath(shopGuid)).goods)
                    Note(lowestPriceToBuy, highestPricePaid, row.resourceType, row.priceToBuyOne, row.pricePaidForOne);
            }
            int wagonRowCount = 0;
            foreach (string prefabGuid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Vehicles" }))
            {
                GameObject vehicle = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(prefabGuid));
                foreach (MonoBehaviour component in vehicle.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    // By name: this assembly does not reference the authoring one.
                    if (component == null || component.GetType().Name != "TravellingCaravanAuthoring") continue;
                    SerializedProperty cargoRows = new SerializedObject(component).FindProperty("cargo");
                    for (int rowIndex = 0; rowIndex < cargoRows.arraySize; rowIndex++)
                    {
                        SerializedProperty row = cargoRows.GetArrayElementAtIndex(rowIndex);
                        wagonRowCount++;
                        Note(lowestPriceToBuy, highestPricePaid, (ResourceType)row.FindPropertyRelative("resourceType").intValue,
                            row.FindPropertyRelative("priceToBuyOne").intValue, row.FindPropertyRelative("pricePaidForOne").intValue);
                    }
                }
            }

            Assert.That(lowestPriceToBuy, Is.Not.Empty);
            Assert.Greater(wagonRowCount, 0, "no wagon prices were read");
            foreach (KeyValuePair<ResourceType, int> paid in highestPricePaid)
            {
                if (lowestPriceToBuy.TryGetValue(paid.Key, out int priceToBuy))
                    Assert.Less(paid.Value, priceToBuy, paid.Key + " can be traded in a circle");
            }
        }

        private static void Note(
            Dictionary<ResourceType, int> lowestPriceToBuy, Dictionary<ResourceType, int> highestPricePaid, ResourceType resourceType, int priceToBuyOne, int pricePaidForOne)
        {
            if (priceToBuyOne > 0 && (!lowestPriceToBuy.TryGetValue(resourceType, out int lowest) || priceToBuyOne < lowest))
                lowestPriceToBuy[resourceType] = priceToBuyOne;
            if (pricePaidForOne > 0 && (!highestPricePaid.TryGetValue(resourceType, out int highest) || pricePaidForOne > highest))
                highestPricePaid[resourceType] = pricePaidForOne;
        }
    }
}
