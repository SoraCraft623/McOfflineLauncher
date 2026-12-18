using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace McOfflineLauncher.Services;

public sealed record QueryTranslationResult(
    string OriginalQuery,
    string EffectiveQuery,
    string? MatchedChineseLabel,
    bool WasTranslated);

/// <summary>
/// Built-in high-frequency Chinese-to-English dictionary for Minecraft Mods, Resource Packs,
/// and Shader Packs, with optional local JSON overlay cache support.
/// Enables instant Chinese search mapping and Chinese subtitle display with zero external API keys.
/// </summary>
public sealed class ChineseModDictionary
{
    public sealed record Entry(string Slug, string EnglishQuery, string ChineseName, params string[] Aliases);

    private static readonly Entry[] BuiltInEntries =
    [
        // === 性能优化 / 渲染 ===
        new("sodium", "sodium", "钠", "钠优化", "钠渲染"),
        new("lithium", "lithium", "锂", "锂优化"),
        new("iris", "iris", "铱光影", "铱", "iris光影", "光影加载器"),
        new("phosphor", "phosphor", "磷", "磷光照"),
        new("starlight", "starlight", "星光", "星光光照"),
        new("ferrite-core", "ferritecore", "铁氧体磁芯", "铁氧体", "内存优化"),
        new("entityculling", "entityculling", "实体渲染机制优化", "实体剔除", "实体优化"),
        new("immediatelyfast", "immediatelyfast", "立即快", "即时渲染优化"),
        new("modernfix", "modernfix", "现代修复", "现代优化"),
        new("memoryleakfix", "memoryleakfix", "内存泄漏修复"),
        new("moreculling", "moreculling", "更多渲染剔除", "更多剔除"),
        new("dynamic-fps", "dynamic fps", "动态帧率", "后台降帧"),
        new("embeddium", "embeddium", "镁", "嵌入钠"),
        new("rubidium", "rubidium", "铷"),
        new("oculus", "oculus", "眼瞳光影", "眼瞳"),
        new("noisium", "noisium", "噪声优化"),
        new("c2me-fabric", "c2me", "区块多线程优化", "多线程区块"),
        new("krypton", "krypton", "氪网络优化", "氪"),
        new("badoptimizations", "badoptimizations", "微优化合集"),
        new("particle-core", "particle core", "粒子核心优化", "粒子优化"),
        new("sodium-extra", "sodium extra", "钠扩展", "更多钠选项"),
        new("reeses-sodium-options", "reeses sodium options", "钠选项界面优化", "钠界面"),
        new("indium", "indium", "铟"),
        new("continuity", "continuity", "连接材质", "连续纹理"),
        new("entity-model-features", "entity model features", "实体模型特性", "emf"),
        new("entitytexturefeatures", "entity texture features", "实体纹理特性", "etf"),
        new("cit-resewn", "cit resewn", "自定义物品纹理"),
        new("lambdynamiclights", "lambdynamiclights", "动态光源", "移动光源"),
        new("zoomify", "zoomify", "放大镜", "丝滑缩放", "望远镜缩放"),
        new("ok-zoomer", "ok zoomer", "缩放模组"),

        // === 核心前置库 ===
        new("fabric-api", "fabric api", "Fabric 核心接口", "fabric前置"),
        new("cloth-config", "cloth config", "布料配置库", "配置前置"),
        new("architectury-api", "architectury api", "跨平台架构接口", "架构前置"),
        new("geckolib", "geckolib", "壁虎动画库", "壁虎前置"),
        new("yacl", "yet another config lib", "YACL 配置库"),
        new("fabric-language-kotlin", "fabric language kotlin", "Kotlin 语言前置"),
        new("curios", "curios", "饰品栏前置", "饰品栏"),
        new("trinkets", "trinkets", "饰品前置"),
        new("moonlight", "moonlight lib", "月光前置库"),
        new("balm", "balm", "香膏前置库"),
        new("bookshelf", "bookshelf", "书架前置库"),
        new("collective", "collective", "聚合前置库"),
        new("patchouli", "patchouli", "帕秋莉手册", "指导书前置"),
        new("fzzy-config", "fzzy config", "Fzzy 配置库"),
        new("placeholder-api", "placeholder api", "占位符接口"),
        new("pehkui", "pehkui", "体型缩放库", "变大变小"),
        new("resourceful-lib", "resourceful lib", "资源前置库"),
        new("azurelib", "azurelib", "蔚蓝动画库"),
        new("playeranimator", "playeranimator", "玩家动作库"),
        new("creativecore", "creativecore", "创意核心"),
        new("flywheel", "flywheel", "飞轮渲染引擎"),

        // === 界面 / 地图 / 实用工具 ===
        new("modmenu", "mod menu", "模组菜单", "mod菜单", "模组列表"),
        new("jei", "jei", "JEI 物品管理器", "物品管理器", "合成表", "配方查询"),
        new("rei", "roughly enough items", "REI 物品管理器", "rei合成表"),
        new("emi", "emi", "EMI 物品管理器", "emi合成表"),
        new("jade", "jade", "玉", "方块信息显示", "高亮信息", "准星显示"),
        new("wthit", "wthit", "这是什么", "方块信息"),
        new("appleskin", "appleskin", "苹果皮", "饱食度显示", "饱和度"),
        new("xaeros-minimap", "xaeros minimap", "Xaero 小地图", "小地图", "迷你地图"),
        new("xaeros-world-map", "xaeros world map", "Xaero 世界地图", "世界地图", "大地图"),
        new("journeymap", "journeymap", "旅行地图", "旅程地图"),
        new("mouse-tweaks", "mouse tweaks", "鼠标手势", "鼠标滚轮整理"),
        new("inventory-profiles-next", "inventory profiles next", "一键背包整理", "背包整理", "一键整理"),
        new("ftb-ultimine", "ftb ultimine", "连锁挖矿", "连锁采集", "一键挖矿"),
        new("veinmining", "vein mining", "矿脉连锁", "连锁附魔"),
        new("shulkerboxtooltip", "shulker box tooltip", "潜影盒预览", "潜影盒透视"),
        new("litematica", "litematica", "投影", "蓝图投影", "建筑投影"),
        new("tweakeroo", "tweakeroo", "微调辅助", "灵魂辅助"),
        new("minihud", "minihud", "迷你HUD", "信息面板", "区块边界"),
        new("malilib", "malilib", "马里前置库"),
        new("freecam", "freecam", "灵魂出窍", "自由视角"),
        new("replaymod", "replay mod", "回放模组", "录像回放"),
        new("simple-voice-chat", "simple voice chat", "简单语音聊天", "游戏内语音", "联机语音"),
        new("imblocker", "imblocker", "输入法冲突修复", "中文输入修复", "输入法修复"),
        new("betterf3", "betterf3", "更好的 F3", "美化F3"),
        new("3dskinlayers", "3d skin layers", "3D 皮肤层", "立体皮肤"),
        new("first-person-model", "first person model", "真实第一人称", "第一人称模型"),
        new("better-third-person", "better third person", "更好的第三人称", "第三人称优化"),
        new("cameraoverhaul", "camera overhaul", "镜头大修", "丝滑视角"),
        new("sound-physics-remastered", "sound physics remastered", "真实物理音效", "物理音效", "回声"),
        new("presence-footsteps", "presence footsteps", "真实脚步声", "脚步音效"),
        new("ambient-sounds", "ambientsounds", "环境音效", "自然音效"),
        new("chat-heads", "chat heads", "聊天头像"),
        new("blur-plus", "blur", "界面背景模糊", "毛玻璃界面"),
        new("advancementplaques", "advancement plaques", "进度弹窗美化", "成就美化"),
        new("legendary-tooltips", "legendary tooltips", "传奇物品提示框"),
        new("visuality", "visuality", "视觉粒子增强", "粒子特效"),
        new("falling-leaves", "falling leaves", "树叶飘落", "落叶"),
        new("eating-animation", "eating animation", "进食动画", "吃东西动画"),
        new("not-enough-animations", "not enough animations", "更多玩家动画", "动作增强"),
        new("wavey-capes", "wavey capes", "飘动披风", "丝滑披风"),
        new("skinshuffle", "skinshuffle", "局内换肤", "皮肤切换"),
        new("waystones", "waystones", "传送石碑", "路标传送", "传送碑"),
        new("natures-compass", "natures compass", "自然罗盘", "群系罗盘"),
        new("explorers-compass", "explorers compass", "探索者指南针", "结构罗盘", "遗迹指南针"),
        new("corpse", "corpse", "尸体死亡保护", "死亡尸体", "墓碑"),
        new("gravestone-mod", "gravestone", "墓碑模组", "死亡墓碑"),
        new("carry-on", "carry on", "搬箱子", "徒手搬运", "抱动物"),
        new("worldedit", "worldedit", "创世神", "建筑斧", "世界编辑"),
        new("axiom", "axiom", "公理建筑工具", "高效建筑"),
        new("essential", "essential", "Essential 联机", "好友联机"),
        new("e4mc", "e4mc", "局域网公网联机", "内网穿透联机"),

        // === 大型玩法 / 科技 / 魔法 / 冒险 / 装饰 ===
        new("create", "create", "机械动力", "齿轮科技", "动力机械"),
        new("create-fabric", "create fabric", "机械动力 Fabric"),
        new("ae2", "applied energistics 2", "应用能源2", "AE2", "数字存储"),
        new("mekanism", "mekanism", "通用机械", "通用科技"),
        new("refined-storage", "refined storage", "精致存储", "RS存储"),
        new("botania", "botania", "植物魔法", "植魔"),
        new("twilight-forest", "twilight forest", "暮色森林", "暮色"),
        new("aether", "the aether", "天境", "以太", "天堂模组"),
        new("farmers-delight", "farmers delight", "农夫乐事", "烹饪美食", "种田烹饪"),
        new("farmers-delight-refabricated", "farmers delight refabricated", "农夫乐事 Fabric"),
        new("sophisticated-backpacks", "sophisticated backpacks", "精妙背包", "高级背包"),
        new("travelersbackpack", "travelers backpack", "旅行者背包"),
        new("sophisticated-storage", "sophisticated storage", "精妙存储", "高级箱子"),
        new("storage-drawers", "storage drawers", "储物抽屉", "抽屉"),
        new("toms-storage", "toms simple storage", "汤姆的简易存储", "简易存储"),
        new("better-combat", "better combat", "更好的战斗", "战斗优化", "挥砍动作"),
        new("epic-fight", "epic fight", "史诗战斗", "动作战斗"),
        new("simply-swords", "simply swords", "更多武器剑", "神兵利器"),
        new("tacz", "timeless and classics zero", "永恒枪械工坊", "枪械模组", "现代枪械"),
        new("slashblade", "slashblade", "拔刀剑"),
        new("cobblemon", "cobblemon", "方块宝可梦", "宝可梦", "神奇宝贝"),
        new("touhou-little-maid", "touhou little maid", "车万女仆", "女仆模组", "东方女仆"),
        new("alexs-mobs", "alexs mobs", "亚历克斯的生物", "更多动物"),
        new("alexs-caves", "alexs caves", "亚历克斯的洞穴", "奇异洞穴"),
        new("ice-and-fire-dragons", "ice and fire", "冰与火之歌", "龙模组", "冰火龙"),
        new("l_enders-cataclysm", "cataclysm", "灾变", "boss灾变"),
        new("bosses-of-mass-destruction", "bosses of mass destruction", "毁灭级Boss", "更多Boss"),
        new("ars-nouveau", "ars nouveau", "新生魔艺", "法术魔法"),
        new("irons-spells-n-spellbooks", "irons spells", "铁魔法与法术书", "铁魔法"),
        new("blood-magic", "blood magic", "血魔法"),
        new("immersive-engineering", "immersive engineering", "沉浸工程"),
        new("immersive-aircraft", "immersive aircraft", "沉浸式飞机", "飞艇飞机"),
        new("quark", "quark", "夸克", "原版增强"),
        new("supplementaries", "supplementaries", "补充装饰", "实用装饰"),
        new("handcrafted", "handcrafted", "手工家具"),
        new("macaws-furniture", "macaws furniture", "麦克家具", "家具"),
        new("macaws-bridges", "macaws bridges", "麦克桥梁", "桥梁"),
        new("macaws-roofs", "macaws roofs", "麦克屋顶", "屋顶"),
        new("chipped", "chipped", "精雕细琢", "更多建筑方块"),
        new("terralith", "terralith", "原版地形大修", "壮丽地形"),
        new("tectonic", "tectonic", "板块地形", "宏伟山脉"),
        new("biomes-o-plenty", "biomes o plenty", "超多生物群系", "更多群系"),
        new("oh-the-biomes-weve-gone", "biomes weve gone", "你将去的生物群系"),
        new("incendium", "incendium", "下界大修", "炽热下界"),
        new("nullscape", "nullscape", "末地大修", "虚空末地"),
        new("towns-and-towers", "towns and towers", "城镇与高塔", "村庄扩展"),
        new("yungs-better-dungeons", "yungs better dungeons", "YUNG 更好的地牢", "地牢优化"),
        new("yungs-better-strongholds", "yungs better strongholds", "YUNG 更好的要塞", "要塞优化"),
        new("yungs-better-mineshafts", "yungs better mineshafts", "YUNG 更好的废弃矿井", "矿井优化"),
        new("when-dungeons-arise", "when dungeons arise", "地牢浮现之时", "大型地牢"),
        new("from-the-fog", "from the fog", "迷雾之中", "Herobrine恐怖"),
        new("physics-mod", "physics mod", "真实物理", "物理破坏"),
        new("distant-horizons", "distant horizons", "遥远的地平线", "超大视距", "LOD视距"),
        new("deeperdarker", "deeper and darker", "更深更暗", "深暗之域扩展"),
        new("ad-astra", "ad astra", "星辰探索", "太空火箭", "星际探索"),
        new("artifacts", "artifacts", "奇异饰品", "地牢饰品"),
        new("goblin-traders", "goblin traders", "哥布林商人"),
        new("guard-villagers", "guard villagers", "守卫村民"),
        new("easy-villagers", "easy villagers", "简易村民", "口袋村民"),
        new("enchdesc", "enchantment descriptions", "附魔描述", "附魔说明"),
        new("polymorph", "polymorph", "合成冲突解决", "配方切换"),

        // === 热门光影包 ===
        new("complementary-unbound", "complementary unbound", "补全光影 · 奔放版", "补全光影", "互补光影"),
        new("complementary-reimagined", "complementary reimagined", "补全光影 · 重构版", "原版风格补全光影"),
        new("bsl-shaders", "bsl shaders", "BSL 光影", "bsl"),
        new("makeup-ultra-fast-shaders", "makeup ultra fast", "MakeUp 超快光影", "低配光影", "核显光影"),
        new("solas-shader", "solas shader", "Solas 极光光影", "极光光影"),
        new("bliss-shader", "bliss shader", "Bliss 梦幻光影", "梦幻光影"),
        new("photon-shader", "photon shader", "Photon 光子光影", "光子光影"),
        new("sildurs-vibrant-shaders", "sildurs vibrant", "Sildur 鲜艳光影", "鲜艳光影"),
        new("rethinking-voxels", "rethinking voxels", "体素光追光影", "光追光影"),
        new("kappa-shader", "kappa shader", "Kappa 写实光影"),
        new("miniature-shader", "miniature shader", "微缩轻量光影"),
        new("vanilla-plus-shader", "vanilla plus", "原版增强光影", "原版光影"),
        new("insanity-shader", "insanity shader", "恐怖暗黑光影"),
        new("super-duper-vanilla", "super duper vanilla", "超级原版光影"),
        new("pastel-shaders", "pastel shaders", "柔和粉彩光影"),

        // === 热门资源包 ===
        new("fresh-animations", "fresh animations", "鲜活动画", "生物动画资源包", "灵动生物"),
        new("bare-bones", "bare bones", "极简宣传片材质", "宣传片材质", "极简材质"),
        new("faithful-32x", "faithful 32x", "原版高清 32x", "忠实高清", "高清原版"),
        new("faithful-64x", "faithful 64x", "原版高清 64x"),
        new("stay-true", "stay true", "保持真实", "原版美化材质"),
        new("visible-ores", "visible ores", "发光矿石", "矿石高亮", "清晰矿石"),
        new("low-on-fire", "low fire", "低火焰遮挡", "低火"),
        new("3d-default", "3d default", "3D 原版立体材质", "3D材质"),
        new("dark-mode-everywhere", "dark mode", "暗黑界面", "深色UI"),
        new("round-trees", "round trees", "圆润树木"),
        new("better-leaves", "better leaves", "茂密树叶", "更好树叶"),
        new("clear-glass", "clear glass", "清晰无框玻璃", "透明玻璃"),
        new("xali-enhanced-vanilla", "enhanced vanilla", "增强原版纹理"),
        new("icons", "icons", "界面图标增强"),
        new("even-better-enchants", "better enchants", "炫彩附魔书", "附魔书区分")
    ];

