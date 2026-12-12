#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Stitch Punk > Content > Player Combat > Create Attack And Item Assets (PlayerCombat_System.md T1.7). Idempotent.
    // AttackLibrarySO is an explicit list keyed by each AttackSO's own damageSource (not by list position), so assets are appended.
    public static class PlayerCombatAssetSetup
    {
        const string AttackFolder = "Assets/ScriptableObjects/Attacks";
        const string AttackLibraryPath = AttackFolder + "/_AttackLibrary.asset";
        const string BreadPath = "Assets/ScriptableObjects/Items/Bread.asset";
        const string ItemLibraryPath = "Assets/ScriptableObjects/Items/_ItemLibrary.asset";

        struct AttackSpec
        {
            public DamageSource damageSource;
            public int damageAmount;
            public float hitPushDistance;
            public string templateName;
        }

        static readonly AttackSpec[] AttackSpecs =
        {
            new AttackSpec { damageSource = DamageSource.SwordCombo1, damageAmount = 20, hitPushDistance = 0.25f, templateName = "Slash" },
            new AttackSpec { damageSource = DamageSource.SwordCombo2, damageAmount = 20, hitPushDistance = 0.25f, templateName = "Slash" },
            new AttackSpec { damageSource = DamageSource.SwordCombo3, damageAmount = 35, hitPushDistance = 0.45f, templateName = "Slash" },
            new AttackSpec { damageSource = DamageSource.SwordHeavy, damageAmount = 50, hitPushDistance = 0.7f, templateName = "Slash" },
            new AttackSpec { damageSource = DamageSource.PistolShot, damageAmount = 20, hitPushDistance = 0.4f, templateName = "ShootOneHand" },
            new AttackSpec { damageSource = DamageSource.BlunderbussPellet, damageAmount = 12, hitPushDistance = 0.2f, templateName = "ShootOneHand" },
            new AttackSpec { damageSource = DamageSource.RifleShot, damageAmount = 40, hitPushDistance = 0.4f, templateName = "ShootTwoHand" },
            new AttackSpec { damageSource = DamageSource.RiflePowerShot, damageAmount = 100, hitPushDistance = 0.4f, templateName = "ShootTwoHand" },
        };

        [MenuItem("Stitch Punk/Content/Player Combat/Create Attack And Item Assets")]
        static void CreateFromMenu()
        {
            Debug.Log("[PlayerCombat] " + CreateAttackAndItemAssets());
        }

        public static string CreateAttackAndItemAssets()
        {
            AttackLibrarySO attackLibrary = AssetDatabase.LoadAssetAtPath<AttackLibrarySO>(AttackLibraryPath);
            if (attackLibrary == null) return "Refused: " + AttackLibraryPath + " is missing.";

            int created = 0;
            int updated = 0;
            int addedToLibrary = 0;
            foreach (AttackSpec spec in AttackSpecs)
            {
                string assetPath = AttackFolder + "/" + spec.damageSource + ".asset";
                AttackSO attack = AssetDatabase.LoadAssetAtPath<AttackSO>(assetPath);
                if (attack == null)
                {
                    AttackSO template = AssetDatabase.LoadAssetAtPath<AttackSO>(AttackFolder + "/" + spec.templateName + ".asset");
                    if (template == null) return "Refused: template " + spec.templateName + " is missing.";
                    attack = Object.Instantiate(template);
                    attack.name = spec.damageSource.ToString();
                    AssetDatabase.CreateAsset(attack, assetPath);
                    created++;
                }

                bool changed = attack.damageSource != spec.damageSource
                    || attack.damageAmount != spec.damageAmount
                    || !Mathf.Approximately(attack.hitPushDistance, spec.hitPushDistance)
                    || attack.unparryable;
                attack.damageSource = spec.damageSource;
                attack.damageAmount = spec.damageAmount;
                attack.hitPushDistance = spec.hitPushDistance;
                attack.unparryable = false;
                if (changed)
                {
                    EditorUtility.SetDirty(attack);
                    updated++;
                }

                if (!attackLibrary.attacks.Contains(attack))
                {
                    attackLibrary.attacks.Add(attack);
                    addedToLibrary++;
                }
            }
            if (addedToLibrary > 0) EditorUtility.SetDirty(attackLibrary);

            string breadReport = UpdateBread();
            AssetDatabase.SaveAssets();
            return "attacks created " + created + ", updated " + updated + ", added to library " + addedToLibrary + "; " + breadReport;
        }

        static string UpdateBread()
        {
            ItemSO bread = AssetDatabase.LoadAssetAtPath<ItemSO>(BreadPath);
            if (bread == null) return "Bread.asset missing";
            bool changed = bread.itemType != ItemType.Bread || bread.category != ItemCategory.Consumable
                || bread.consumeEffect != EffectType.Healing;
            bread.itemType = ItemType.Bread;
            bread.category = ItemCategory.Consumable;
            bread.consumeEffect = EffectType.Healing;
            if (changed) EditorUtility.SetDirty(bread);

            ItemLibrarySO itemLibrary = AssetDatabase.LoadAssetAtPath<ItemLibrarySO>(ItemLibraryPath);
            bool addedToLibrary = false;
            if (itemLibrary != null && !itemLibrary.items.Contains(bread))
            {
                itemLibrary.items.Add(bread);
                EditorUtility.SetDirty(itemLibrary);
                addedToLibrary = true;
            }
            return "Bread " + (changed ? "updated" : "unchanged") + (addedToLibrary ? ", added to item library" : "");
        }
    }
}
#endif
