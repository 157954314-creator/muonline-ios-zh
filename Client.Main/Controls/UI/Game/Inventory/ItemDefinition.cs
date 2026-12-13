using System.Collections.Generic;

namespace Client.Main.Controls.UI.Game.Inventory
{
    public class ItemDefinition
    {
        // Group 14 upgrade jewels: Bless (13), Soul (14), Life (16), Harmony (42), Lower/Higher Refining Stone (43, 44), Jewel of Luck (53).
        private static readonly HashSet<int> s_upgradeJewelIds = new() { 13, 14, 16, 42, 43, 44, 53 };
        // Group 14 direct-use X-Shop / Beta consumables (right-click / tap Use in inventory, not Q/W/E quick slots):
        // Level-Up Card +10 (58), Buff scrolls (72..77, 97, 98), Scroll of Oblivion (140), Magic Backpack (162), Vault Expansion (163), Offline Hang Scroll (210).
        private static readonly HashSet<int> s_directUseConsumablePotionIds = new()
        {
            58, 72, 73, 74, 75, 76, 77, 97, 98, 140, 162, 163, 210
        };
        private static readonly HashSet<int> s_quickSlotConsumablePotionIds = new()
        {
            // SourceMain5.2 reference: CanRegisterItemHotKey (ITEM_POTION + id)
            0,   // Apple
            1,   // Small Healing Potion
            2,   // Medium Healing Potion
            3,   // Large Healing Potion
            4,   // Small Mana Potion
            5,   // Medium Mana Potion
            6,   // Large Mana Potion
            7,   // Siege Potion
            8,   // Antidote
            9,   // Ale
            10,  // Town Portal Scroll
            20,  // Remedy of Love
            35,  // Small Shield Potion
            36,  // Medium Shield Potion
            37,  // Large Shield Potion
            38,  // Small Complex Potion
            39,  // Medium Complex Potion
            40,  // Large Complex Potion
            46,  // Jack O'Lantern Blessings
            47,  // Jack O'Lantern Wrath
            48,  // Jack O'Lantern Cry
            49,  // Jack O'Lantern Food
            50,  // Jack O'Lantern Drink
            70,  // Elite HP potion (custom/event)
            71,  // Elite MP potion (custom/event)
            78,  // Secret Potion 1
            79,  // Secret Potion 2
            80,  // Secret Potion 3
            81,  // Secret Potion 4
            82,  // Secret Potion 5
            85,  // Cherry Blossom Wine
            86,  // Cherry Blossom Rice Cake
            87,  // Cherry Blossom Flower Petal
            94,  // Elite extra HP potion (custom/event)
            133, // Elite SD potion (custom/event)
        };
        private static readonly HashSet<int> s_skillLearningWingItemIds = new()
        {
            // SourceMain5.2 reference: NewUIMyInventory::TryConsumeItem
            // ITEM_WING + [7..14], [16..24], 35, 44, 45, 46, 47, 48
            7, 8, 9, 10, 11, 12, 13, 14,
            16, 17, 18, 19, 20, 21, 22, 23, 24,
            35,
            44, 45, 46, 47, 48,
        };
        public int Id { get; set; } // Unique ID of the item type (e.g., from Item.bmd)
        public string Name { get; set; }
        public int Width { get; set; }  // Width in slots
        public int Height { get; set; } // Height in slots
        public string TexturePath { get; set; } // Path to the item's texture/model

        // Additional stats loaded from items.json for richer tooltips
        public int DamageMin { get; set; }
        public int DamageMax { get; set; }
        public int MagicPower { get; set; }  // Wizard damage for staffs
        public int AttackSpeed { get; set; }
        public int Defense { get; set; }
        public int DefenseRate { get; set; }
        public int BaseDurability { get; set; }
        public int MagicDurability { get; set; }  // Max durability for staffs (uses MagicDur instead of Durability)
        public int WalkSpeed { get; set; }
        public int RequiredStrength { get; set; }
        public int RequiredDexterity { get; set; }
        public int RequiredEnergy { get; set; }
        public int RequiredLevel { get; set; }
        public bool TwoHanded { get; set; }
        public int Group { get; set; }
        public bool IsExpensive { get; set; }
        public bool CanSellToNpc { get; set; }
        public int Money { get; set; } // Base buy price (iZen) from Item.bmd, can be 0
        public int ItemValue { get; set; } // Legacy value fallback if Money is missing
        public int DropLevel { get; set; } // Drop level from BMD, used as a proxy for price curve

