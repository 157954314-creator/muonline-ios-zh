#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Localization
{
    /// <summary>
    /// Centralized Simplified Chinese (zh-Hans) localization for MuMono game data and UI.
    /// </summary>
    public static class Loc
    {
        public static bool IsChinese { get; set; } = true;

        private const string ResourcePrefix = "Client.Main.Data.Localization.zh_Hans.";
        private const string ResourcePrefixDash = "Client.Main.Data.Localization.zh-Hans.";

        private static readonly Lazy<Dictionary<string, string>> _items = new(() => LoadEmbeddedDict("items.json"));
        private static readonly Lazy<Dictionary<string, string>> _skills = new(() => LoadEmbeddedDict("skills.json"));
        private static readonly Lazy<Dictionary<string, string>> _sets = new(() => LoadEmbeddedDict("sets.json"));
        private static readonly Lazy<Dictionary<string, string>> _npcs = new(() => LoadEmbeddedDict("npcs.json"));

        private static readonly Dictionary<string, string> _maps = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Lorencia"] = "勇者大陆",
            ["Dungeon"] = "地下城",
            ["Dungeon2"] = "地下城2层",
            ["Dungeon3"] = "地下城3层",
            ["Devias"] = "冰风谷",
            ["Devias2"] = "冰风谷2",
            ["Devias3"] = "冰风谷3",
            ["Devias4"] = "冰风谷4",
            ["Noria"] = "仙踪林",
            ["LostTower"] = "失落之塔",
            ["LostTower2"] = "失落之塔2层",
            ["LostTower3"] = "失落之塔3层",
            ["LostTower4"] = "失落之塔4层",
            ["LostTower5"] = "失落之塔5层",
            ["LostTower6"] = "失落之塔6层",
            ["LostTower7"] = "失落之塔7层",
            ["Arena"] = "古战场",
            ["Stadium"] = "古战场",
            ["Atlans"] = "亚特兰蒂斯",
            ["Atlans2"] = "亚特兰蒂斯2",
            ["Atlans3"] = "亚特兰蒂斯3",
            ["Tarkan"] = "死亡沙漠",
            ["Tarkan2"] = "死亡沙漠2",
            ["Icarus"] = "天空之城",
            ["Elbeland"] = "幻术园",
            ["Elbeland2"] = "幻术园2",
            ["Elbeland3"] = "幻术园3",
            ["Elveland"] = "幻术园",
            ["Elveland2"] = "幻术园2",
            ["Elveland3"] = "幻术园3",
            ["Aida"] = "幽暗森林",
            ["Aida1"] = "幽暗森林1",
            ["Aida2"] = "幽暗森林2",
            ["Crywolf"] = "狼魂要塞",
            ["CrywolfFortress"] = "狼魂要塞",
            ["Kanturu"] = "坎特鲁废墟",
            ["Kanturu1"] = "坎特鲁废墟1",
            ["Kanturu2"] = "坎特鲁废墟2",
            ["Kanturu3"] = "坎特鲁废墟3",
            ["KanturuRuin1"] = "坎特鲁废墟1",
            ["KanturuRuin2"] = "坎特鲁废墟2",
            ["KanturuRuin3"] = "坎特鲁废墟3",
            ["KanturuRuins1"] = "坎特鲁废墟1",
            ["KanturuRuins2"] = "坎特鲁废墟2",
            ["KanturuRuins3"] = "坎特鲁废墟3",
            ["KanturuRelic"] = "坎特鲁遗址",
            ["KanturuRelics"] = "坎特鲁遗址",
            ["KanturuRemain"] = "坎特鲁遗址",
            ["KanturuRuinIsland"] = "坎特鲁废墟岛",
            ["KanturuRuinsIsland"] = "坎特鲁废墟岛",
            ["SwampOfCalmness"] = "安宁池",
            ["PeaceSwamp"] = "安宁池",
            ["SwampOfPeace"] = "安宁池",
            ["Calmness"] = "安宁池",
            ["LaCleon"] = "冰霜之城",
            ["LaCleon2"] = "冰霜之城2",
            ["Raklion"] = "冰霜之城",
            ["Raklion2"] = "冰霜之城2",
            ["Vulcanus"] = "火山",
            ["Karutan1"] = "卡伦特1",
            ["Karutan2"] = "卡伦特2",
            ["LorenMarket"] = "罗兰市场",
            ["ValleyOfLoren"] = "罗兰峡谷",
            ["LorenDeep"] = "罗兰峡谷",
            ["LandOfTrials"] = "魔炼之地",
            ["BalgassBarracks"] = "巴卡斯兵营",
            ["BarracksOfBalgass"] = "巴卡斯兵营",
            ["Barracks"] = "巴卡斯兵营",
            ["BalgassRefuge"] = "巴卡斯休息室",
            ["RefugeOfBalgass"] = "巴卡斯休息室",
            ["Refuge"] = "巴卡斯休息室",
            ["BloodCastle"] = "血色城堡",
            ["DevilSquare"] = "恶魔广场",
            ["ChaosCastle"] = "赤色要塞",
            ["IllusionTemple"] = "幻影寺院",
            ["Kalima"] = "卡利玛",
            ["Kalima1"] = "卡利玛1",
            ["Kalima2"] = "卡利玛2",
            ["Kalima3"] = "卡利玛3",
            ["Kalima4"] = "卡利玛4",
            ["Kalima5"] = "卡利玛5",
            ["Kalima6"] = "卡利玛6",
            ["Kalima7"] = "卡利玛7",
            ["SantaVillage"] = "圣诞之地",
            ["SilentMap"] = "寂静之地",
            ["Acheron"] = "阿卡伦",
            ["Debenter"] = "德班泰尔",
            ["UrukMountain"] = "乌鲁克山脉",
            ["Nars"] = "纳尔斯",
            ["Ferea"] = "菲利亚",
            ["NixiesLake"] = "尼克西斯湖",
            ["SwampOfDarkness"] = "黑暗沼泽",
        };

        private static Dictionary<string, string> LoadEmbeddedDict(string fileName)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using var stream = asm.GetManifestResourceStream(ResourcePrefix + fileName)
                    ?? asm.GetManifestResourceStream(ResourcePrefixDash + fileName);
                if (stream == null)
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (dict != null)
                {
                    foreach (var kv in dict)
                        result[kv.Key] = kv.Value;
                }
                return result;
            }
            catch
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        public static string ItemName(byte group, short id, string fallback)
        {
            if (!IsChinese) return fallback;
            return _items.Value.TryGetValue($"{group}:{id}", out var zh) && !string.IsNullOrWhiteSpace(zh)
                ? zh
                : fallback;
        }

        public static string SkillName(int skillId, string fallback)
        {
            if (!IsChinese) return fallback;
            return _skills.Value.TryGetValue(skillId.ToString(), out var zh) && !string.IsNullOrWhiteSpace(zh)
                ? zh
                : fallback;
        }

        public static string SetName(int setIndex, string fallback)
        {
            if (!IsChinese) return fallback;
            return _sets.Value.TryGetValue(setIndex.ToString(), out var zh) && !string.IsNullOrWhiteSpace(zh)
                ? zh
                : fallback;
        }

        public static string NpcName(string englishName)
        {
            if (!IsChinese || string.IsNullOrWhiteSpace(englishName)) return englishName;
            return _npcs.Value.TryGetValue(englishName.Trim(), out var zh) && !string.IsNullOrWhiteSpace(zh)
                ? zh
                : englishName;
        }

        public static Dictionary<int, string> LoadGlobalTextOverrides()
        {
            var raw = LoadEmbeddedDict("globaltext.json");
            var map = new Dictionary<int, string>(raw.Count);
            foreach (var kv in raw)
            {
                if (int.TryParse(kv.Key, out int id) && !string.IsNullOrWhiteSpace(kv.Value))
                    map[id] = kv.Value;
            }
            return map;
        }

        public static string MapName(string name)
        {
            if (!IsChinese || string.IsNullOrWhiteSpace(name)) return name;
            var trimmed = name.Trim();
            if (_maps.TryGetValue(trimmed, out var zh))
                return zh;
            // Try removing spaces, underscores, and trailing punctuation (e.g. "Kanturu ruin 1", "Silent Map?")
            var compact = trimmed.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("?", string.Empty);
            if (_maps.TryGetValue(compact, out zh))
                return zh;

            // Numbered event maps: Blood Castle 1..8, Devil Square 1..7, Chaos Castle 1..7, Illusion Temple 1..6
            if (trimmed.StartsWith("Blood Castle", StringComparison.OrdinalIgnoreCase))
            {
                var suffix = trimmed.Substring("Blood Castle".Length).Trim().Replace("(Master Level)", "(大师)");
                return string.IsNullOrEmpty(suffix) ? "血色城堡" : $"血色城堡 {suffix}";
            }
            if (trimmed.StartsWith("Devil Square", StringComparison.OrdinalIgnoreCase))
            {
                var suffix = trimmed.Substring("Devil Square".Length).Trim().Replace("(Master Level)", "(大师)");
                return string.IsNullOrEmpty(suffix) ? "恶魔广场" : $"恶魔广场 {suffix}";
            }
            if (trimmed.StartsWith("Chaos Castle", StringComparison.OrdinalIgnoreCase))
            {
                var suffix = trimmed.Substring("Chaos Castle".Length).Trim().Replace("(Master Level)", "(大师)");
                return string.IsNullOrEmpty(suffix) ? "赤色要塞" : $"赤色要塞 {suffix}";
            }
            if (trimmed.StartsWith("Illusion Temple", StringComparison.OrdinalIgnoreCase))
            {
                var suffix = trimmed.Substring("Illusion Temple".Length).Trim().Replace("(Master Level)", "(大师)");
                return string.IsNullOrEmpty(suffix) ? "幻影寺院" : $"幻影寺院 {suffix}";
            }
            return name;
        }

        public static string ClassName(CharacterClassNumber cls)
        {
            if (!IsChinese) return cls.ToString();
            return cls switch
            {
                CharacterClassNumber.DarkWizard => "魔法师",
                CharacterClassNumber.SoulMaster => "魔导师",
                CharacterClassNumber.GrandMaster => "神导师",
                CharacterClassNumber.DarkKnight => "剑士",
                CharacterClassNumber.BladeKnight => "骑士",
                CharacterClassNumber.BladeMaster => "神骑士",
                CharacterClassNumber.FairyElf => "弓箭手",
                CharacterClassNumber.MuseElf => "圣射手",
                CharacterClassNumber.HighElf => "神射手",
                CharacterClassNumber.MagicGladiator => "魔剑士",
                CharacterClassNumber.DuelMaster => "剑圣",
                CharacterClassNumber.DarkLord => "圣导师",
                CharacterClassNumber.LordEmperor => "祭师",
                CharacterClassNumber.Summoner => "召唤术师",
                CharacterClassNumber.BloodySummoner => "血腥召唤师",
                CharacterClassNumber.DimensionMaster => "召唤导师",
                CharacterClassNumber.RageFighter => "格斗家",
                CharacterClassNumber.FistMaster => "格斗大师",
                _ => cls.ToString()
            };
        }

        private static readonly System.Text.RegularExpressions.Regex _rxStartsIn =
            new(@"^(.+?)\s+(?:will\s+)?(?:start|begin)s?\s+in\s+(\d+)\s+minute(?:\(s\)|s)?\.?!?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
        private static readonly System.Text.RegularExpressions.Regex _rxOpensIn =
            new(@"^(.+?)\s+(?:will\s+)?open(?:s)?\s+in\s+(\d+)\s+minute(?:\(s\)|s)?\.?!?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
        private static readonly System.Text.RegularExpressions.Regex _rxClosesIn =
            new(@"^(.+?)\s+(?:will\s+)?close(?:s)?\s+in\s+(\d+)\s+minute(?:\(s\)|s)?\.?!?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
        private static readonly System.Text.RegularExpressions.Regex _rxEnteredGame =
            new(@"^(.+?)\s+entered the game\.?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

        private static string TranslateEventName(string raw)
        {
            string s = (raw ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(s)) return s;
            string mapped = MapName(s);
            if (!string.Equals(mapped, s, StringComparison.Ordinal)) return mapped;

            s = System.Text.RegularExpressions.Regex.Replace(s, @"Blood Castle", "血色城堡", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Devil Square", "恶魔广场", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Chaos Castle", "赤色要塞", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Illusion Temple", "幻影寺院", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Golden\s+(?:Invasion|Monsters|Dragon)", "黄金部队入侵", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Red Dragon", "火龙王", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"White Wizard", "白色魔法师", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Skeleton King", "骷髅王", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Castle Siege", "罗兰攻城战", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Crywolf", "狼魂要塞", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"The Kanturu (?:Refinery )?Tower", "坎特鲁提炼之塔", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Kanturu Event", "坎特鲁遗址活动", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Happy Hour(?:\s+event)?", "欢乐时光双倍活动", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Lorencia", "勇者大陆", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Noria", "仙踪林", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Devias", "冰风谷", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Atlans", "亚特兰蒂斯", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Tarkan", "死亡沙漠", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Lost\s*Tower", "失落之塔", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            s = System.Text.RegularExpressions.Regex.Replace(s, @"Elbeland|Elvenland", "幻术园", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return s;
        }

        /// <summary>Translates OpenMU global event &amp; system notices into Chinese when Chinese UI is active.</summary>
        public static string TranslateServerMessage(string message)
        {
            if (!IsChinese || string.IsNullOrWhiteSpace(message))
                return message;

            string trimmed = message.Trim();

            var m = _rxStartsIn.Match(trimmed);
            if (m.Success)
                return $"【活动】{TranslateEventName(m.Groups[1].Value)} 将在 {m.Groups[2].Value} 分钟后开始！";

            m = _rxOpensIn.Match(trimmed);
            if (m.Success)
                return $"【活动】{TranslateEventName(m.Groups[1].Value)} 将在 {m.Groups[2].Value} 分钟后开放入场！";

            m = _rxClosesIn.Match(trimmed);
            if (m.Success)
                return $"【活动】{TranslateEventName(m.Groups[1].Value)} 将在 {m.Groups[2].Value} 分钟后关闭入口！";

            m = _rxEnteredGame.Match(trimmed);
            if (m.Success)
                return $"{m.Groups[1].Value} 进入了游戏。";

            if (trimmed.Contains("Happy Hour", StringComparison.OrdinalIgnoreCase))
            {
                if (trimmed.Contains("end", StringComparison.OrdinalIgnoreCase))
                    return "【活动】欢乐时光双倍活动已结束。";
                return "【活动】欢乐时光双倍活动已开启！";
            }
            if (trimmed.Contains("Golden", StringComparison.OrdinalIgnoreCase) &&
                (trimmed.Contains("invad", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("appear", StringComparison.OrdinalIgnoreCase)))
                return $"【黄金入侵】{TranslateEventName(trimmed)}";
            if (trimmed.Contains("White Wizard", StringComparison.OrdinalIgnoreCase) &&
                (trimmed.Contains("invad", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("appear", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("attack", StringComparison.OrdinalIgnoreCase)))
                return "【白魔法师入侵】白色魔法师率领兽人军团入侵了勇者大陆/仙踪林/冰风谷！";
            if (trimmed.Contains("Red Dragon", StringComparison.OrdinalIgnoreCase) &&
                (trimmed.Contains("invad", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("appear", StringComparison.OrdinalIgnoreCase)))
                return "【火龙王入侵】火龙王已降临奇迹大陆！";
            if (trimmed.Contains("Nightmare has been defeated", StringComparison.OrdinalIgnoreCase))
                return "【坎特鲁】梦魇已被击败！提炼之塔现已归你们所有！";
            if (trimmed.Contains("Kanturu Refinery Tower is conquered", StringComparison.OrdinalIgnoreCase))
                return "【坎特鲁】提炼之塔已被征服，现已对外开放！";
            if (trimmed.Contains("Kanturu Tower has closed", StringComparison.OrdinalIgnoreCase))
                return "【坎特鲁】提炼之塔已关闭。";
            if (trimmed.Contains("Kanturu Event has ended", StringComparison.OrdinalIgnoreCase))
                return "【坎特鲁】坎特鲁活动已结束，期待下次挑战！";
            if (trimmed.StartsWith("Phase 1 cleared", StringComparison.OrdinalIgnoreCase))
                return "【坎特鲁】第 1 阶段通关！第 2 阶段将在 2 分钟后开始...";
            if (trimmed.StartsWith("Phase 2 cleared", StringComparison.OrdinalIgnoreCase))
                return "【坎特鲁】第 2 阶段通关！第 3 阶段将在 2 分钟后开始...";
            if (trimmed.StartsWith("Welcome to", StringComparison.OrdinalIgnoreCase))
                return "欢迎来到奇迹 MU 公网服！";

            if (trimmed.Contains("Castle Siege", StringComparison.OrdinalIgnoreCase) &&
                trimmed.Contains("guild registration", StringComparison.OrdinalIgnoreCase))
            {
                if (trimmed.Contains("closed", StringComparison.OrdinalIgnoreCase))
                    return "【攻城战】罗兰攻城战战盟报名已结束。";
                return "【攻城战】罗兰攻城战战盟报名已开启！";
            }
            if (trimmed.EndsWith("has started!", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("has started.", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("has been started!", StringComparison.OrdinalIgnoreCase))
            {
                string evt = System.Text.RegularExpressions.Regex.Replace(trimmed, @"\s+has\s+(?:been\s+)?started[.!]*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return $"【活动】{TranslateEventName(evt)} 已正式开始！";
            }
            if (trimmed.EndsWith("is now open.", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("is now open!", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("has opened.", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("has opened!", StringComparison.OrdinalIgnoreCase))
            {
                string evt = System.Text.RegularExpressions.Regex.Replace(trimmed, @"\s+(?:entrance\s+)?(?:is\s+now\s+open|has\s+opened)[.!]*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return $"【活动】{TranslateEventName(evt)} 现已开放入场！";
            }
            if (trimmed.EndsWith("has closed.", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("has closed!", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("is closed.", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("is closed!", StringComparison.OrdinalIgnoreCase))
            {
                string evt = System.Text.RegularExpressions.Regex.Replace(trimmed, @"\s+(?:entrance\s+)?(?:has|is)\s+closed[.!]*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return $"【活动】{TranslateEventName(evt)} 入口已关闭！";
            }
            if (trimmed.EndsWith("has ended.", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("has ended!", StringComparison.OrdinalIgnoreCase))
            {
                string evt = System.Text.RegularExpressions.Regex.Replace(trimmed, @"\s+has\s+ended[.!]*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return $"【活动】{TranslateEventName(evt)} 已结束。";
            }

            // Fallback: translate any known event/map names embedded in the notice
            string replaced = TranslateEventName(trimmed);
            return replaced;
        }
    }
}
