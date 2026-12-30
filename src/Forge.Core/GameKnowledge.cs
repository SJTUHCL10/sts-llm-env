namespace Forge.Core;

// Based on native models and localization. HP ranges come from native capture.
public static class GameKnowledge
{
    public static string CharacterBackground(CharacterMechanics mechanics)
    {
        var notes = new List<string>
        {
            "Attack and defense / 攻防: Direct damage, Block and efficient costs are valid core designs. Strength increases powered Attack damage and benefits repeated hits; Dexterity improves card Block. Weak reduces attack output, Vulnerable increases incoming attack damage, and Frail reduces card Block. Plating (覆甲, plating) grants Block equal to its amount at the end of the affected creature's turn, then decreases by 1 at the start of its turn. Immediate defense, burst damage and combat-long scaling solve different problems.",
            "Card flow and resources / 运转与资源: Draw improves access to the deck; energy enables plays. Discard moves cards out of Hand without removing them from combat, allowing later redraws; it does not itself draw replacements. Exhaust removes a card from the normal draw/discard cycle for this combat and can support deck thinning or exhaust triggers. Retain keeps a card through ordinary end-of-turn discard, enabling timing and setup.",
            "Synergy and tradeoffs / 协同与取舍: Simple attacks, defensive skills, draw, energy, card manipulation, debuffs and persistent powers are equally valid building blocks. HP loss and healing trade immediate survival against payoff; permanent HP or gold changes affect the whole run. Use observed cards and relics to judge support for an engine; a mechanic being available alone does not establish synergy."
        };
        if (mechanics.Poison)
            notes.Add("Poison (中毒) damages at the start of the affected creature's turn and then decreases. It supports sustained damage without relying on Attack modifiers.");
        if (mechanics.Shiv)
            notes.Add("Shivs (小刀) are 0-cost Exhaust Attack cards dealing 4 damage (6 upgraded) that support repeated attack plays and Strength scaling.");
        if (mechanics.Sly)
            notes.Add("Sly (奇巧) cards can be played normally for their cost, and also play for free when discarded from Hand before the end of your turn. Draw and discard can support Sly and discard payoffs.");
        if (mechanics.Stars)
            notes.Add("Stars (星) are separate from energy, persist between turns within combat, and are not automatically refilled each turn. Star costs need a source of Stars.");
        if (mechanics.Forge)
            notes.Add("Forge (铸造) adds +1 damage per point to the native Sovereign Blade (君王之剑), a 2-cost single-target Attack with 10 base damage and Retain that does not Exhaust. The first Forge each combat adds the Blade to Hand and counts as card generation; it can be played again after drawing it back, and Forge scaling lasts for the combat.");
        if (mechanics.Generation)
            notes.Add("Generation payoffs can work with colorless cards, transformations, Debris (碎屑) and Minions. Debris is a 1-cost Exhaust Status card with no effect. Minion cards (仆从牌) are temporary playable cards. Native base forms: minion_strike (仆从打击) costs 0, deals 6 damage and draws 1; minion_sacrifice (仆从捐躯) costs 0 and gains 7 Block; minion_dive (仆从俯冲) costs 0 and deals 13 damage. All three Exhaust.");
        if (mechanics.Osty)
            notes.Add("Summon (召唤) brings back Osty (奥斯提) with the summoned HP, or increases both his current HP and Max HP by the summoned amount when already present, for this combat. Osty is an allied creature that absorbs remaining powered attack damage after the player's Block; excess damage beyond Osty's HP overflows to the player. His attacks need an explicit actor:osty damage action.");
        if (mechanics.Soul)
            notes.Add("Native base Souls (灵魂) cost 0, draw 2 and Exhaust.");
        if (mechanics.Doom)
            notes.Add("Doom (灾厄) is a non-decaying death threshold that ignores Block. At the end of the enemy turn—after the enemy has acted—an enemy dies if its Doom is at least its current HP.");
        if (mechanics.Status)
            notes.Add("Status cards such as Wound, Dazed, Slimed, Burn and Void can be generated as drawbacks or transformed into useful cards. Fuel (燃料, fuel) is a 0-cost Skill that gains 1 energy (2 upgraded) and Exhausts.");
        if (mechanics.Orbs)
        {
            notes.Add("Orbs occupy slots; channeling into full slots evokes the oldest orb. Channel, evoke and orb_passive are different actions. Orb values below are base values before Focus; Focus modifies Lightning/Frost values, Dark's growth and Glass's current value, but not Plasma.");
            notes.Add("- Lightning (闪电, lightning): passive deals 3 damage to a random enemy at turn end; evoke deals 8 to a random enemy.");
            notes.Add("- Frost (冰霜, frost): passive gains 2 Block at turn end; evoke gains 5 Block.");
            notes.Add("- Dark (黑暗, dark): starts with 6 stored damage; passive adds 6 at turn end; evoke deals stored damage to the lowest-HP enemy.");
            notes.Add("- Plasma (等离子, plasma): passive gains 1 energy at turn start; evoke gains 2 energy.");
            notes.Add("- Glass (玻璃, glass): starts at 4; passive deals its current Focus-modified value to ALL enemies at turn end; each positive activation (including orb_passive) reduces its base value by 1, minimum 0. Evoke deals twice its current Focus-modified value to ALL enemies.");
        }
        if (mechanics.Melodies)
            notes.Add("Wah (哇), Cho (啾) and Ki (叽) are Melodies granted by playing cards with those tags. Melodies have no passive effect on their own; they fuel cards and rules that check or trigger on them. As design tendencies, Wah favors damage, Cho favors Block, and Ki favors other effects such as draw, energy or card manipulation. These are not requirements. Each kind counts once and is available to the play that grants it. Melodies clear at turn change or when an effect makes you lose all Melodies.");
        if (mechanics.Emotions)
            notes.Add("Joy (喜悦) is a 0-cost Exhaust Skill that gains 1 energy and draws 1; Sadness (悲伤) is an unplayable Retain status.");
        if (mechanics.Stretch)
            notes.Add("Stretch (拉伸) adds +1 Block per stack to the next card that grants Block (applying to all Block instances of that card), persists across turns, and is then consumed.");
        if (mechanics.Archery)
            notes.Add("Archery / 射箭: Arrow capacity is total slots; available Arrows exclude ones away from the player. A player with zero arrow slots gains one when a Shoot card enters an active combat pile. Match card names and themes to the current character and deck (such as music and performance when paired with those themes), avoiding generic hunter or assassin imagery. Shooting uses one Arrow for the whole attack, including multiple hits. Aim (瞄准) adds +1 damage per stack to the next Shoot attack (applying to all its hits), persists across turns, and is then consumed. The Arrow impales the target and returns (1 Arrow per cycle) after 3 powered attack hits, enemy death, or an explicit Dislodge; impaling and dislodging deal no extra damage on their own.");
        return string.Join("\n", notes);
    }