    private static readonly (string ChineseTerm, string EnglishTerm)[] GenericTerms =
    [
        ("光影", "shader"),
        ("优化", "optimization"),
        ("性能", "performance"),
        ("帧率", "fps"),
        ("地图", "map"),
        ("背包", "backpack"),
        ("存储", "storage"),
        ("家具", "furniture"),
        ("装饰", "decoration"),
        ("建筑", "building"),
        ("科技", "tech"),
        ("魔法", "magic"),
        ("冒险", "adventure"),
        ("地牢", "dungeon"),
        ("遗迹", "structure"),
        ("生物", "mobs"),
        ("动物", "animals"),
        ("食物", "food"),
        ("烹饪", "cooking"),
        ("农业", "farming"),
        ("武器", "weapons"),
        ("装备", "armor"),
        ("工具", "tools"),
        ("枪械", "guns"),
        ("枪", "gun"),
        ("龙", "dragon"),
        ("红石", "redstone"),
        ("联机", "multiplayer"),
        ("语音", "voice"),
        ("音效", "sound"),
        ("动画", "animation"),
        ("物理", "physics"),
        ("光追", "rtx"),
        ("写实", "realistic"),
        ("高清", "hd"),
        ("极简", "minimal"),
        ("卡通", "cartoon"),
        ("复古", "retro"),
        ("恐怖", "horror"),
        ("生存", "survival"),
        ("附魔", "enchantment"),
        ("村民", "villager"),
        ("下界", "nether"),
        ("末地", "end"),
        ("海洋", "ocean"),
        ("矿石", "ores"),
        ("树叶", "leaves"),
        ("玻璃", "glass"),
        ("界面", "ui"),
        ("暗黑", "dark"),
        ("传送", "teleport"),
        ("坐骑", "mount"),
        ("载具", "vehicle"),
        ("飞机", "aircraft"),
        ("火车", "train"),
        ("太空", "space"),
        ("宝可梦", "pokemon")
    ];

