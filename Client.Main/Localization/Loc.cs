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
        private static readonly Lazy<Dictionary<string, string>> _npcIds = new(() => LoadEmbeddedDict("npc_ids.json"));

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

        public static string SkillDescription(int skillId)
        {
            if (!IsChinese) return string.Empty;
            return skillId switch
            {
                // 法师 / 魔剑通用魔法
                1 => "向目标施放毒咒，造成伤害并附加持续中毒效果。",
                2 => "召唤陨石砸向单个目标，造成较高的单体魔法伤害。",
                3 => "释放强力雷电打击单体目标，并有一定几率击退目标。",
                4 => "向敌人发射炙热火球，低消耗的远程单体攻击魔法。",
                5 => "在目标位置燃起火柱，对小范围内敌人造成持续火焰伤害。",
                6 => "瞬间传送至指定坐标点，可快速走位躲避攻击。",
                7 => "用寒冰攻击单体目标，并降低其移动与攻击速度。",
                8 => "向前方释放龙卷风，对路径上的多个敌人造成范围伤害。",
                9 => "召唤多条黑龙席卷周围大范围敌人，法师/法魔核心刷怪群攻。",
                10 => "跃起引爆自身周围烈焰，对近身范围敌人造成高额火焰伤害。",
                11 => "向前方发射魔法能量波，低耗蓝、射程远的基础远程法术。",
                12 => "向前方发射穿透水柱，对直线路径上的所有敌人造成伤害。",
                13 => "在目标区域降下爆炎天火，对范围内敌人造成魔法伤害。",
                14 => "在自身周围引发环形烈焰爆炸，大范围高伤火焰群攻。",
                15 => "将指定队友瞬间传送到自己身边（需组队）。",
                16 => "为自身或队友施加魔法护盾，按百分比吸收受到的伤害。",
                17 => "发射基础魔法能量球攻击单个目标，消耗极低。",

                // 通用武器技能 / 剑士技能
                18 => "举盾进入防御姿态，大幅降低受到的伤害（盾牌自带技能）。",
                19 => "跃起劈砍目标，造成强力近战伤害（武器自带技能）。",
                20 => "快速突刺前方敌人并小幅前冲（武器自带技能）。",
                21 => "自下而上挑击敌人造成物理伤害（武器自带技能）。",
                22 => "旋转武器重击目标并贴近敌人（武器自带技能，可用于剑士连击）。",
                23 => "交叉挥斩形成十字剑气攻击敌人（武器自带技能）。",
                41 => "挥舞武器高速旋转攻击周围所有敌人，剑士/力魔核心群攻技能。",
                42 => "重击地面引发裂地冲击波，对周围大范围敌人造成物理伤害。",
                43 => "蓄力凝聚风之力直刺目标并波及周围，剑士高伤爆发技能。",
                44 => "【攻城战限定】仅可在罗兰峡谷使用：蓄力向目标发出半月形剑气斩击，造成高额近战伤害并击退敌人。",
                47 => "骑乘彩云兽/炎狼兽时向前方连续突刺攻击敌人。",
                48 => "战吼提升自身及附近队友的最大生命值上限。",
                49 => "炎狼兽/彩云兽喷吐火焰波攻击前方目标。",
                232 => "将寒冰剑气劈向地面，对前方范围敌人造成高伤并减速。",

                // 弓箭手技能
                24 => "同时射出多支箭矢扇形覆盖前方敌人，弓手常用刷怪技能。",
                26 => "恢复自身或指定队友的生命值，智力越高回复量越大。",
                27 => "为自身或队友施加防御强化祝福，显著提高防御力。",
                28 => "为自身或队友施加攻击强化祝福，显著提高攻击力。",
                30 => "召唤哥布林协助作战。",
                31 => "召唤石巨人协助作战。",
                32 => "召唤暗杀者协助作战。",
                33 => "召唤雪人王协助作战。",
                34 => "召唤暗黑骑士协助作战。",
                35 => "召唤巴里协助作战。",
                36 => "召唤黄金斗士协助作战。",
                46 => "【攻城战限定】仅可在罗兰峡谷使用：向天空射出箭矢召唤星辰坠落打击目标，弓箭手攻城战强力技能。",
                51 => "射出寒冰之箭攻击单体目标并短暂冰冻敌人。",
                52 => "蓄力射出强力穿透箭，贯穿直线上所有敌人。",
                77 => "一段时间内射击不消耗箭矢并略微提升伤害。",
                234 => "解除并恢复自身或队友的 SD 护盾值。",
                235 => "向大扇形区域同时射出五支箭矢，强力大范围清怪技能。",

                // 高级法师技能
                38 => "在指定区域降下毒炎风暴，造成范围毒属性伤害。",
                39 => "在指定区域降下暴风雪，造成范围冰霜伤害并减速敌人。",
                40 => "持续蓄力后引爆星辰之力，对周围大范围敌人造成毁灭性伤害。",
                45 => "【攻城战限定】仅可在罗兰峡谷使用：凝聚魔力向目标投掷旋转光刃，造成高额单体魔法伤害。",
                233 => "强化魔法攻击力，提升最小魔法伤害输出。",

                // 魔剑士专属技能
                55 => "挥出燃烧火焰的剑气横扫前方敌人，并降低目标防御力（消耗 AG）。",
                56 => "挥动双手魔剑向扇形前方斩出数道半月剑气，力魔核心远程群攻（武器自带）。",
                57 => "挥舞魔剑释放高速旋转风刃打击敌人，力魔单体高伤技能。",
                73 => "【攻城战限定】仅可在罗兰峡谷使用：凝聚魔力向敌人发射穿透光束，法魔高伤单体魔法技能。",
                236 => "爆发炽热火焰劈砍前方范围敌人，力魔高爆发群攻技能。",
                237 => "在周围大范围降下雷电风暴持续轰击敌人，法魔强力刷怪群攻。",

                // 圣导师技能
                60 => "向前方释放强力冲击波打击单个目标，圣导师基础攻击技能。",
                61 => "召唤烈焰锁链轰击目标并向周围溅射，圣导师核心刷怪技能。",
                62 => "骑乘黑王马践踏地面引发大范围地震并击退周围敌人。",
                63 => "将所有同地图队友直接召唤至自己身边。",
                64 => "为自身及队友提升幸运一击伤害。",
                65 => "向前方释放电光冲击波攻击直线上多个敌人。",
                66 => "发射加强版冲击波远程打击目标（武器自带技能）。",
                74 => "【攻城战限定】仅可在罗兰峡谷使用：召唤神圣烈焰轰击单个目标，造成极高的单体伤害。",
                78 => "释放烈焰冲击波轰击前方目标并引发连锁爆炸，圣导师主力群攻。",
                238 => "召唤暗黑能量冲击前方扇形区域，造成高频范围伤害。",

                // 召唤术师技能
                214 => "吸取目标生命值并转化为自身血量，续航核心技能。",
                215 => "释放可在多个敌人之间弹射的强力闪电链。",
                217 => "为自身或队友施加反伤护盾，反弹部分受到的伤害。",
                218 => "进入狂暴状态，大幅提升魔法攻击力但略微降低防御与生命。",
                219 => "使目标陷入昏睡状态，受击后苏醒。",
                221 => "在目标区域布置虚弱阵，降低范围内敌人攻击力。",
                222 => "在目标区域布置破御阵，降低范围内敌人防御力。",
                223 => "召唤烈光斩击前方目标并附加出血效果。",
                224 => "召唤亡灵向指定区域发起范围冲击。",
                225 => "污染大范围地面，对区域内敌人造成伤害并减速。",
                230 => "释放大范围雷电冲击波，召唤术师核心刷怪群攻技能。",

                // 格斗家技能
                260 => "挥出斗神重拳打击目标并降低目标防御力。",
                261 => "重击地面掀起冲击波打击目标并降低防御。",
                262 => "高速连续重拳打击目标并减速敌人。",
                263 => "瞬间锁定周围多个目标发动高速幻影连击，格斗核心刷怪技能。",
                264 => "释放青龙咆哮震击周围大范围敌人。",
                265 => "发射强力气功波穿透打击单体目标。",
                266 => "增益状态：提升无视敌人防御的触发几率。",
                267 => "增益状态：提升自身及队友的最大生命值与体力。",
                268 => "增益状态：提升自身及队友的防御成功率。",
                269 => "高速冲锋突进撞击前方目标，造成强力物理伤害。",
                270 => "释放凤凰冲击波攻击前方目标。",

                // 宠物技能
                76 => "炎狼兽专属技能：发射大范围等离子风暴轰击前方敌人。",

                // 攻城战限定技能（仅限罗兰峡谷使用）
                67 or 68 or 69 or 70 or 71 or 72 =>
                    "【攻城战限定】仅可在罗兰峡谷攻城战地图释放，普通练级地图无法使用（挂机已自动忽略此技能）。",

                // 大师强化技能通用说明
                >= 300 => "大师天赋强化后的进阶技能，具备更高的伤害或附加效果。",
                _ => "职业主动技能，消耗魔法或 AG 对目标施放。"
            };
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

        public static string NpcName(ushort typeId, string englishName)
        {
            if (!IsChinese) return englishName;
            if (_npcIds.Value.TryGetValue(typeId.ToString(), out var byId) && !string.IsNullOrWhiteSpace(byId))
                return byId;
            return NpcName(englishName);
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