        // Additional raw ITEM_ATTRIBUTE fields (SourceMain5.2 _struct.h) used by the item tooltip port.
        public int EquipSlot { get; set; } = -1;     // Slot from item.bmd (0..11 for equippable, -1 otherwise)
        public int SkillIndex { get; set; }          // m_wSkillIndex
        public int MagicDefense { get; set; }        // MagicDefense (item.bmd MagicResistance)
        public int RequiredVitality { get; set; }    // RequireVitality
        public int RequiredCommand { get; set; }     // RequireCharisma
        public int SetAttribute { get; set; }        // AttType (ancient stamina option type)
        /// <summary>RequireClass[MAX_CLASS]: 0 = no, 1..3 = required class step (DW, DK, FE, MG, DL, SU, RF).</summary>
        public byte[] RequireClass { get; set; } = new byte[7];
        /// <summary>Resistance[MAX_RESISTANCE] (ice, poison, lightning, fire, earth, wind, water).</summary>
        public byte[] Resistance { get; set; } = new byte[7];

        // Classes which can equip this item
        public List<string> AllowedClasses { get; set; } = new();

        public ItemDefinition(int id, string name, int width, int height, string texturePath = null)
        {
            Id = id;
            Name = name;
            Width = width;
            Height = height;
            TexturePath = texturePath;
        }

        /// <summary>
        /// Checks if this item is consumable (potions, scrolls, etc.).
        /// </summary>
        public bool IsConsumable()
        {
            return IsQuickSlotConsumable()
                || (Group == 14 && s_directUseConsumablePotionIds.Contains(Id))
                || IsSkillLearningConsumable()
                || (Group == 13 && Id == 15);
        }

        /// <summary>
        /// Checks if this item can be assigned to Q/W/E quick slots.
        /// Reference: SourceMain5.2 CanRegisterItemHotKey.
        /// </summary>
        public bool IsQuickSlotConsumable()
        {
            return Group == 14 && s_quickSlotConsumablePotionIds.Contains(Id);
        }

        /// <summary>
        /// Checks if this item is consumed on right-click for skill learning/use,
        /// but should not be assignable to Q/W/E.
        /// Reference: SourceMain5.2 NewUIMyInventory::TryConsumeItem.
        /// </summary>
        public bool IsSkillLearningConsumable()
        {
            // ITEM_ETC group (15): skill scrolls / parchments.
            if (Group == 15)
            {
                return true;
            }

            // ITEM_WING group (12): skill orbs / books / crystals used via right-click.
            return Group == 12 && s_skillLearningWingItemIds.Contains(Id);
        }

        /// <summary>
        /// Determines if the item is a jewel (non-consumable items in group 14/12).
        /// Jewels should not show "Right-click to use" even though they're in consumable groups.
        /// </summary>
        public bool IsJewel()
        {
            // Group 14 jewels: Bless (13), Soul (14), Life (16), Creation (22), Guardian (31), Harmony (42), Refining Stones (43/44), Jewel of Luck (53).
            // Group 12 jewels: Chaos (15).
            if (Group == 14 && (Id == 13 || Id == 14 || Id == 16 || Id == 22 || Id == 31 || Id == 42 || Id == 43 || Id == 44 || Id == 53))
                return true;
            if (Group == 12 && Id == 15)
                return true;
            return false;
        }

