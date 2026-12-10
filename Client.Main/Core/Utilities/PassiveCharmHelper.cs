#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;

namespace Client.Main.Core.Utilities
{
    public enum PassiveCharmStatus
    {
        None = 0,
        Active,
        DuplicateInBag,
        InactiveLocation,
        Expired
    }

    public readonly struct ActivePassiveCharm
    {
        public readonly short ItemId;
        public readonly byte Slot;
        public readonly byte IconEffectId;
        public readonly string BadgeText;
        public readonly string Name;
        public readonly string ShortTag;
        public readonly string DetailText;

        public ActivePassiveCharm(short itemId, byte slot, byte iconEffectId, string badgeText, string name, string shortTag, string detailText)
        {
            ItemId = itemId;
            Slot = slot;
            IconEffectId = iconEffectId;
            BadgeText = badgeText;
            Name = name;
            ShortTag = shortTag;
            DetailText = detailText;
        }
    }

    public readonly struct PassiveCharmSummary
    {
        public readonly IReadOnlyList<ActivePassiveCharm> ActiveCharms;
        public readonly HashSet<byte> ActiveSlots;
        public readonly int PhysicalDamageBonus;
        public readonly int MagicalDamageBonus;
        public readonly int DefenseBonus;
        public readonly int SpeedBonus;
        public readonly int MaxSdBonus;
        public readonly int MaxAgBonus;
        public readonly string CompactSummaryText;

        public PassiveCharmSummary(
            IReadOnlyList<ActivePassiveCharm> activeCharms,
            HashSet<byte> activeSlots,
            int physicalDamageBonus,
            int magicalDamageBonus,
            int defenseBonus,
            int speedBonus,
            int maxSdBonus,
            int maxAgBonus,
            string compactSummaryText)
        {
            ActiveCharms = activeCharms;
            ActiveSlots = activeSlots;
            PhysicalDamageBonus = physicalDamageBonus;
            MagicalDamageBonus = magicalDamageBonus;
            DefenseBonus = defenseBonus;
            SpeedBonus = speedBonus;
            MaxSdBonus = maxSdBonus;
            MaxAgBonus = maxAgBonus;
            CompactSummaryText = compactSummaryText;
        }

        public bool HasAny => ActiveCharms != null && ActiveCharms.Count > 0;
    }

    /// <summary>
    /// Single source of truth for the 7 Season 6 passive inventory charms/auras
    /// (Group 13: 104, 105, 128, 129, 130, 132, 134), matching OpenMU InventoryStorage.IsPassiveInventoryCharm.
    /// </summary>
    public static class PassiveCharmHelper
    {
        public const int FirstInventoryBagSlot = 12;
        public const int FirstPersonalStoreSlot = 204;

        public static bool IsPassiveCharm(int group, int id) =>
            group == 13 && id is 104 or 105 or 128 or 129 or 130 or 132 or 134;

        public static bool IsPassiveCharm(ItemDefinition? def) =>
            def != null && IsPassiveCharm(def.Group, def.Id);