    private readonly ConcurrentDictionary<string, string> _slugToChinese = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _nameToChinese = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (string EnglishQuery, string ChineseLabel)> _chineseToEnglish = new(StringComparer.OrdinalIgnoreCase);

    public ChineseModDictionary()
    {
        foreach (var entry in BuiltInEntries)
        {
            RegisterEntry(entry.Slug, entry.EnglishQuery, entry.ChineseName, entry.Aliases);
        }

        TryLoadOverlayFile(GetCacheFilePath());
        TryLoadOverlayFile(Path.Combine(AppContext.BaseDirectory, "zh_dict.json"));
    }

    public static string GetCacheFilePath() =>
        Path.Combine(Path.GetTempPath(), "McOfflineLauncher", "zh_mod_dict_cache.json");

    public int EntryCount => _slugToChinese.Count;

    public void RegisterEntry(string slug, string englishQuery, string chineseName, params string[] aliases)
    {
        if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(chineseName))
        {
            return;
        }

        string cleanSlug = slug.Trim().ToLowerInvariant();
        string cleanZh = chineseName.Trim();
        string cleanEn = string.IsNullOrWhiteSpace(englishQuery) ? cleanSlug.Replace('-', ' ') : englishQuery.Trim();

        _slugToChinese[cleanSlug] = cleanZh;
        _nameToChinese[NormalizeKey(cleanEn)] = cleanZh;
        _chineseToEnglish[cleanZh] = (cleanEn, cleanZh);