    // Missing ascension in older/offline captures leaves variable quantities unspecified.
    public static string? MonsterMechanics(string id, int? ascension = null) => id switch
    {
        "LAGAVULIN_MATRIARCH" => "Has a sleep/setup window and Plating; later siphons player Strength/Dexterity while gaining Strength. Consider setup and sustained damage before debuffs accumulate.",
        "SOUL_FYSH" => "Applies Vulnerable and has an Intangible phase that limits each hit to 1 damage. Adds Beckon (呼唤) status cards to draw/discard piles: costs 1 to play, and loses 6 HP bypassing Block if held at turn end. Needs reliable defense and status-card handling.",
        "WATERFALL_GIANT" => "Builds Steam Eruption, which deals delayed damage after it is killed. Winning the damage race does not remove the need for defense.",
        "CEREMONIAL_BEAST" => $"Plow repeatedly deals high damage and gains Strength until remaining HP reaches its threshold{(ascension is null ? "" : $" ({(ascension >= 9 ? 160 : 150)} HP)")}, triggering a stun and removing Strength. Later applies Ringing to restrict card plays and continues scaling. Needs fast damage development, sustained defense and high value per card play.",
        "KIN_PRIEST" => "Fights with followers, applies Weak/Frail and scales Strength. Needs multi-target output and defense under stat debuffs.",
        "KIN_FOLLOWER" => "An enemy Minion that can gain Strength.",
        "VANTOM" => $"Starts with {(ascension is null ? "" : $"{(ascension >= 8 ? 9 : 8)} ")}Slippery stacks: each damaging hit that gets past Block loses one stack and has HP loss capped at 1 while stacks remain. Adds 3 Wounds to discard and gains Strength. Needs repeated damage instances, status tolerance and sustained output.",
        "AEONGLASS" => "Has Artifact, scales Strength, and Withering Presence adds Wither after repeated card plays. Wither damages the player if held at turn end. Consider efficient output and hand pollution rather than unlimited low-impact plays.",
        "QUEEN" => "Fights alongside one Torch Head Amalgam. Chains of Binding afflicts the first 3 eligible cards drawn each turn with Bound: only one Bound card can be played per turn; Bound clears at turn end. Extra draw provides unbound options beyond those 3 cards. Also applies Weak/Frail/Vulnerable. Needs draw capacity, sustained defense and output despite hand constraints.",
        "TORCH_HEAD_AMALGAM" => "An attacking enemy Minion accompanying the Queen, adding damage pressure.",
        "TEST_SUBJECT" => $"Revives through 3 phases, each with a separate HP pool{(ascension is null ? "" : $": {(ascension >= 8 ? "111/212/313" : "100/200/300")} HP")}. Phase 1 has Enrage, gaining Strength from player Skill plays. Phase 2 has rapidly growing multi-hit attacks; Painful Stabs adds Wounds to discard for hits with unblocked damage. Phase 3 introduces alternating Intangible protection and Burns. Needs sustained damage across the first two phases, multi-hit defense and status tolerance.",
        "PHANTASMAL_GARDENER" => "The elite encounter contains 4 gardeners together. Skittish gains Block on the first hit each turn; they also scale Strength. Consider multi-target damage or high damage to eliminate enemies quickly, plus defense against continually growing combined attack pressure.",
        "SKULKING_COLONY" => "Hardened Shell caps HP lost per turn; also scales Strength. One-turn burst cannot bypass the per-turn cap; plan repeated damage and defense.",
        "EXOSKELETON" => "Hard to Kill caps HP loss at 9 per damage instance. Damage absorbed by Block does not count toward this cap. Consider multiple hits and removing Block.",
        "TERROR_EEL" => "Has a half-HP stun threshold, applies Vulnerable and gains Vigor. Needs burst capacity and defense against amplified attacks.",
        "BYGONE_EFFIGY" => "Does not attack for its first 2 turns, then attacks every turn with high damage. Slow increases attack damage received with each card played that turn. Needs to use the opening window to set up quickly and deal damage.",
        "BYRDONIS" => "Territorial gains Strength each turn, creating continually increasing incoming damage. Needs fast setup into substantial damage and/or Block; slow development faces escalating survival pressure.",
        "PHROG_PARASITE" => "Infested summons 4 Wrigglers on death. Adds 3 Infection cards to discard: unplayable statuses that deal 3 blockable damage each if held at turn end. Needs fast damage to limit deck pollution and status handling; multi-target damage is useful for clearing the later summons.",
        "WRIGGLER" => "A follow-up enemy that can gain Strength.",
        "FLAIL_KNIGHT" => "An attacking member of the knight group that can gain Strength. Needs ways to handle high incoming damage or eliminate enemies quickly.",
        "SPECTRAL_KNIGHT" => "A member of the three-knight group. While alive, Hex makes the player's cards Ethereal, threatening loss of unplayed key cards. Needs ways to eliminate enemies quickly or tolerate Ethereal cards.",
        "MAGI_KNIGHT" => "A member of the three-knight group. While alive, Dampen downgrades the player's cards. Needs ways to eliminate enemies quickly or tolerate downgraded cards.",
        "MECHA_KNIGHT" => "Has Artifact and gains Strength. Debuff-dependent builds need ways to strip Artifact, and must prepare for high single-turn damage and Burns added to the deck.",
        "SOUL_NEXUS" => "Applies Weak and Vulnerable, pressuring both attack output and defense.",
        "CRUSHER" => "Part of a surrounding pair with Rocket; applies Weak/Frail. Crab Rage grants Strength and Block when its ally dies. Needs multi-target output and defense through the surviving ally's buff.",
        "ROCKET" => "Part of a surrounding pair with Crusher; gains Strength and has a high-damage single-turn attack. Crab Rage grants Strength and Block when its ally dies. Needs substantial burst defense and strong output.",
        "KNOWLEDGE_DEMON" => "Offers 3 successive two-choice penalties: take recurring end-of-turn damage (6, then 7, then 8 per turn for each accepted penalty), or respectively draw 1 fewer card, play at most 3 cards per turn, or have 1 less energy. Damage is blockable. Also heals and gains Strength with single/multi-hit attacks. Needs substantial consistent Block, or card/energy efficiency under the chosen penalties.",
        "THE_INSATIABLE" => "Introduces Frantic Escape cards. Needs encounter-specific hand management, with energy and draw capacity reserved for the forced response.",
        "ENTOMANCER" => "Personal Hive adds Dazed to the draw pile when hit by an Attack. More attack hits can pollute the deck; it also gains Strength.",
        "INFESTED_PRISM" => "Vital Spark afflicts Skills so playing them gives Tainted, increasing attack damage taken that turn. Block from non-Skill sources can reduce HP losses without triggering this penalty. Needs defense that limits reliance on repeated Skill plays.",
        "DECIMILLIPEDE_SEGMENT_FRONT" or "DECIMILLIPEDE_SEGMENT_MIDDLE" or "DECIMILLIPEDE_SEGMENT_BACK" => "One of 3 simultaneous segments (front, middle, back). Needs multi-target output and defense against combined pressure.",
        _ => null
    };