        public static PassiveCharmSummary Analyze(CharacterState? state)
        {
            var emptySlots = new HashSet<byte>();
            if (state == null)
                return new PassiveCharmSummary(Array.Empty<ActivePassiveCharm>(), emptySlots, 0, 0, 0, 0, 0, 0, string.Empty);

            IReadOnlyDictionary<byte, byte[]> items;
            try
            {
                items = state.GetInventoryItems();
            }
            catch
            {
                return new PassiveCharmSummary(Array.Empty<ActivePassiveCharm>(), emptySlots, 0, 0, 0, 0, 0, 0, string.Empty);
            }

            if (items == null || items.Count == 0)
                return new PassiveCharmSummary(Array.Empty<ActivePassiveCharm>(), emptySlots, 0, 0, 0, 0, 0, 0, string.Empty);

            // Deterministic ascending slot order so the first valid copy of each charm ID is the active one.
            var sortedSlots = new List<byte>(items.Count);
            foreach (var key in items.Keys)
            {
                if (key >= FirstInventoryBagSlot && key < FirstPersonalStoreSlot)
                    sortedSlots.Add(key);
            }
            sortedSlots.Sort();

            bool zh = Localization.Loc.IsChinese;
            var seenIds = new HashSet<short>();
            var activeList = new List<ActivePassiveCharm>(4);
            var activeSlots = new HashSet<byte>();
            int phys = 0, magic = 0, def = 0, spd = 0, sd = 0, ag = 0;

            for (int i = 0; i < sortedSlots.Count; i++)
            {
                byte slot = sortedSlots[i];
                if (!items.TryGetValue(slot, out var data) || data == null || data.Length == 0)
                    continue;

                var itemDef = ItemDatabase.GetItemDefinition(data);
                if (itemDef == null || !IsPassiveCharm(itemDef.Group, itemDef.Id))
                    continue;

                if (ItemDatabase.GetItemDurability(data) <= 0)
                    continue;

                short id = (short)itemDef.Id;
                if (!seenIds.Add(id))
                    continue;

                activeSlots.Add(slot);
                switch (id)
                {
                    case 104:
                        ag += 100;
                        activeList.Add(new ActivePassiveCharm(id, slot, 7,
                            "AG",
                            zh ? "AG光环" : "AG Aura",
                            zh ? "AG光环(AG+100/回+5%)" : "AG+100/+5%",
                            zh ? "最大 AG +100 · AG 自动回复 +5%" : "Max AG +100, AG Recovery +5%"));
                        break;
                    case 105:
                        sd += 200;
                        activeList.Add(new ActivePassiveCharm(id, slot, 4,
                            "SD",
                            zh ? "SD光环" : "SD Aura",
                            zh ? "SD光环(SD+200/回+5%)" : "SD+200/+5%",
                            zh ? "最大 SD +200 · SD 自动回复 +5%" : "Max SD +200, SD Recovery +5%"));
                        break;
                    case 128:
                        phys += 30;
                        activeList.Add(new ActivePassiveCharm(id, slot, 46,
                            zh ? "攻" : "ATK",
                            zh ? "神鹰雕像" : "Hawk Figurine",
                            zh ? "神鹰(物攻+30)" : "Phys+30",
                            zh ? "物理攻击力 +30" : "Physical Attack +30"));
                        break;
                    case 129:
                        magic += 30;
                        activeList.Add(new ActivePassiveCharm(id, slot, 47,
                            zh ? "魔" : "WIZ",
                            zh ? "山羊雕像" : "Goat Figurine",
                            zh ? "山羊(魔攻+30)" : "Wiz+30",
                            zh ? "魔法攻击力 +30" : "Wizardry Damage +30"));
                        break;
                    case 130:
                        def += 30;
                        activeList.Add(new ActivePassiveCharm(id, slot, 45,
                            zh ? "防" : "DEF",
                            zh ? "橡树护符" : "Oak Charm",
                            zh ? "橡树(防+30)" : "Def+30",
                            zh ? "防御力 +30" : "Defense +30"));
                        break;
                    case 132:
                        def += 80;
                        activeList.Add(new ActivePassiveCharm(id, slot, 2,
                            zh ? "护" : "GD",
                            zh ? "黄金橡树护符" : "Golden Oak Charm",
                            zh ? "金橡(防+80/减伤5%)" : "Def+80/-5%Dmg",
                            zh ? "防御力 +80 · 受到伤害减少 5%" : "Defense +80, Damage Received -5%"));
                        break;
                    case 134:
                        spd += 5;
                        def += 20;
                        activeList.Add(new ActivePassiveCharm(id, slot, 44,
                            zh ? "速" : "SPD",
                            zh ? "旧马蹄铁" : "Worn Horseshoe",
                            zh ? "马蹄(速+5/防+20/掉钱+20%)" : "Spd+5/Def+20/Zen+20%",
                            zh ? "攻击速度 +5 · 防御力 +20 · 金币掉率 +20%" : "Speed +5, Defense +20, Zen +20%"));
                        break;
                }
            }

            string summary = string.Empty;
            if (activeList.Count > 0)
            {
                var tags = new string[activeList.Count];
                for (int i = 0; i < activeList.Count; i++)
                    tags[i] = activeList[i].ShortTag;
                summary = string.Join(" · ", tags);
            }

            return new PassiveCharmSummary(activeList, activeSlots, phys, magic, def, spd, sd, ag, summary);
        }

        public static PassiveCharmStatus GetStatus(CharacterState? state, int group, int id, int durability, bool isInInventory, byte? inventorySlot)
        {
            if (!IsPassiveCharm(group, id))
                return PassiveCharmStatus.None;

            if (durability <= 0)
                return PassiveCharmStatus.Expired;

            if (!isInInventory)
                return PassiveCharmStatus.InactiveLocation;

            if (state == null)
                return PassiveCharmStatus.Active;

            var summary = Analyze(state);
            if (inventorySlot.HasValue)
            {
                return summary.ActiveSlots.Contains(inventorySlot.Value)
                    ? PassiveCharmStatus.Active
                    : PassiveCharmStatus.DuplicateInBag;
            }

            return PassiveCharmStatus.Active;
        }
    }
}
