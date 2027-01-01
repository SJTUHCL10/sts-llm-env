namespace Forge.Core;

public static class MechanicCatalog
{
    public const int ProtocolVersion = 12;
    public static readonly string[] Powers = ["strength", "dexterity", "weak", "vulnerable", "frail", "poison", "doom", "focus", "vigor", "thorns", "plating", "intangible", "artifact", "buffer", "aim", "stretch"];
    // Generation policy only: keep the full catalog for existing saved definitions.
    public static readonly string[] OstyPowers = ["strength", "weak", "poison", "doom", "vigor", "intangible", "artifact", "buffer"];
    public static readonly string[] Cards = ["soul", "shiv", "wound", "dazed", "burn", "void", "slimed", "fuel", "debris", "minion_strike", "minion_sacrifice", "minion_dive", "sovereign_blade", "joy", "sadness"];
    public static readonly string[] Orbs = ["lightning", "frost", "dark", "plasma", "glass", "random"];
    public static readonly string[] Melodies = ["wah", "cho", "ki"];
    public static readonly string[] DeclaredTags = ["strike", "defend", "shiv", "minion", ..Melodies];
    public static readonly string[] FilterTags = [..DeclaredTags, "shoot", "osty_attack", "tarot"];
    public static readonly string[] Stats = ["hp", "max_hp", "gold", "enemy_count", "block", "power", "energy", "stars", "hand_size", "draw_size", "discard_size", "exhaust_size", "orb_count", "orb_capacity", "paid_energy", "paid_stars", "event_amount", "damage_dealt", "event_total_damage", "event_unblocked_damage", "event_paid_energy", "event_paid_stars", "event_target_count", "melody_count", "melody", "arrow_capacity", "arrows_available", "impaled_arrows", "result_count"];
}

public static class CardValidator
{
    public static CardDefinition Validate(CardDefinition card)
    {
        Require(card is not null, "Missing card.");
        Require(SafeText(card.Name, 40) && (card.Flavor is null || SafeText(card.Flavor, 160, true)), "Invalid plain-text name/flavor.");
        Require(Enum.IsDefined(card.Type) && Enum.IsDefined(card.Rarity), "Invalid type/rarity.");
        Require(card.Forms is { Length: 2 }, "Exactly two complete forms are required.");
        if (card.Tags is { } tags)
            Require(tags.All(MechanicCatalog.DeclaredTags.Contains) && tags.Length == tags.Distinct().Count(), "Invalid or duplicate card tag.");
        foreach (var form in card.Forms)
        {
            Require(form is not null && form.Cost is not null, "Missing form/cost.");
            var cost = form.Cost;
            Require(cost.Energy >= 0 && cost.Stars is not < 0, "Negative cost.");
            Require(form.Tags.Length <= 5 && form.Tags.Distinct().Count() == form.Tags.Length && form.Tags.All(Enum.IsDefined), "Invalid keywords.");
            Require(form.Listeners.Length <= 8 && form.Listeners.All(r => r is not null && r.Effects is not null), "At most 8 valid rules are allowed.");
            ValidateEffects(form.Immediate, false, new(), new());
            foreach (var rule in form.Listeners)
            {
                Require(rule is not null && rule.Trigger is not null && Enum.IsDefined(rule.Lifetime), "Invalid rule.");
                var trigger = rule.Trigger;
                Require(Enum.IsDefined(trigger.Event), "Invalid event.");
                Require(rule.Effects is { Length: >= 1 and <= 8 }, "A rule needs 1..8 actions.");
                Require(rule.Turns is null or > 0, "Invalid turn lifetime.");
                Require(rule.Lifetime != LifetimeKind.Combat || rule.Turns is null, "Combat lifetime has no turns.");
                Require(rule.Lifetime != LifetimeKind.NextTurn || trigger.Event == RuleEvent.TurnStart && rule.Turns is null, "Next-turn rules run at the next turn start once.");
                bool cardEvent = trigger.Event is RuleEvent.CardPlayed or RuleEvent.CardDrawn or RuleEvent.CardDiscarded or RuleEvent.CardExhausted or RuleEvent.CardGenerated;
                RuleEvents.Validate(trigger);
                ValidateFilter(trigger.Filter);
                if (trigger.Occurrence is { } occurrence)
                {
                    Require(cardEvent, "Occurrences currently require a card event.");
                    Require(Enum.IsDefined(occurrence.Within) && occurrence.First is null or > 0 && occurrence.Nth is null or > 0 && occurrence.Every is null or > 0, "Invalid occurrence.");
                    Require(new[] { occurrence.First, occurrence.Nth, occurrence.Every }.Count(v => v is not null) == 1, "Specify first, nth, or every.");
                }
                if (trigger.Limit is { } limit) Require(limit.Count > 0 && Enum.IsDefined(limit.Within), "Invalid successful-activation quota.");
                ValidateCondition(rule.Condition, true);
                ValidateEffects(rule.Effects, true, new(), new());
                ValidateEventUses(rule);
                Require(CardEffect.Flatten(rule.Effects).Count() <= 8, "A rule needs 1..8 actions including fatal actions.");
            }
            Require(form.AllEffects.Length is >= 1 and <= 24, "A form needs 1..24 actions including fatal actions.");
            Require(card.Type != ForgeCardType.Power || form.Listeners.Length > 0 || form.Immediate.Any(e => e.Kind is EffectKind.ApplyPower or EffectKind.GainArrowSlots), "Power needs a rule, native power or permanent combat arrow slots.");
            Require(card.Type != ForgeCardType.Power || !form.Tags.Contains(ForgeKeyword.Exhaust), "Power cannot exhaust.");
            Require(card.Type != ForgeCardType.Attack || form.Shoots || form.AllEffects.Any(e => e.Kind == EffectKind.Damage), "Attack needs damage.");
            Require(!form.Shoots || card.Type == ForgeCardType.Attack, "Only Attack cards can shoot arrows.");
        }
        Require(card.Forms[0].Shoots == card.Forms[1].Shoots && card.Forms[0].AttacksWithOsty == card.Forms[1].AttacksWithOsty,
            "Both forms must agree on shoot and osty_attack tags.");
        return card;
    }

