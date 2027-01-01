using System.Text.RegularExpressions;

namespace Forge.Core;

// Run once after composing the description. CardText compares plain phrases while
// rendering formulas, and the game expands dynamic variables after localization.
public static class CardHighlights
{
    private const string Protected = @"\[(?<tag>img|gold|green|red|blue)\].*?\[/\k<tag>\]|\[[^\]]+\]|\{[^{}]*\}|";

    // Use the common card-description convention. For example, attack and power
    // are usually plain card types, and paying energy is not Exhaust.
    private static readonly Regex Chinese = new(Protected +
        @"(?<term>力量|敏捷|虚弱|易伤|脆弱|中毒|灾厄|集中|活力|荆棘|覆甲|无实体|人工制品|瞄准|拉伸|喜悦|悲伤|" +
        @"(?:灵魂|小刀|伤口|晕眩|灼伤|虚空|黏液|燃料|碎屑|仆从打击|仆从捐躯|仆从俯冲|君王之剑)\+?|" +
        @"闪电|冰霜|黑暗|等离子|玻璃|奥斯提|旋律|箭矢|发射|扎穿|松脱|塔罗牌|" +
        @"(?<!被)格挡|手牌|抽牌堆|弃牌堆|消耗牌?堆|牌组|金币|斩杀|重放|保留|虚无|奇巧|" +
        @"消耗(?!(?:了|的)?(?:能量|星|\[img\])|1点(?:能量|星))|变化(?=为)|生成(?!一张|\d+张)|激发|铸造|召唤|升级)",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex English = new(Protected +
        @"\b(?<term>Strength|Dexterity|Weak|Vulnerable|Frail|Poison|Doom|Focus|Vigor|Thorns|Plating|Intangible|Artifact|Aim|Stretch|Joy|Sadness|" +
        @"Souls?|Shivs?|Wounds?|Dazed|Burn|Void|Slimed|Fuel|Debris|Minion (?:Strike|Sacrifice|Dive(?: Bomb)?)|Sovereign Blade|" +
        @"Lightning|Frost|Dark|Plasma|Glass|Osty(?:'s)?|Melody|Melodies|Arrows?|Shoot(?:s|ing)?|Impale[ds]?|Dislodge[ds]?|Tarot|" +
        // CardText also uses short pile names in selections, destinations and size formulas.
        @"Block|Hands?|Draw Pile|Discard Pile|Exhaust Pile|(?<=from |your )(?:draw|discard)|(?:draw|discard)(?= size)|" +
        @"Deck|Gold|Fatal|Replay|Retain|Ethereal|Sly|" +
        @"Exhaust(?:ed|s)?|Transform|Channel(?:ed|s)?|Evoke[ds]?|Forge[ds]?|Summon(?:s|ed)?|Upgrade[ds]?)\b\+?",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Apply(string text, bool chinese) =>
        (chinese ? Chinese : English).Replace(text, match =>
            match.Groups["term"].Success ? $"[gold]{match.Value}[/gold]" : match.Value);
}
