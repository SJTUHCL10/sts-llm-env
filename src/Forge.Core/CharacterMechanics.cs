using System.Text.Json;
namespace Forge.Core;

public sealed record CharacterMechanics(bool Poison, bool Stars, bool Necrobinder = false, bool Defect = false, bool Fool = false, bool Arrows = false)
{
    public static CharacterMechanics FromRun(JsonElement run)
    {
        bool silent = HasId(run, "character", "SILENT"), regent = HasId(run, "character", "REGENT"),
            necro = HasId(run, "character", "NECROBINDER"), defect = HasId(run, "character", "DEFECT"),
            fool = HasId(run, "character", "FOOL");
        bool arrows = fool;
        if (run.ValueKind == JsonValueKind.Object)
        {
            if (run.TryGetProperty("relics", out var relics) && relics.ValueKind == JsonValueKind.Array && relics.EnumerateArray().Any(r => HasId(r, "id", "PRISMATIC_GEM")))
                silent = regent = necro = defect = fool = true;
            if (run.TryGetProperty("deck", out var deck) && deck.ValueKind == JsonValueKind.Array)
                foreach (var card in deck.EnumerateArray())
                {
                    if (HasId(card, "origin", "generated") || card.ValueKind == JsonValueKind.Object && card.TryGetProperty("generated_definition", out var definition) && definition.ValueKind != JsonValueKind.Null) continue;
                    silent |= HasId(card, "pool", "SILENT_CARD_POOL"); regent |= HasId(card, "pool", "REGENT_CARD_POOL");
                    necro |= HasId(card, "pool", "NECROBINDER_CARD_POOL"); defect |= HasId(card, "pool", "DEFECT_CARD_POOL");
                    fool |= HasId(card, "pool", "FOOL_CARD_POOL") || HasId(card, "id", "JOY") || HasId(card, "id", "SADNESS");
                    arrows |= HasId(card, "id", "QUIVER") || HasId(card, "id", "BLOT_OUT_THE_SKY")
                        || card.ValueKind == JsonValueKind.Object && card.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array
                        && tags.EnumerateArray().Any(tag => tag.ValueKind == JsonValueKind.String && tag.GetString() is "shoot" or "Shoot");
                }
        }
        return new(silent, regent, necro, defect, fool, arrows);
    }
    public bool AllowsPower(string id) => id switch { "poison" => Poison, "doom" => Necrobinder, "focus" => Defect, "aim" => Arrows, "stretch" => Fool, _ => true };
    public bool AllowsCard(string id) => id switch
    {
        "soul" => Necrobinder, "shiv" => Poison, "fuel" => Defect, "joy" or "sadness" => Fool,
        "debris" or "minion_strike" or "minion_sacrifice" or "minion_dive" or "sovereign_blade" => Stars, _ => true
    };
    public bool AllowsTag(string tag) => tag switch
    {
        "shiv" => Poison, "minion" => Stars, "osty_attack" => Necrobinder,
        "wah" or "cho" or "ki" => Fool, "shoot" => Arrows, _ => true
    };
    public bool AllowsStat(string stat) => stat switch
    {
        "stars" or "paid_stars" or "event_paid_stars" => Stars,
        "orb_count" or "orb_capacity" => Defect,
        "melody_count" or "melody" => Fool,
        "arrow_capacity" or "arrows_available" or "impaled_arrows" => Arrows,
        _ => true
    };
    public CardDefinition ValidateGenerated(CardDefinition card)
    {
        // Models sometimes echo observed metadata. Only discard a redundant inferred tag.
        if (card?.Tags is { } tags && tags.Count(tag => tag == "shoot") == 1)
        {
            var declared = tags.Where(tag => tag != "shoot").ToArray();
            var normalized = Validate(card with { Tags = declared.Length == 0 ? null : declared });
            if (!normalized.Forms[0].Shoots) throw new FormatException("shoot requires shoot_arrow in both forms.");
            return normalized;
        }
        return Validate(card!);
    }

