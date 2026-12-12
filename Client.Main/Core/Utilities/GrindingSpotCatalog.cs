#nullable enable
using System;
using System.Collections.Generic;

namespace Client.Main.Core.Utilities
{
    /// <summary>
    /// Represents a verified high-density AFK grinding spot on a specific game map.
    /// Coordinates match the live OpenMU Season 6 spawn layout.
    /// </summary>
    public readonly record struct GrindingSpot(
        string Name,
        byte X,
        byte Y,
        int MinLevel,
        int MaxLevel,
        string Monsters);

    /// <summary>
    /// Curated per-map AFK grinding spot catalog derived from the live Season 6 monster spawn table.
    /// </summary>
    public static class GrindingSpotCatalog
    {
        private static readonly IReadOnlyList<GrindingSpot> Empty = Array.Empty<GrindingSpot>();

        private static readonly Dictionary<ushort, GrindingSpot[]> SpotsByMap = BuildCatalog();

        public static IReadOnlyList<GrindingSpot> GetSpotsForMap(ushort mapId)
        {
            return SpotsByMap.TryGetValue(mapId, out var spots) ? spots : Empty;
        }

        private static Dictionary<ushort, GrindingSpot[]> BuildCatalog()
        {
            static GrindingSpot[] BuildKalimaSpots(int l1, int l2, int l3, int l4, int l5, int l6, int lBoss, string bossName) => new[]
            {
                new GrindingSpot("阿卡斯区", 65, 20, l1, l1, "阿卡斯×4"),
                new GrindingSpot("武士区", 84, 15, l2, l2, "武士×3"),
                new GrindingSpot("龙虾守卫区", 110, 48, l3, l3, "龙虾守卫×3"),
                new GrindingSpot("死亡天使区", 111, 72, l4, l4, "死亡天使×3"),
                new GrindingSpot("暗黑巫师区", 98, 100, l5, l6, "暗黑巫师+狂武士"),
                new GrindingSpot("狂武士区", 61, 76, l6, l6, "狂武士×3"),
                new GrindingSpot("昆顿殿堂", 36, 77, lBoss - 12, lBoss, $"暗黑傀儡+{bossName}"),
            };

            return new Dictionary<ushort, GrindingSpot[]>
            {
                // 0: 勇者大陆 (Lorencia)
                [0] = new[]
                {
                    new GrindingSpot("东门蜘蛛幼龙", 206, 102, 2, 4, "蜘蛛×3+幼龙×2"),
                    new GrindingSpot("东北蛮牛区", 180, 61, 4, 12, "蛮牛怪×3+幼龙×3"),
                    new GrindingSpot("西门猎犬蛮牛", 33, 101, 9, 12, "猎犬怪×3+蛮牛怪×2"),
                    new GrindingSpot("南门黑巫师", 167, 227, 14, 14, "黑巫师×5"),
                    new GrindingSpot("西北巨人点", 42, 60, 17, 17, "巨人×6"),
                    new GrindingSpot("南门骷髅兵", 118, 211, 19, 19, "骷髅兵×5"),
                },

                // 1: 地下城 (Dungeon)
                [1] = new[]
                {
                    new GrindingSpot("一层骷髅兵", 92, 239, 19, 19, "骷髅兵×8"),
                    new GrindingSpot("一层幽灵点", 49, 182, 32, 32, "幽灵×5"),
                    new GrindingSpot("二层独眼幽灵", 182, 160, 28, 34, "幽灵+独眼巨人"),
                    new GrindingSpot("二层地狱猎犬", 109, 114, 34, 38, "地狱猎犬+骷髅弓手"),
                    new GrindingSpot("三层地狱蜘蛛", 165, 97, 40, 40, "地狱蜘蛛×4"),
                    new GrindingSpot("三层死灵骷髅", 242, 12, 32, 44, "骷髅战士+死灵巫师"),
                },

                // 2: 冰风谷 (Devias)
                [2] = new[]
                {
                    new GrindingSpot("东郊雪虫点", 231, 84, 20, 20, "雪虫×6"),
                    new GrindingSpot("城堡北寒冰魔", 62, 20, 22, 30, "寒冰魔+雪人+暗杀者"),
                    new GrindingSpot("中区寒冰雪王", 108, 110, 22, 36, "寒冰魔+雪人王"),
                    new GrindingSpot("冰二雪人王点", 220, 177, 36, 36, "雪人王×5"),
                    new GrindingSpot("冰三雪王混刷", 49, 201, 22, 36, "寒冰魔+雪人王"),
                    new GrindingSpot("冰后刷新点", 34, 219, 30, 52, "冰后×2+雪人×2"),
                },

                // 3: 仙踪林 (Noria)
                [3] = new[]
                {
                    new GrindingSpot("东郊蜘蛛蝎", 179, 140, 2, 5, "蜘蛛×3+勾尾蝎×2"),
                    new GrindingSpot("南郊哥布林", 167, 180, 3, 5, "小哥布林+勾尾蝎"),
                    new GrindingSpot("北郊瓢虫怪", 143, 35, 8, 10, "大哥布林+瓢虫怪"),
                    new GrindingSpot("西北偷猎者", 97, 25, 8, 13, "大哥布林+偷猎者"),
                    new GrindingSpot("西郊树妖亚昆", 20, 147, 15, 16, "树妖×3+亚昆×2"),
                    new GrindingSpot("西南石巨人", 51, 197, 16, 18, "亚昆×3+石巨人×2"),
                },

                // 4: 失落之塔 (Lost Tower)
                [4] = new[]
                {
                    new GrindingSpot("1层剧毒鬼魂", 186, 208, 50, 50, "剧毒鬼魂×5"),
                    new GrindingSpot("2层诅咒巫师", 217, 219, 50, 54, "剧毒鬼魂+诅咒巫师"),
                    new GrindingSpot("3层牛魔王区", 101, 170, 54, 57, "诅咒巫师+牛魔王"),
                    new GrindingSpot("5层恶魔死骑", 102, 28, 60, 62, "死神骑士+恶魔"),
                    new GrindingSpot("6层死神戈登", 43, 171, 62, 64, "死神骑士+死神戈登"),
                    new GrindingSpot("7层死骑核心", 30, 102, 60, 64, "死骑+恶魔+戈登"),
                    new GrindingSpot("7层魔王巴洛克", 29, 214, 62, 66, "死神戈登+巴洛克"),
                },

                // 7: 亚特兰蒂斯 (Atlans)
                [7] = new[]
                {
                    new GrindingSpot("1层美人鱼点", 20, 97, 43, 46, "死亡美人鱼+小巴"),
                    new GrindingSpot("2层大巴银弓①", 65, 180, 66, 68, "大巴哈姆特+银弓"),
                    new GrindingSpot("2层大巴银弓②", 184, 93, 66, 68, "大巴哈姆特+银弓"),
                    new GrindingSpot("3层巫师王①", 31, 207, 68, 70, "巫师王×3+银弓×3"),
                    new GrindingSpot("3层巫师王②", 166, 147, 68, 70, "巫师王×3+银弓×3"),
                    new GrindingSpot("3层海魔核心", 25, 224, 68, 74, "巫师王+银弓+海魔"),
                },

                // 8: 死亡沙漠 (Tarkan)
                [8] = new[]
                {
                    new GrindingSpot("1层铁脊怪点", 147, 70, 72, 76, "铁脊怪×4+巨齿兽×2"),
                    new GrindingSpot("1层巨齿兽点", 103, 61, 76, 76, "巨齿兽×5"),
                    new GrindingSpot("1层破坏骑士", 68, 170, 83, 83, "破坏骑士×4"),
                    new GrindingSpot("2层破坏黑炎①", 120, 186, 83, 84, "破坏骑士+黑炎魔"),
                    new GrindingSpot("2层破坏黑炎②", 165, 193, 83, 84, "破坏骑士+黑炎魔"),
                    new GrindingSpot("2层炽炎魔点", 122, 220, 83, 93, "黑炎魔+破坏+炽炎魔"),
                },

                // 10: 天空之城 (Icarus)
                [10] = new[]
                {
                    new GrindingSpot("入口阿卡摩斯", 38, 34, 75, 75, "阿卡摩斯×5"),
                    new GrindingSpot("恶灵风后区", 75, 36, 75, 82, "恶灵+阿卡摩斯+风后"),
                    new GrindingSpot("蓝魔龙点", 35, 72, 86, 86, "蓝魔龙×4"),
                    new GrindingSpot("幻影骑士区", 48, 151, 96, 96, "幻影骑士×4"),
                    new GrindingSpot("红魔龙区", 50, 198, 96, 100, "红魔龙×3+幻影骑士"),
                    new GrindingSpot("天魔菲尼斯", 38, 228, 96, 108, "红魔龙+幻影+天魔"),
                },

                // 24~29, 36: 卡利玛神庙 1~7 (Kalima 1~7)
                [24] = BuildKalimaSpots(17, 19, 21, 24, 28, 33, 52, "昆顿"),
                [25] = BuildKalimaSpots(32, 34, 37, 40, 44, 48, 65, "昆顿"),
                [26] = BuildKalimaSpots(46, 48, 50, 53, 58, 63, 81, "昆顿"),
                [27] = BuildKalimaSpots(62, 66, 70, 74, 78, 83, 100, "昆顿"),
                [28] = BuildKalimaSpots(79, 82, 85, 88, 93, 98, 117, "昆顿"),
                [29] = BuildKalimaSpots(95, 98, 101, 105, 109, 114, 140, "昆顿"),
                [36] = BuildKalimaSpots(111, 114, 117, 121, 125, 130, 140, "魔王昆顿"),

                // 31: 魔炼之地 (Land of Trials)
                [31] = new[]
                {
                    new GrindingSpot("南区巨斧战士", 99, 33, 75, 75, "巨斧战士×4"),
                    new GrindingSpot("西区变异者", 43, 65, 75, 78, "冷血变异者+巨斧"),
                    new GrindingSpot("东区毒巨魔", 224, 116, 84, 84, "毒巨魔×4"),
                    new GrindingSpot("中区嗜血蜂后", 153, 119, 84, 92, "嗜血蜂后+毒巨魔"),
                    new GrindingSpot("深处熔岩巨魔", 134, 224, 92, 102, "熔岩巨魔+嗜血蜂后"),
                },

                // 33: 幽暗森林 (Aida)
                [33] = new[]
                {
                    new GrindingSpot("1层丛林精灵", 214, 33, 72, 78, "丛林树精灵+暗杀者"),
                    new GrindingSpot("1层丛林生命体", 89, 92, 84, 84, "丛林生命体×5"),
                    new GrindingSpot("1层丛林女巫", 123, 71, 84, 94, "丛林女巫+生命体"),
                    new GrindingSpot("2层血色暗杀者", 130, 228, 115, 117, "血色暗杀者+生命体"),
                    new GrindingSpot("2层血色女巫①", 49, 123, 115, 120, "血色生命体+女巫师"),
                    new GrindingSpot("2层血色女巫②", 23, 188, 115, 120, "血色生命体+女巫师"),
                },

                // 34: 狼魂要塞 (Crywolf)
                [34] = new[]
                {
                    new GrindingSpot("前哨刺锤兵", 88, 60, 97, 97, "刺锤侦察兵+长矛兵"),
                    new GrindingSpot("东翼长矛弓手", 174, 84, 97, 97, "长矛侦察兵+魔弓兵"),
                    new GrindingSpot("右翼刺锤兵", 203, 44, 97, 97, "刺锤侦察兵×3"),
                    new GrindingSpot("北翼暗黑狼人", 54, 215, 118, 132, "暗黑血狼人+防御者"),
                    new GrindingSpot("西翼英雄侦察", 21, 159, 123, 134, "英雄侦察兵+扫荡者"),
                },

                // 37: 坎特鲁废墟 (Kanturu Ruins)
                [37] = new[]
                {
                    new GrindingSpot("1层金甲兽点", 220, 142, 82, 85, "金甲兽×3+半兽人×2"),
                    new GrindingSpot("1层半兽人点", 213, 40, 85, 88, "半兽人×3+刀刃猎手"),
                    new GrindingSpot("2层寒冰疯魔", 140, 45, 88, 100, "疯魔+寒冰刺客+猎手"),
                    new GrindingSpot("2层狂巨人点", 67, 26, 98, 100, "狂巨人×3+疯魔×2"),
                    new GrindingSpot("2层屠杀者点", 59, 98, 100, 105, "疯魔×3+屠杀者×2"),
                    new GrindingSpot("3层黑暗屠夫", 173, 109, 126, 129, "黑暗猎手+刺客+屠夫"),
                },

                // 38: 坎特鲁遗址 (Kanturu Relics)
                [38] = new[]
                {
                    new GrindingSpot("毒步妖点", 156, 108, 117, 117, "毒步妖×3"),
                    new GrindingSpot("假面巫高密点", 107, 157, 118, 118, "假面巫×5"),
                    new GrindingSpot("遗址中区混刷", 137, 99, 117, 119, "假面巫+毒步妖+天使"),
                    new GrindingSpot("遗址东区混刷", 153, 139, 117, 119, "毒步妖+恐惧天使"),
                    new GrindingSpot("遗址深处", 195, 138, 117, 119, "毒步妖+恐惧天使"),
                },

                // 41: 巴卡斯兵营 (Barracks of Balgass)
                [41] = new[]
                {
                    new GrindingSpot("巴拉姆区①", 44, 110, 117, 117, "巴拉姆训练兵"),
                    new GrindingSpot("巴拉姆区②", 87, 90, 117, 117, "巴拉姆训练兵"),
                    new GrindingSpot("死亡幽灵区", 122, 90, 119, 119, "死亡幽灵训练兵"),
                    new GrindingSpot("索拉姆区", 127, 127, 122, 122, "索拉姆训练兵"),
                },

                // 51: 幻术园 (Elbeland)
                [51] = new[]
                {
                    new GrindingSpot("西郊兔子蜘蛛", 50, 159, 2, 4, "怪异的兔子+蜘蛛"),
                    new GrindingSpot("怪异兔子点", 65, 167, 4, 4, "怪异的兔子×5"),
                    new GrindingSpot("南郊疯狂兔子", 133, 213, 2, 13, "疯狂的兔子+蜘蛛"),
                    new GrindingSpot("中区狼人点", 122, 156, 13, 19, "疯狂的兔子+狼人"),
                    new GrindingSpot("北郊灰熊点", 153, 64, 43, 43, "灰熊×4"),
                    new GrindingSpot("东北残暴灰熊", 204, 21, 48, 48, "残暴的灰熊×6"),
                },

                // 56: 安宁池 (Swamp of Calmness)
                [56] = new[]
                {
                    new GrindingSpot("毒树妖点", 232, 199, 95, 96, "毒树妖×3+树妖×3"),
                    new GrindingSpot("暗影骑士区", 234, 11, 98, 100, "暗影骑士+暗影爪牙"),
                    new GrindingSpot("幽灵巨人区", 234, 89, 98, 106, "幽灵巨人+暗影骑士"),
                    new GrindingSpot("邪恶树妖高密", 217, 145, 131, 135, "邪恶树妖×4+寒冰巨人"),
                    new GrindingSpot("寒冰巨人区", 101, 169, 131, 135, "寒冰巨人+邪恶树妖"),
                    new GrindingSpot("黑暗武士区", 155, 39, 131, 137, "黑暗武士+寒冰巨人"),
                },

                // 57: 冰霜之城 (Raklion)
                [57] = new[]
                {
                    new GrindingSpot("冰之魔象点", 153, 217, 102, 112, "冰之魔象+冰之魔犬"),
                    new GrindingSpot("冰之巨魔点", 118, 145, 122, 122, "冰之巨魔×4"),
                    new GrindingSpot("巨魔剑魂高密", 146, 133, 122, 142, "冰之巨魔×3+冰铁剑魂"),
                    new GrindingSpot("剑魂魔蛛①", 206, 108, 132, 142, "冰铁剑魂+冰之魔蛛"),
                    new GrindingSpot("剑魂魔蛛②", 194, 143, 132, 142, "冰铁剑魂+冰之魔蛛"),
                    new GrindingSpot("黑暗魔蛛区", 124, 43, 143, 148, "黑暗冰巨魔+剑魂魔蛛"),
                },

                // 63: 囚禁之岛 (Vulcanus)
                [63] = new[]
                {
                    new GrindingSpot("斗士高密点", 35, 87, 90, 93, "幽灵角斗士×4+斗士×4"),
                    new GrindingSpot("西区屠杀者", 66, 160, 93, 100, "幽灵角斗士+屠杀者"),
                    new GrindingSpot("南区暗杀者", 180, 225, 100, 107, "幽灵屠杀者+暗杀者"),
                    new GrindingSpot("东区残酷暗杀", 209, 124, 107, 109, "幽灵暗杀者+残酷暗杀"),
                    new GrindingSpot("东北幽灵巨人①", 196, 46, 111, 113, "幽灵巨人+残酷巨人"),
                    new GrindingSpot("东北幽灵巨人②", 158, 55, 111, 113, "幽灵巨人+残酷巨人"),
                },

                // 80: 卡伦特 1 (Karutan 1)
                [80] = new[]
                {
                    new GrindingSpot("中区剧毒蝎", 138, 167, 99, 103, "剧毒勾尾蝎+白骨蝎"),
                    new GrindingSpot("北区白骨蝎", 91, 73, 99, 103, "白骨勾尾蝎+剧毒蝎"),
                    new GrindingSpot("东区白骨高密", 225, 164, 103, 103, "白骨勾尾蝎×4"),
                    new GrindingSpot("东北独角猿", 205, 36, 99, 105, "剧毒蝎+黑暗独角猿"),
                    new GrindingSpot("西区黄蜂金甲", 41, 89, 111, 114, "黄蜂女王+金甲勇士"),
                },

                // 81: 卡伦特 2 (Karutan 2)
                [81] = new[]
                {
                    new GrindingSpot("东区独角猿高密", 205, 149, 105, 108, "黑暗独角猿×4+四臂猿"),
                    new GrindingSpot("西区四臂猿点", 64, 171, 105, 108, "黑暗四臂猿+独角猿"),
                    new GrindingSpot("东翼混刷点", 211, 129, 105, 120, "四臂猿+独角猿+石巨"),
                    new GrindingSpot("中区石巨人①", 99, 86, 117, 120, "幽灵石巨人+邪灵石巨"),
                    new GrindingSpot("东区石巨人②", 200, 61, 117, 120, "邪灵石巨人+幽灵石巨"),
                    new GrindingSpot("北区石巨人③", 81, 48, 117, 120, "邪灵石巨人+幽灵石巨"),
                },
            };
        }
    }
}
