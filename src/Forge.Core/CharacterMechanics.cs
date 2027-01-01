using System.Text.Json;

namespace Forge.Core;

[Flags]
public enum Mechanic
{
    None = 0,
    Poison = 1 << 0, Shiv = 1 << 1, Sly = 1 << 2,
    Stars = 1 << 3, Forge = 1 << 4, Generation = 1 << 5,
    Osty = 1 << 6, Soul = 1 << 7, Doom = 1 << 8,
    Orbs = 1 << 9, Status = 1 << 10,
    Melodies = 1 << 11, Emotions = 1 << 12, Stretch = 1 << 13, Archery = 1 << 14, Tarot = 1 << 15,
    Silent = Poison | Shiv | Sly,
    Regent = Stars | Forge | Generation,
    Necrobinder = Osty | Soul | Doom,
    Defect = Orbs | Status,
    Fool = Melodies | Emotions | Stretch | Archery | Tarot,
    All = Silent | Regent | Necrobinder | Defect | Fool
}

public sealed record CharacterMechanics(Mechanic Enabled = Mechanic.None)
{
    public bool Poison => Enabled.HasFlag(Mechanic.Poison);
    public bool Shiv => Enabled.HasFlag(Mechanic.Shiv);
    public bool Sly => Enabled.HasFlag(Mechanic.Sly);
    public bool Stars => Enabled.HasFlag(Mechanic.Stars);
    public bool Forge => Enabled.HasFlag(Mechanic.Forge);
    public bool Generation => Enabled.HasFlag(Mechanic.Generation);
    public bool Osty => Enabled.HasFlag(Mechanic.Osty);
    public bool Soul => Enabled.HasFlag(Mechanic.Soul);
    public bool Doom => Enabled.HasFlag(Mechanic.Doom);
    public bool Orbs => Enabled.HasFlag(Mechanic.Orbs);
    public bool Status => Enabled.HasFlag(Mechanic.Status);
    public bool Melodies => Enabled.HasFlag(Mechanic.Melodies);
    public bool Emotions => Enabled.HasFlag(Mechanic.Emotions);
    public bool Stretch => Enabled.HasFlag(Mechanic.Stretch);
    public bool Tarot => Enabled.HasFlag(Mechanic.Tarot);
    public bool Archery => Enabled.HasFlag(Mechanic.Archery);

    public static CharacterMechanics FromRun(JsonElement run) => Resolve(run, new());

    public static CharacterMechanics Resolve(JsonElement run, MechanicsConfig settings)
    {
        var enabled = settings.Selected();
        if (settings.Mode == MechanicsMode.CustomOnly) return new(enabled);
        if (settings.Mode == MechanicsMode.Auto) enabled = CharacterDefaults(Text(run, "character"));
        if (run.ValueKind != JsonValueKind.Object) return new(enabled);
        return Expand(run, enabled);
    }

    private static Mechanic CharacterDefaults(string? character) => character switch
    {
        "SILENT" => Mechanic.Silent,
        "REGENT" => Mechanic.Regent,
        "NECROBINDER" => Mechanic.Necrobinder,
        "DEFECT" => Mechanic.Defect,
        "FOOL" => Mechanic.Fool,
        _ => Mechanic.None
    };

    private static CharacterMechanics Expand(JsonElement run, Mechanic enabled)
    {
        if (run.TryGetProperty("relics", out var relics) && relics.ValueKind == JsonValueKind.Array
            && relics.EnumerateArray().Any(r => Text(r, "id") == "PRISMATIC_GEM")) return new(Mechanic.All);
        if (run.TryGetProperty("deck", out var deck) && deck.ValueKind == JsonValueKind.Array)
            foreach (var card in deck.EnumerateArray())
            {
                if (card.ValueKind != JsonValueKind.Object || Text(card, "origin") == "generated"
                    || card.TryGetProperty("generated_definition", out var definition) && definition.ValueKind != JsonValueKind.Null) continue;
                enabled |= NativeCardMechanics.For(card, Text(card, "id"));
            }
        return new(enabled);
    }

    private static string? Text(JsonElement value, string property) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(property, out var item)
        && item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    public bool AllowsPower(string id) => id switch
    {
        "poison" => Poison, "doom" => Doom, "focus" => Orbs,
        "aim" => Archery, "stretch" => Stretch, _ => true
    };

    public bool AllowsCard(string id) => id switch
    {
        "soul" => Soul, "shiv" => Shiv, "joy" or "sadness" => Emotions,
        "wound" or "dazed" or "slimed" or "burn" or "void" or "fuel" => Status,
        "debris" or "minion_strike" or "minion_sacrifice" or "minion_dive" => Generation,
        "sovereign_blade" => Forge, _ => true
    };

    public bool AllowsTag(string tag) => tag switch
    {
        "shiv" => Shiv, "minion" => Generation, "osty_attack" => Osty,
        "wah" or "cho" or "ki" => Melodies, "shoot" => Archery, "tarot" => Tarot, _ => true
    };