    private static void ValidateEffects(CardEffect[] effects, bool triggered, HashSet<string> bindings, HashSet<string> results, int depth = 0)
    {
        Require(depth <= 6 && effects is { Length: <= 24 }, "Action nesting exceeds six or action group is too large.");
        foreach (var e in effects)
        {
            Require(e is not null && Enum.IsDefined(e.Kind), "Invalid action.");
            if (e.OnFatal is { } fatal)
            {
                Require(e.Kind is EffectKind.Damage or EffectKind.ShootArrow && fatal.Length > 0, "Only damage or shoot_arrow supports a nonempty on_fatal group.");
                ValidateEffects(fatal, triggered, new(bindings), new(results), depth + 1);
            }
            if (e.OnShoot is { } shot)
            {
                Require(e.Kind == EffectKind.ShootArrow && shot.Length > 0, "Only shoot_arrow supports a nonempty on_shoot group.");
                ValidateEffects(shot, triggered, new(bindings), new(results), depth + 1);
            }
            ValidateCondition(e.Condition, triggered, results: results);
            if (e.Repeat is not null) ValidateNumber(e.Repeat, triggered, false, results: results);
            if (e.Amount is not null) ValidateNumber(e.Amount, triggered, e.Kind is EffectKind.ApplyPower or EffectKind.OrbSlots, results: results);
            if (e.Count is not null) ValidateNumber(e.Count, triggered, false, results: results);
            if (e.Hits is not null) ValidateNumber(e.Hits, triggered, false, results: results);
            bool cards = e.Kind is EffectKind.Discard or EffectKind.Exhaust or EffectKind.Move or EffectKind.Select or EffectKind.Upgrade or EffectKind.Copy or EffectKind.Transform or EffectKind.Play or EffectKind.AddKeyword or EffectKind.RemoveKeyword or EffectKind.SetCost;
            bool orbTarget = e.Kind is EffectKind.Evoke or EffectKind.OrbPassive;
            if (!cards && e.Target is { } referenceTarget)
                Require(referenceTarget.Pile is null && referenceTarget.Pick is null && referenceTarget.Count is null && referenceTarget.Filter is null && referenceTarget.UpTo is null, "Creature/orb target cannot also select cards.");
            if (cards) ValidateCardTarget(e.Target, triggered, bindings, results);
            else if (orbTarget) Require(e.Target?.Ref is null or "first_orb" or "last_orb" or "all_orbs", "Invalid orb target.");
            else Require(e.Target is null || e.Target.Ref is "self" or "enemy" or "all_enemies" or "random_enemy" or "osty" or "event.target" or "event.targets" or "event.actor" or "event.source", "Invalid creature target.");
            if (e.Kind == EffectKind.Damage) Require(e.Target?.Ref is "enemy" or "all_enemies" or "random_enemy" or "event.target" or "event.targets" or "event.actor" or "event.source", "Damage needs an enemy/event target.");
            if (e.Kind == EffectKind.ShootArrow)
            {
                Require(!triggered, "shoot_arrow cannot be used in a rule.");
                Require(e.Target?.Ref is "enemy" or "random_enemy", "shoot_arrow requires target:enemy or random_enemy.");
                Require(e.Repeat is null, "shoot_arrow cannot repeat; use hits for multiple hits.");
            }
            if (e.Kind == EffectKind.DislodgeArrow)
                Require(e.Target?.Ref is "enemy" or "random_enemy" or "all_enemies" or "event.target" or "event.targets", "dislodge_arrow needs an enemy target.");
            if (e.Kind is EffectKind.Draw or EffectKind.GainEnergy or EffectKind.GainStars or EffectKind.GainGold or EffectKind.LoseGold or EffectKind.Summon or EffectKind.Forge or EffectKind.Channel or EffectKind.OrbSlots or EffectKind.GainArrowSlots or EffectKind.CreateCard)
                Require(e.Target?.Ref is null or "self" && e.Target?.Pile is null, "Player operation requires self.");
            Require(!triggered || e.Target?.Ref != "enemy", "Rule needs random/all enemies or event.target.");
            Require(triggered || e.Target?.Ref?.StartsWith("event.", StringComparison.Ordinal) != true, "Event target requires a rule.");
            Require(e.Actor is null || e.Kind == EffectKind.Damage && e.Actor == "osty", "Only damage supports an Osty actor.");
            Require(e.Power is null || e.Kind == EffectKind.ApplyPower, "power is only valid on apply_power.");
            Require(e.Orb is null || e.Kind == EffectKind.Channel, "orb is only valid on channel.");
            Require(e.Card is null || e.Kind is EffectKind.CreateCard or EffectKind.Transform, "card source requires create_card/transform.");
            Require(e.To is null || e.Kind is EffectKind.CreateCard or EffectKind.Copy or EffectKind.Move, "Unexpected destination.");
            Require(e.To is null || Enum.IsDefined(e.To.Value), "Invalid destination.");
            Require(e.Position is null || e.To == CardPileName.Draw && e.Position is "top" or "bottom" or "random", "Position requires draw destination.");
            Require(e.As is null || e.Kind is EffectKind.Select or EffectKind.Exhaust, "Only select and exhaust create bindings.");
            Require(e.Keyword is null || e.Kind is EffectKind.AddKeyword or EffectKind.RemoveKeyword, "Unexpected keyword.");
            Require(e.Until is null || e.Kind == EffectKind.SetCost || e.Kind == EffectKind.ApplyPower && e.Until == LifetimeKind.Turn && e.Power is "strength" or "focus"
                || e.Kind == EffectKind.AddKeyword && (e.Until == LifetimeKind.Combat || e.Until == LifetimeKind.Turn && e.Keyword is ForgeKeyword.Sly or ForgeKeyword.Retain), "Invalid modification lifetime.");
            Require(e.Remove is null || e.Kind == EffectKind.Evoke, "remove is only valid on evoke.");
            bool amount = e.Kind is EffectKind.Damage or EffectKind.Block or EffectKind.Draw or EffectKind.GainEnergy or EffectKind.GainStars or EffectKind.ApplyPower or EffectKind.SetCost or EffectKind.Summon or EffectKind.Forge or EffectKind.Channel or EffectKind.OrbSlots or EffectKind.Heal or EffectKind.LoseHp or EffectKind.GainMaxHp or EffectKind.LoseMaxHp or EffectKind.GainGold or EffectKind.LoseGold or EffectKind.ShootArrow or EffectKind.GainArrowSlots;
            Require(amount == (e.Amount is not null), "Action amount is missing or irrelevant.");
            Require(e.Count is null || e.Kind is EffectKind.CreateCard or EffectKind.Copy or EffectKind.DislodgeArrow, "count is only valid for create_card, copy or dislodge_arrow; use target.count for selection.");
            Require(e.Hits is null || e.Kind == EffectKind.ShootArrow, "hits requires shoot_arrow.");
            if (e.Kind == EffectKind.ApplyPower) Require(e.Power is not null && MechanicCatalog.Powers.Contains(e.Power), "Unknown native power.");
            if (e.Power is "aim" or "stretch") Require(e.Target?.Ref is null or "self", "Aim and Stretch apply to the owner.");
            if (e.Kind == EffectKind.Channel) Require(e.Orb is not null && MechanicCatalog.Orbs.Contains(e.Orb), "Unknown orb.");
            if (e.Kind is EffectKind.Move or EffectKind.CreateCard or EffectKind.Copy) Require(e.To is not null, "Destination required.");
            if (e.Kind is EffectKind.CreateCard or EffectKind.Transform) ValidateSource(e.Card);
            if (e.Kind is EffectKind.AddKeyword or EffectKind.RemoveKeyword) Require(e.Keyword is not null && Enum.IsDefined(e.Keyword.Value), "Keyword required.");
            if (e.Kind == EffectKind.SetCost) Require(e.Until is LifetimeKind.Turn or LifetimeKind.Combat, "Cost change requires turn/combat lifetime.");
            if (e.Kind == EffectKind.Select)
                Require(e.Condition is null && e.Repeat is null && e.As is not null, "select requires an unconditional, unrepeated binding.");
            if (e.As is { } name)
                Require(IsBindingName(name) && !bindings.Contains(name) && !results.Contains(name)
                    && (e.Kind == EffectKind.Select ? bindings : results).Add(name), "Invalid or duplicate effect binding.");
        }
    }
    private static bool IsBindingName(string name) => name.Length is > 0 and <= 24 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
    private static void ValidateCardTarget(EffectTarget? target, bool triggered, HashSet<string> bindings, HashSet<string> results)
    {
        Require(target is not null, "Card target required.");
        if (target.Ref is { } reference)
        {
            Require(target.Pile is null && target.Pick is null && target.Count is null && target.Filter is null && target.UpTo is null, "Reference cannot also select.");
            Require(reference == "this_card" || reference == "event.card" && triggered || reference.StartsWith("selected:", StringComparison.Ordinal) && bindings.Contains(reference[9..]), "Unknown/unbound card reference.");
            return;
        }
        Require(target.Pile is not null && Enum.IsDefined(target.Pile.Value) && target.Pick is not null && Enum.IsDefined(target.Pick.Value), "Pile and selection mode required.");
        Require(target.UpTo is null || target.Pick == SelectionMode.Choose, "up_to requires choose.");
        Require(target.Pick is not (SelectionMode.All or SelectionMode.Any) || target.Count is null, "All/any selection has no count.");
        if (target.Count is not null) ValidateNumber(target.Count, triggered, false, results: results);
        ValidateFilter(target.Filter);
    }
    public static void ValidateFilter(CardFilter? filter)
    {
        if (filter is null) return;
        Require(filter.Type is null or "attack" or "skill" or "power" or "status" or "curse", "Unknown filter type.");
        Require(filter.Id is null || MechanicCatalog.Cards.Contains(filter.Id), "Unknown card alias.");
        Require(filter.Cost is null or >= 0 && (filter.Rarity is null || Enum.IsDefined(filter.Rarity.Value)) && (filter.Keyword is null || Enum.IsDefined(filter.Keyword.Value)), "Invalid filter.");
        Require(filter.MinCost is null or >= 0 && filter.MaxCost is null or >= 0
            && (filter.MinCost is null || filter.MaxCost is null || filter.MinCost <= filter.MaxCost)
            && (filter.Cost is null || filter.MinCost is null && filter.MaxCost is null), "Invalid cost range.");
        Require(filter.Tag is null || MechanicCatalog.FilterTags.Contains(filter.Tag), "Unknown card tag.");
    }
    private static void ValidateSource(CardSource? source)
    {
        Require(source is not null, "Missing card source.");
        if (source.Id is not null) Require(source.Pool is null && MechanicCatalog.Cards.Contains(source.Id) && source.Pick is null && source.Filter is null && source.Options is null
            && (source.Id != "sadness" || source.Upgraded != true), "Invalid fixed card source.");
        else
        {
            Require(source.Pool is null or "character" or "colorless" && source.Pick is SelectionMode.Random or SelectionMode.Choose, "Invalid source pool/selection.");
            Require(source.Options is null || source.Pick == SelectionMode.Choose && source.Options is >= 1 and <= 10, "Invalid discovery options.");
            ValidateFilter(source.Filter);
            Require(source.Pool is null || source.Filter?.Tag is not ("minion" or "tarot"),
                "Minions and Tarot cards require an omitted pool.");
        }
    }
    public static void ValidateNumber(NumberExpression expression, bool triggered = false, bool signed = true, int depth = 0, IReadOnlySet<string>? results = null)
    {
        Require(expression is not null && depth <= 6, "Expression nesting exceeds six.");
        int choices = (expression.Value is not null ? 1 : 0) + (expression.Stat is not null ? 1 : 0) + (expression.Add is not null ? 1 : 0) + (expression.Sub is not null ? 1 : 0) + (expression.Mul is not null ? 1 : 0) + (expression.Div is not null ? 1 : 0)
            + (expression.Mod is not null ? 1 : 0) + (expression.Abs is not null ? 1 : 0);
        Require(choices == 1, "Numeric expression needs exactly one operation.");
        if (expression.Value is decimal value) Require((signed || value >= 0) && expression.Of is null && expression.Id is null, "Invalid literal.");
        else if (expression.Stat is { } stat)
        {
            Require(MechanicCatalog.Stats.Contains(stat) && expression.Of is null or "self" or "target" or "enemy" or "all_enemies" or "osty" or "event.actor" or "event.source" or "event.target" or "event.targets", "Invalid stat reference.");
            Require(!triggered || expression.Of != "enemy", "Rules cannot read the selected enemy.");
            Require(expression.Of is null || stat is "hp" or "max_hp" or "block" or "power" or "impaled_arrows", "Only creature stats have a subject.");
            if (stat == "impaled_arrows") Require(expression.Of is "target" or "enemy" or "all_enemies" or "event.target" or "event.targets", "impaled_arrows needs a target subject.");
            Require(!stat.StartsWith("event_", StringComparison.Ordinal) && expression.Of?.StartsWith("event.", StringComparison.Ordinal) != true || triggered, "Event facts require a rule.");
            Require(stat switch
            {
                "power" => MechanicCatalog.Powers.Contains(expression.Id),
                "melody" => MechanicCatalog.Melodies.Contains(expression.Id),
                "result_count" => expression.Id is { } id && results?.Contains(id) == true,
                _ => expression.Id is null
            }, "Invalid stat ID or unbound result.");
        }
        else
        {
            Require(expression.Of is null && expression.Id is null, "Arithmetic cannot specify a subject.");
            var children = expression.Children;
            if (expression.Abs is null)
                Require(expression.Add is not null || expression.Mul is not null ? children.Length is >= 2 and <= 4 : children.Length == 2, "Invalid expression arity.");
            foreach (var child in children) ValidateNumber(child, triggered, true, depth + 1, results);
            Require((expression.Div ?? expression.Mod)?[1].Value != 0, "Division or remainder by zero.");
        }
    }
    public static void ValidateCondition(EffectCondition? condition, bool triggered, int depth = 0, IReadOnlySet<string>? results = null)
    {
        if (condition is null) return;
        Require(depth <= 6, "Condition nesting exceeds six.");
        Require((condition.Op is not null ? 1 : 0) + (condition.All is not null ? 1 : 0) + (condition.Any is not null ? 1 : 0) + (condition.Not is not null ? 1 : 0) == 1, "Condition needs exactly one operation.");
        if (condition.Op is { } op)
        {
            Require(Enum.IsDefined(op) && condition.Left is not null && condition.Right is not null, "Invalid comparison.");
            ValidateNumber(condition.Left, triggered, results: results); ValidateNumber(condition.Right, triggered, results: results);
        }
        else
        {
            Require(condition.Left is null && condition.Right is null, "Irrelevant comparison operands.");
            var children = condition.All ?? condition.Any ?? [condition.Not!];
            Require(children.Length is >= 1 and <= 4 && children.All(c => c is not null), "Invalid boolean arity.");
            foreach (var child in children) ValidateCondition(child, triggered, depth + 1, results);
        }
    }
    private static void ValidateEventUses(CardRule rule)
    {
        void Number(NumberExpression? n)
        {
            if (n is null) return;
            if (n.Stat is "event_paid_energy" or "event_paid_stars") Require(RuleEvents.CarriesResources(rule.Trigger.Event), "Event resources require card_played.");
            if (n.Stat is "event_total_damage" or "event_unblocked_damage") Require(rule.Trigger.Event is RuleEvent.DamageGiven or RuleEvent.DamageReceived, "Damage facts require a damage event.");
            foreach (var child in n.Children) Number(child);
        }
        void Condition(EffectCondition? c)
        {
            if (c is null) return;
            Number(c.Left); Number(c.Right);
            foreach (var child in c.All ?? c.Any ?? (c.Not is null ? [] : [c.Not])) Condition(child);
        }
        Condition(rule.Condition);
        foreach (var e in CardEffect.Flatten(rule.Effects))
        {
            Number(e.Amount); Number(e.Repeat); Number(e.Count); Number(e.Hits); Number(e.Target?.Count); Condition(e.Condition);
        }
    }
    private static bool SafeText(string? value, int max, bool empty = false) => value is not null && value.Length <= max && (empty || !string.IsNullOrWhiteSpace(value)) && !value.Any(c => char.IsControl(c) || c is '[' or ']' or '{' or '}' or '<' or '>');
    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message) { if (!condition) throw new FormatException(message); }
}