        foreach (string alias in aliases)
        {
            if (!string.IsNullOrWhiteSpace(alias))
            {
                _chineseToEnglish[alias.Trim()] = (cleanEn, cleanZh);
            }
        }
    }

    /// <summary>
    /// Loads an optional JSON dictionary overlay ({ "slug": "中文名" }) if present on disk.
    /// Silently ignores missing or malformed files.
    /// </summary>
    public int TryLoadOverlayFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return 0;
        }

        try
        {
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (map is null || map.Count == 0)
            {
                return 0;
            }

            int added = 0;
            foreach (var (slug, zh) in map)
            {
                if (!string.IsNullOrWhiteSpace(slug) && !string.IsNullOrWhiteSpace(zh))
                {
                    RegisterEntry(slug, slug.Replace('-', ' '), zh);
                    added++;
                }
            }
            return added;
        }
        catch
        {
            return 0;
        }
    }

    public static bool ContainsCjk(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (char c in text)
        {
            if (c is >= '\u4E00' and <= '\u9FFF' or >= '\u3400' and <= '\u4DBF')
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Translates a Chinese search query into an effective English query for Modrinth / ModDex.
    /// Passes non-Chinese queries through untouched.
    /// </summary>
    public QueryTranslationResult TranslateQueryToEnglish(string? rawQuery)
    {
        string trimmed = (rawQuery ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed) || !ContainsCjk(trimmed))
        {
            return new QueryTranslationResult(trimmed, trimmed, null, false);
        }

        // 1. Exact match in dictionary (primary Chinese name or alias)
        if (_chineseToEnglish.TryGetValue(trimmed, out var exact))
        {
            return new QueryTranslationResult(trimmed, exact.EnglishQuery, exact.ChineseLabel, true);
        }

        // 2. Substring match on specific Mod/Pack names (prefer shortest matching Chinese name to avoid over-broad matches)
        var containsMatch = _chineseToEnglish
            .Where(kv => kv.Key.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                         trimmed.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(kv => kv.Key.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(kv => kv.Key.Length)
            .FirstOrDefault();

        if (!string.IsNullOrEmpty(containsMatch.Key))
        {
            return new QueryTranslationResult(trimmed, containsMatch.Value.EnglishQuery, containsMatch.Value.ChineseLabel, true);
        }

        // 3. Fallback: match generic Minecraft theme/category keywords (supports multi-word like "低配 光影")
        var translatedParts = new List<string>();
        var matchedLabels = new List<string>();
        string remaining = trimmed;

        foreach (var (zhTerm, enTerm) in GenericTerms.OrderByDescending(t => t.ChineseTerm.Length))
        {
            if (remaining.Contains(zhTerm, StringComparison.OrdinalIgnoreCase))
            {
                translatedParts.Add(enTerm);
                matchedLabels.Add(zhTerm);
                remaining = remaining.Replace(zhTerm, " ", StringComparison.OrdinalIgnoreCase);
            }
        }

        if (translatedParts.Count > 0)
        {
            // Keep any ASCII tokens the user typed alongside Chinese (e.g. "1.21 光影")
            var asciiTokens = remaining
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(t => !ContainsCjk(t));
            translatedParts.AddRange(asciiTokens);

            string effective = string.Join(' ', translatedParts.Distinct(StringComparer.OrdinalIgnoreCase));
            return new QueryTranslationResult(trimmed, effective, string.Join(" + ", matchedLabels), true);
        }

        // Unmapped Chinese term: pass through as-is so caller can notify user gracefully
        return new QueryTranslationResult(trimmed, trimmed, null, false);
    }

    /// <summary>
    /// Looks up a friendly Chinese subtitle for a Modrinth / ModDex project by slug or English title.
    /// </summary>
    public string? LookupChineseName(string? slug, string? englishTitle)
    {
        if (!string.IsNullOrWhiteSpace(slug))
        {
            string s = slug.Trim().ToLowerInvariant();
            if (_slugToChinese.TryGetValue(s, out string? bySlug))
            {
                return bySlug;
            }
        }

        if (!string.IsNullOrWhiteSpace(englishTitle))
        {
            string norm = NormalizeKey(englishTitle);
            if (_nameToChinese.TryGetValue(norm, out string? byName))
            {
                return byName;
            }
        }

        return null;
    }

    private static string NormalizeKey(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }
        return sb.ToString();
    }
}