        /// <summary>
        /// Determines whether this item can be equipped into an equipment slot (0..11).
        /// </summary>
        public bool IsEquippable()
        {
            if (IsConsumable() || IsJewel())
                return false;
            return EquipSlot >= 0 && EquipSlot <= 11;
        }

        /// <summary>
        /// Resolves the Season 6 skill ID learned when consuming this scroll/orb/parchment,
        /// returning 0 if unknown or not a skill-learning item.
        /// </summary>
        public int GetLearnableSkillId(int itemLevel = 0)
        {
            if (!IsSkillLearningConsumable())
                return 0;

            if (Group == 15)
            {
                int mapped = Id switch
                {
                    0 => 1,    // Poison
                    1 => 2,    // Meteorite
                    2 => 3,    // Lightning (掌心雷)
                    3 => 4,    // Fire Ball
                    4 => 5,    // Flame
                    5 => 6,    // Teleport
                    6 => 7,    // Ice
                    7 => 8,    // Twister
                    8 => 9,    // Evil Spirit
                    9 => 10,   // Hellfire
                    10 => 11,  // Power Wave
                    11 => 12,  // Aqua Beam
                    12 => 13,  // Cometfall
                    13 => 14,  // Inferno
                    14 => 15,  // Teleport Ally
                    15 => 16,  // Soul Barrier
                    16 => 38,  // Decay
                    17 => 39,  // Ice Storm
                    18 => 40,  // Nova
                    19 => 215, // Chain Lightning
                    20 => 214, // Drain Life
                    21 => 230, // Lightning Shock
                    22 => 217, // Damage Reflection
                    23 => 218, // Berserker
                    24 => 219, // Sleep
                    26 => 221, // Weakness
                    27 => 222, // Innovation
                    28 => 233, // Wizardry Enhance
                    29 => 237, // Gigantic Storm
                    30 => 262, // Chain Drive
                    31 => 263, // Dark Side
                    32 => 264, // Dragon Roar
                    33 => 265, // Dragon Slasher
                    34 => 266, // Ignore Defense
                    35 => 267, // Increase Health
                    36 => 268, // Increase Block
                    _ => 0,
                };
                if (mapped > 0)
                    return mapped;
            }
            else if (Group == 12)
            {
                if (Id == 11)
                    return 30 + System.Math.Clamp(itemLevel, 0, 6); // Elf Summoning Orbs (30..36)

                int mapped = Id switch
                {
                    7 => 41,   // Twisting Slash
                    8 => 26,   // Heal
                    9 => 27,   // Greater Defense
                    10 => 28,  // Greater Damage
                    12 => 42,  // Rageful Blow
                    13 => 47,  // Impale
                    14 => 48,  // Swell Life
                    16 => 55,  // Fire Slash
                    17 => 52,  // Penetration
                    18 => 51,  // Ice Arrow
                    19 => 43,  // Death Stab
                    21 => 61,  // Fire Burst
                    22 => 63,  // Summon
                    23 => 64,  // Increase Critical Damage
                    24 => 65,  // Electric Spike
                    35 => 78,  // Fire Scream
                    44 => 232, // Strike of Destruction
                    45 => 235, // Multi-Shot
                    46 => 234, // Recovery
                    47 => 236, // Flame Strike
                    48 => 238, // Chaotic Diseier
                    _ => 0,
                };
                if (mapped > 0)
                    return mapped;
            }

            return SkillIndex > 0 ? SkillIndex : 0;
        }

        /// <summary>
        /// Determines if the item is a crafting jewel used at NPCs (Chaos, Creation, Guardian) rather than direct drag-upgrade.
        /// </summary>
        public bool IsCraftingJewel()
        {
            return (Group == 12 && Id == 15) || (Group == 14 && (Id == 22 || Id == 31));
        }

        /// <summary>
        /// Determines if the item is an upgrade jewel (Bless, Soul, Life, Harmony, Lower/Higher Refining Stone).
        /// </summary>
        public bool IsUpgradeJewel()
        {
            return Group == 14 && s_upgradeJewelIds.Contains(Id);
        }
    }
}