    public CardDefinition Validate(CardDefinition card)
    {
        CardValidator.Validate(card);
        if (card.EffectiveTags.Any(tag => !AllowsTag(tag))) Unavailable();
        foreach (var form in card.Forms)
        {
            if (!Stars && (form.Cost.Stars is not null || form.Cost.StarsX == true)) Unavailable();
            if (!Poison && form.Tags.Contains(ForgeKeyword.Sly)) Unavailable();
            foreach (var effect in form.AllEffects)
            {
                if (effect.Target?.Ref == "osty")
                {
                    if (effect.Kind == EffectKind.Block) throw new FormatException("Osty's block cannot absorb redirected attack damage.");
                    if (effect.Kind == EffectKind.ApplyPower && !MechanicCatalog.OstyPowers.Contains(effect.Power!))
                        throw new FormatException("Native power has no supported effect on Osty.");
                }
                if (effect.Power is { } power && !AllowsPower(power) || effect.Card?.Id is { } id && !AllowsCard(id)
                    || effect.Kind is EffectKind.GainStars or EffectKind.Forge && !Stars
                    || (effect.Kind == EffectKind.Summon || effect.Actor == "osty" || effect.Target?.Ref == "osty") && !Necrobinder
                    || effect.Kind is EffectKind.Channel or EffectKind.Evoke or EffectKind.OrbPassive or EffectKind.OrbSlots && !Defect
                    || effect.Kind is EffectKind.ShootArrow or EffectKind.GainArrowSlots or EffectKind.DislodgeArrow && !Arrows
                    || effect.Keyword == ForgeKeyword.Sly && !Poison) Unavailable();
                CheckFilter(effect.Target?.Filter); CheckFilter(effect.Card?.Filter);
                CheckNumber(effect.Amount); CheckNumber(effect.Repeat); CheckNumber(effect.Count); CheckNumber(effect.Hits); CheckNumber(effect.Target?.Count); CheckCondition(effect.Condition);
            }
            foreach (var rule in form.Listeners)
            {
                if (rule.Trigger.Event == RuleEvent.Summoned && !Necrobinder || rule.Trigger.Event is RuleEvent.OrbChanneled or RuleEvent.OrbEvoked && !Defect) Unavailable();
                if (rule.Trigger.Event is RuleEvent.Forged or RuleEvent.StarsGained or RuleEvent.StarsSpent && !Stars) Unavailable();
                if (rule.Trigger.Event == RuleEvent.MelodyGained && !Fool || RuleEvents.IsArrowEvent(rule.Trigger.Event) && !Arrows) Unavailable();
                if (rule.Trigger.Where is { } w && (w.Power is { } power && !AllowsPower(power)
                    || w.Orb is not null && !Defect || (w.Actor is "osty" or "self_or_osty" || w.Target is "osty" or "self_or_osty" || w.Source is "osty" or "self_or_osty") && !Necrobinder)) Unavailable();
                CheckFilter(rule.Trigger.Filter); CheckCondition(rule.Condition);
            }
        }
        return card;
    }
    private void CheckFilter(CardFilter? filter)
    {
        if (filter?.Id is { } id && !AllowsCard(id) || filter?.Keyword == ForgeKeyword.Sly && !Poison
            || filter?.Tag is { } tag && !AllowsTag(tag)) Unavailable();
    }
    private void CheckNumber(NumberExpression? number)
    {
        if (number is null) return;
        if (number.Of == "osty" && !Necrobinder || number.Stat == "power" && !AllowsPower(number.Id!)
            || number.Stat is { } stat && !AllowsStat(stat)) Unavailable();
        foreach (var child in number.Add ?? number.Sub ?? number.Mul ?? number.Div ?? []) CheckNumber(child);
    }
    private void CheckCondition(EffectCondition? condition)
    {
        if (condition is null) return;
        CheckNumber(condition.Left); CheckNumber(condition.Right);
        foreach (var child in condition.All ?? condition.Any ?? (condition.Not is null ? [] : new[] { condition.Not })) CheckCondition(child);
    }
    private static void Unavailable() => throw new FormatException("Mechanic is unavailable in this run.");
    private static bool HasId(JsonElement value, string property, string id) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(property, out var item) && item.ValueKind == JsonValueKind.String && item.GetString() == id;
}