    public sealed record EncounterMember(string Id, int Count, string Role);

    // Reviewed starting lineups, never inferred from AllPossibleMonsters (which
    // also includes later summons). Omit unknown encounters instead of guessing.
    public static EncounterMember[]? InitialLineup(string id) => id switch
    {
        "KNIGHTS_ELITE" => [new("FLAIL_KNIGHT", 1, "attacker"), new("SPECTRAL_KNIGHT", 1, "ethereal debuff"), new("MAGI_KNIGHT", 1, "downgrade debuff")],
        "QUEEN_BOSS" => [new("QUEEN", 1, "boss"), new("TORCH_HEAD_AMALGAM", 1, "attacking minion")],
        "PHANTASMAL_GARDENERS_ELITE" => [new("PHANTASMAL_GARDENER", 4, "scaling attacker")],
        "THE_KIN_BOSS" => [new("KIN_PRIEST", 1, "leader"), new("KIN_FOLLOWER", 2, "minion")],
        "KAISER_CRAB_BOSS" => [new("CRUSHER", 1, "surrounding attacker"), new("ROCKET", 1, "surrounding attacker")],
        "DECIMILLIPEDE_ELITE" => [new("DECIMILLIPEDE_SEGMENT_FRONT", 1, "front"), new("DECIMILLIPEDE_SEGMENT_MIDDLE", 1, "middle"), new("DECIMILLIPEDE_SEGMENT_BACK", 1, "back")],
        "PHROG_PARASITE_ELITE" => [new("PHROG_PARASITE", 1, "initial enemy; 4 Wrigglers spawn on death")],
        _ => null
    };
}