    public bool AllowsEvent(RuleEvent kind) => kind switch
    {
        RuleEvent.CardDiscarded => Sly,
        RuleEvent.Forged => Forge,
        RuleEvent.StarsGained or RuleEvent.StarsSpent => Stars,
        RuleEvent.Summoned => Osty,
        RuleEvent.OrbChanneled or RuleEvent.OrbEvoked => Orbs,
        RuleEvent.MelodyGained => Melodies,
        _ when RuleEvents.IsArrowEvent(kind) => Archery,
        _ => true
    };

    public bool AllowsStat(string stat) => stat switch
    {
        "stars" or "paid_stars" or "event_paid_stars" => Stars,
        "orb_count" or "orb_capacity" => Orbs,
        "melody_count" or "melody" => Melodies,
        "arrow_capacity" or "arrows_available" or "impaled_arrows" => Archery,
        _ => true
    };

    public CardDefinition ValidateGenerated(CardDefinition card)
    {
        // Models sometimes echo observed metadata. Only discard a redundant inferred tag.
        if (card?.Tags is not { } tags || !tags.Any(tag => tag is "shoot" or "osty_attack"))
            return Validate(card!);
        if (tags.Distinct().Count() != tags.Length) throw new FormatException("Duplicate card tag.");
        var declared = tags.Where(tag => tag is not ("shoot" or "osty_attack")).ToArray();
        var normalized = Validate(card with { Tags = declared.Length == 0 ? null : declared });
        if (tags.Except(normalized.EffectiveTags).Any())
            throw new FormatException("Inferred tags must match the effects of both forms.");
        return normalized;
    }

    public CardDefinition Validate(CardDefinition card)
    {
        CardValidator.Validate(card);
        if (card.EffectiveTags.Any(tag => !AllowsTag(tag))) Unavailable();
        foreach (var form in card.Forms)
        {
            if (!Stars && (form.Cost.Stars is not null || form.Cost.StarsX == true)) Unavailable();
            if (!Sly && form.Tags.Contains(ForgeKeyword.Sly)) Unavailable();
            foreach (var effect in form.AllEffects)
            {
                if (effect.Target?.Ref == "osty")
                {
                    if (effect.Kind == EffectKind.Block) throw new FormatException("Osty's block cannot absorb redirected attack damage.");
                    if (effect.Kind == EffectKind.ApplyPower && !MechanicCatalog.OstyPowers.Contains(effect.Power!))
                        throw new FormatException("Native power has no supported effect on Osty.");
                }
                if (effect.Power is { } power && !AllowsPower(power) || effect.Card?.Id is { } id && !AllowsCard(id)
                    || effect.Kind == EffectKind.GainStars && !Stars || effect.Kind == EffectKind.Forge && !Forge
                    || (effect.Kind == EffectKind.Summon || effect.Actor == "osty" || effect.Target?.Ref == "osty") && !Osty
                    || effect.Kind is EffectKind.Channel or EffectKind.Evoke or EffectKind.OrbPassive or EffectKind.OrbSlots && !Orbs
                    || effect.Kind is EffectKind.ShootArrow or EffectKind.GainArrowSlots or EffectKind.DislodgeArrow && !Archery
                    || effect.Keyword == ForgeKeyword.Sly && !Sly) Unavailable();
                CheckFilter(effect.Target?.Filter); CheckFilter(effect.Card?.Filter);
                CheckNumber(effect.Amount); CheckNumber(effect.Repeat); CheckNumber(effect.Count); CheckNumber(effect.Hits); CheckNumber(effect.Target?.Count); CheckCondition(effect.Condition);
            }
            foreach (var rule in form.Listeners)
            {
                if (!AllowsEvent(rule.Trigger.Event)) Unavailable();
                if (rule.Trigger.Where is { } w && (w.Power is { } power && !AllowsPower(power)
                    || (w.Orb is not null || w.SourceKind == "orb") && !Orbs
                    || (w.Actor is "osty" or "self_or_osty" || w.Target is "osty" or "self_or_osty" || w.Source is "osty" or "self_or_osty") && !Osty)) Unavailable();
                CheckFilter(rule.Trigger.Filter); CheckCondition(rule.Condition);
            }
        }
        return card;
    }
    private void CheckFilter(CardFilter? filter)
    {
        if (filter?.Type == "status" && !Status || filter?.Id is { } id && !AllowsCard(id) || filter?.Keyword == ForgeKeyword.Sly && !Sly
            || filter?.Tag is { } tag && !AllowsTag(tag)) Unavailable();
    }
    private void CheckNumber(NumberExpression? number)
    {
        if (number is null) return;
        if (number.Of == "osty" && !Osty || number.Stat == "power" && !AllowsPower(number.Id!)
            || number.Stat is { } stat && !AllowsStat(stat)) Unavailable();
        foreach (var child in number.Children) CheckNumber(child);
    }
    private void CheckCondition(EffectCondition? condition)
    {
        if (condition is null) return;
        CheckNumber(condition.Left); CheckNumber(condition.Right);
        foreach (var child in condition.All ?? condition.Any ?? (condition.Not is null ? [] : new[] { condition.Not })) CheckCondition(child);
    }
    private static void Unavailable() => throw new FormatException("Mechanic is unavailable in this run.");
}
