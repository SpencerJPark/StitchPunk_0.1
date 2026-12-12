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
            string playerHealthReport = SetPlayerMaxHealthToThreeHearts();
            string gunReport = SetUpPlayerGuns();
            AssetDatabase.SaveAssets();
            return "attacks created " + created + ", updated " + updated + ", added to library " + addedToLibrary + "; " + breadReport
                + "; " + playerHealthReport + "; " + gunReport;
        }

        const string ItemFolder = "Assets/ScriptableObjects/Items";
        const string PistolPath = ItemFolder + "/Pistol.asset";
        const string BlunderbussPath = ItemFolder + "/Blunderbuss.asset";
        const string RiflePath = ItemFolder + "/Rifle.asset";

        struct PlayerGunSpec
        {
            public int magazineSize;
            public float reloadSeconds;
            public float playerFireCooldownSeconds;
            public int pelletCount;
            public float spreadHalfAngleDegrees;
            public ResourceType ammoResource;
            public DamageSource playerAttack;
            public float aimLinesStartHalfAngleDegrees;
            public float aimLinesCloseSeconds;
            public DamageSource powerShotAttack;
            public float powerShotMaxHalfAngleDegrees;
            public float playerProjectileRange;
        }

        static string SetUpPlayerGuns()
        {
            ItemSO pistol = AssetDatabase.LoadAssetAtPath<ItemSO>(PistolPath);
            if (pistol == null) return "Pistol.asset missing, guns skipped";

            bool blunderbussCreated = false;
            ItemSO blunderbuss = AssetDatabase.LoadAssetAtPath<ItemSO>(BlunderbussPath);
            if (blunderbuss == null)
            {
                if (!AssetDatabase.CopyAsset(PistolPath, BlunderbussPath)) return "Could not copy Pistol.asset to Blunderbuss.asset";
                blunderbuss = AssetDatabase.LoadAssetAtPath<ItemSO>(BlunderbussPath);
                blunderbussCreated = true;
            }
            if (blunderbuss.itemType != ItemType.Blunderbuss)
            {
                blunderbuss.itemType = ItemType.Blunderbuss;
                EditorUtility.SetDirty(blunderbuss);
            }

            bool addedToLibrary = false;
            ItemLibrarySO itemLibrary = AssetDatabase.LoadAssetAtPath<ItemLibrarySO>(ItemLibraryPath);
            if (itemLibrary != null && !itemLibrary.items.Contains(blunderbuss))
            {
                itemLibrary.items.Add(blunderbuss);
                EditorUtility.SetDirty(itemLibrary);
                addedToLibrary = true;
            }

            PlayerGunSpec pistolSpec = new PlayerGunSpec
            {
                magazineSize = 6, reloadSeconds = 0.9f, playerFireCooldownSeconds = 0.22f, pelletCount = 1,
                spreadHalfAngleDegrees = 0f, ammoResource = ResourceType.PistolRounds, playerAttack = DamageSource.PistolShot,
                playerProjectileRange = 25f,
            };
            PlayerGunSpec blunderbussSpec = new PlayerGunSpec
            {
                magazineSize = 1, reloadSeconds = 1.4f, playerFireCooldownSeconds = 0.5f, pelletCount = 7,
                spreadHalfAngleDegrees = 18f, ammoResource = ResourceType.BlunderbussShot, playerAttack = DamageSource.BlunderbussPellet,
                playerProjectileRange = 7f,
            };
            PlayerGunSpec rifleSpec = new PlayerGunSpec
            {
                magazineSize = 1, reloadSeconds = 1.6f, playerFireCooldownSeconds = 0.4f, pelletCount = 1,
                spreadHalfAngleDegrees = 0f, ammoResource = ResourceType.RifleRounds, playerAttack = DamageSource.RifleShot,
                aimLinesStartHalfAngleDegrees = 25f, aimLinesCloseSeconds = 0.9f, powerShotAttack = DamageSource.RiflePowerShot,
                powerShotMaxHalfAngleDegrees = 2f, playerProjectileRange = 25f,
            };

            int gunsChanged = 0;
            if (ApplyPlayerGunSpec(pistol, pistolSpec)) gunsChanged++;
            if (ApplyPlayerGunSpec(blunderbuss, blunderbussSpec)) gunsChanged++;
            ItemSO rifle = AssetDatabase.LoadAssetAtPath<ItemSO>(RiflePath);
            if (rifle != null && ApplyPlayerGunSpec(rifle, rifleSpec)) gunsChanged++;

            return "Blunderbuss " + (blunderbussCreated ? "created" : "existed") + (addedToLibrary ? ", added to item library" : "")
                + ", player gun fields changed on " + gunsChanged + " item(s)" + (rifle == null ? " (Rifle.asset missing)" : "");
        }

        static bool ApplyPlayerGunSpec(ItemSO item, PlayerGunSpec spec)
        {
            bool changed = item.magazineSize != spec.magazineSize
                || !Mathf.Approximately(item.reloadSeconds, spec.reloadSeconds)
                || !Mathf.Approximately(item.playerFireCooldownSeconds, spec.playerFireCooldownSeconds)
                || item.pelletCount != spec.pelletCount
                || !Mathf.Approximately(item.spreadHalfAngleDegrees, spec.spreadHalfAngleDegrees)
                || item.ammoResource != spec.ammoResource
                || item.playerAttack != spec.playerAttack
                || !Mathf.Approximately(item.aimLinesStartHalfAngleDegrees, spec.aimLinesStartHalfAngleDegrees)
                || !Mathf.Approximately(item.aimLinesCloseSeconds, spec.aimLinesCloseSeconds)
                || item.powerShotAttack != spec.powerShotAttack
                || !Mathf.Approximately(item.powerShotMaxHalfAngleDegrees, spec.powerShotMaxHalfAngleDegrees)
                || !Mathf.Approximately(item.playerProjectileRange, spec.playerProjectileRange);
            if (!changed) return false;
            item.magazineSize = spec.magazineSize;
            item.reloadSeconds = spec.reloadSeconds;
            item.playerFireCooldownSeconds = spec.playerFireCooldownSeconds;
            item.pelletCount = spec.pelletCount;
            item.spreadHalfAngleDegrees = spec.spreadHalfAngleDegrees;
            item.ammoResource = spec.ammoResource;
            item.playerAttack = spec.playerAttack;
            item.aimLinesStartHalfAngleDegrees = spec.aimLinesStartHalfAngleDegrees;
            item.aimLinesCloseSeconds = spec.aimLinesCloseSeconds;
            item.powerShotAttack = spec.powerShotAttack;
            item.powerShotMaxHalfAngleDegrees = spec.powerShotMaxHalfAngleDegrees;
            item.playerProjectileRange = spec.playerProjectileRange;
            EditorUtility.SetDirty(item);
            return true;
        }

        const string PlayerUnitPrefabPath = "Assets/Prefabs/Units/PlayerUnit.prefab";
        const int PlayerMaxHalfHearts = 6;

        // The player is placed in subscenes (never spawned), so the prefab's HealthAuthoring is what bakes;
        // the Player UnitSO is set too so any spawn-init or restore path stamps the same figure.
        static string SetPlayerMaxHealthToThreeHearts()
        {
            string prefabReport = SetPlayerPrefabHealthAuthoring();
            string unitSoReport = SetPlayerUnitSoMaxHealth();
            return prefabReport + ", " + unitSoReport;
        }

        static string SetPlayerPrefabHealthAuthoring()
        {
            GameObject prefabContents = PrefabUtility.LoadPrefabContents(PlayerUnitPrefabPath);
            if (prefabContents == null) return PlayerUnitPrefabPath + " missing";
            try
            {
                HealthAuthoring healthAuthoring = prefabContents.GetComponentInChildren<HealthAuthoring>(true);
                if (healthAuthoring == null) return "PlayerUnit has no HealthAuthoring";
                SerializedObject serializedHealth = new SerializedObject(healthAuthoring);
                SerializedProperty currentHealthProperty = serializedHealth.FindProperty(nameof(HealthAuthoring.healthAmount));
                SerializedProperty maxHealthProperty = serializedHealth.FindProperty(nameof(HealthAuthoring.healthAmountMax));
                bool alreadySet = currentHealthProperty.intValue == PlayerMaxHalfHearts
                    && maxHealthProperty.intValue == PlayerMaxHalfHearts;
                if (alreadySet) return "PlayerUnit health unchanged (" + PlayerMaxHalfHearts + ")";
                currentHealthProperty.intValue = PlayerMaxHalfHearts;
                maxHealthProperty.intValue = PlayerMaxHalfHearts;
                serializedHealth.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(prefabContents, PlayerUnitPrefabPath);
                return "PlayerUnit health set to " + PlayerMaxHalfHearts;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabContents);
            }
        }

        static string SetPlayerUnitSoMaxHealth()
        {
            string[] unitSoGuids = AssetDatabase.FindAssets("t:UnitSO");
            int updatedCount = 0;
            int playerUnitSoCount = 0;
            foreach (string unitSoGuid in unitSoGuids)
            {
                UnitSO unitSo = AssetDatabase.LoadAssetAtPath<UnitSO>(AssetDatabase.GUIDToAssetPath(unitSoGuid));
                if (unitSo == null || unitSo.unitType != UnitType.Player) continue;
                playerUnitSoCount++;
                if (unitSo.maxHealth == PlayerMaxHalfHearts) continue;
                SerializedObject serializedUnitSo = new SerializedObject(unitSo);
                serializedUnitSo.FindProperty(nameof(UnitSO.maxHealth)).intValue = PlayerMaxHalfHearts;
                serializedUnitSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(unitSo);
                updatedCount++;
            }
            return "Player UnitSO found " + playerUnitSoCount + ", maxHealth updated " + updatedCount;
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
