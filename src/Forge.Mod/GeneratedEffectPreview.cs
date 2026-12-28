using Forge.Core;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
namespace Forge.Mod;

internal static class GeneratedEffectPreview
{
    internal static bool CanResolve(NeowGeneratedCard card, int index) => card.ActiveForm.IsImmediateRoot(index)
        && card.Owner?.PlayerCombatState is not null && card.Pile?.Type is PileType.Hand or PileType.Play;
    // Listener rewards come from a power, even when a Skill installed the listener.
    internal static ValueProp BlockProps(bool triggered) => triggered ? ValueProp.Unpowered : ValueProp.Move;
    internal static ValueProp DamageProps(CardEffect effect) => effect.Kind == EffectKind.ShootArrow ? ValueProp.Move | ValueProp.FromArrow : ValueProp.Move;
    internal static bool NeedsActionResult(NumberExpression? number) => number is not null && (number.Stat == "result_count"
        || (number.Add ?? number.Sub ?? number.Mul ?? number.Div)?.Any(NeedsActionResult) == true);
    internal static decimal EnchantBlock(NeowGeneratedCard card, decimal amount)
    {
        if (card.Enchantment is { } enchantment) { amount += enchantment.EnchantBlockAdditive(amount); amount *= enchantment.EnchantBlockMultiplicative(amount); }
        return Math.Max(0, amount);
    }
    internal static decimal Modify(NeowGeneratedCard card, CardEffect effect, decimal amount, Creature? target, CardPreviewMode mode, bool hooks, bool triggered)
    {
        if (effect.Kind is EffectKind.Damage or EffectKind.ShootArrow)
        {
            var props = !triggered && card.Type == CardType.Attack ? DamageProps(effect) : ValueProp.Unpowered;
            var dealer = effect.Actor == "osty" ? card.Owner?.Osty : card.Owner?.Creature;
            if (!hooks && !triggered && card.Enchantment is { } enchantment)
            { amount += enchantment.EnchantDamageAdditive(amount, props); amount *= enchantment.EnchantDamageMultiplicative(amount, props); }
            if (hooks)
            {
                var run = card.Owner!.RunState;
                amount = Hook.ModifyDamage(run, card.CombatState, target, dealer, amount, props, triggered ? null : card, null, ModifyDamageHookType.All, mode, out _);
                if (!triggered && target is not null)
                    amount = CreatureCmd.GetDamageResultsPreview(run, card.CombatState, target,
                            Math.Max(0, amount), props, dealer, card, DamagePreviewTiming.Immediate)
                        .Sum(result => result.TotalDamage + result.OverkillDamage);
            }
        }
        else if (effect.Kind == EffectKind.Block)
        {
            amount = Math.Max(0, amount);
            if (hooks) amount = Hook.ModifyBlock(card.CombatState!, card.Owner.Creature, amount, BlockProps(triggered), triggered ? null : card, null, out _);
            else if (!triggered) amount = EnchantBlock(card, amount);
        }
        return effect.Kind switch
        {
            EffectKind.Draw => decimal.Ceiling(Math.Max(0, amount)),
            EffectKind.Forge or EffectKind.Channel or EffectKind.SetCost or EffectKind.GainArrowSlots => EffectRules.Count(amount),
            EffectKind.OrbSlots => EffectRules.Integer(amount),
            EffectKind.ApplyPower => amount,
            _ => Math.Max(0, amount)
        };
    }
    internal static void Update(NeowGeneratedCard card, int index, DynamicVar variable, CardPreviewMode mode, Creature? target, bool runGlobalHooks)
    {
        var effect = card.ActiveForm.AllEffects[index];
        // The hovered enemy belongs to the play, not to a separately rolled shot.
        var recipient = effect.Target?.Ref == "random_enemy" ? null : target;
        bool triggered = index >= card.ActiveForm.ImmediateEffects.Length;
        variable.EnchantedValue = Modify(card, effect, variable.BaseValue, recipient, mode, false, triggered);
        decimal amount = variable.BaseValue;
        if (runGlobalHooks && card.Owner?.PlayerCombatState is not null && (card.ActiveForm.IsImmediateRoot(index) || effect.Amount?.Value is not null)) amount = Resolve(card, index, target, mode);
        variable.PreviewValue = Modify(card, effect, amount, recipient, mode, runGlobalHooks, triggered);
    }
    // Deterministic preceding resource effects only. Do not consume RNG, choose cards, channel or apply powers in previews.
    internal static decimal Resolve(NeowGeneratedCard card, int index, Creature? target, CardPreviewMode mode, NumberExpression? quantity = null)
    {
        var owner = card.Owner;
        var state = owner.PlayerCombatState!;
        int hand = PileType.Hand.GetPile(owner).Cards.Count, stars = state.Stars, energy = state.Energy;
        int gold = owner.Gold;
        int arrowCapacity = state.Arrows.Count, arrowsAvailable = state.AvailableArrowCount;
        decimal hp = owner.Creature.CurrentHp, maxHp = owner.Creature.MaxHp;
        decimal block = owner.Creature.Block;
        bool inHand = card.Pile?.Type == PileType.Hand;
        int paidEnergy = card.EnergyCost.CostsX ? energy : Math.Min(energy, card.EnergyCost.GetWithModifiers(CostModifiers.All));
        int paidStars = card.HasStarCostX ? stars : Math.Min(stars, Math.Max(0, card.GetStarCostWithModifiers()));
        if (inHand) { hand--; stars -= paidStars; energy -= paidEnergy; }
        var context = new GeneratedExecutionContext(card, new MegaCrit.Sts2.Core.GameActions.Multiplayer.BlockingPlayerChoiceContext()) { PreviewEnemy = target };
        Creature? Recipient(CardEffect effect) => effect.Target?.Ref switch
        {
            "random_enemy" => null, "osty" => owner.Osty, null or "self" => owner.Creature, _ => target
        };
        Creature? recipient = target;
        bool HasMelody(CardTag tag) => (inHand && card.Tags.Contains(tag))
            || owner.Creature.CombatState is not null && MelodyCmd.HasMelody(owner, tag);
        decimal Read(NumberExpression n) => n.Stat switch
        {
            "hand_size" => hand, "stars" => stars, "energy" => energy,
            "gold" => gold,
            "melody_count" => NativeMechanics.Melodies.Count(melody => HasMelody(melody.Tag)),
            "melody" => HasMelody(NativeMechanics.Tag(n.Id!)) ? 1 : 0,
            "arrow_capacity" => arrowCapacity, "arrows_available" => arrowsAvailable,
            "hp" when n.Of is null or "self" => hp,
            "max_hp" when n.Of is null or "self" => maxHp,
            "paid_energy" => paidEnergy, "paid_stars" => paidStars,
            "block" when n.Of is null or "self" => block,
            _ => context.Read(n, recipient)
        };
        decimal Amount(CardEffect effect, int slot) => effect.Amount?.Value is not null ? card.DynamicVars[$"E{slot}"].BaseValue
            : card.DynamicVars[$"E{slot}"].BaseValue + EffectRules.Evaluate(effect.Amount, Read);
        if (inHand && card.ActiveForm.IsImmediateRoot(index))
        {
            int slot = 0;
            foreach (var preceding in card.ActiveForm.Immediate)
            {
                int i = slot;
                if (i >= index) break;
                slot += CardEffect.Flatten([preceding]).Count();
                recipient = target;
                int repetitions = EffectRules.Count(EffectRules.Evaluate(preceding.Repeat, Read, 1));
                recipient = Recipient(preceding);
                if (!EffectRules.Matches(preceding.Condition, Read)) continue;
                if (repetitions > 4096) break;
                for (int r = 0; r < repetitions; r++)
                {
                    decimal amount = Math.Max(0, Amount(preceding, i));
                    switch (preceding.Kind)
                    {
                        case EffectKind.Block when preceding.Target?.Ref is null or "self": block = Math.Min(999999999m, block + decimal.Floor(Modify(card, preceding, amount, target, mode, true, false))); break;
                        case EffectKind.GainStars: stars = (int)Math.Min(int.MaxValue, stars + amount); break;
                        case EffectKind.GainEnergy: energy = (int)Math.Min(999999999m, energy + amount); break;
                        case EffectKind.GainArrowSlots:
                            int gainedSlots = Math.Min(4096, EffectRules.Count(amount));
                            arrowCapacity += gainedSlots; arrowsAvailable += gainedSlots;
                            break;
                        case EffectKind.GainGold:
                            decimal gained = Hook.ModifyGoldGained(owner.RunState, card.CombatState, amount, owner, out _);
                            gold += EffectRules.Count(gained);
                            break;
                        case EffectKind.LoseGold: gold = Math.Max(0, gold - EffectRules.Count(amount)); break;
                        case EffectKind.GainMaxHp when preceding.Target?.Ref is null or "self":
                            decimal increased = Math.Min(999999999m, decimal.Truncate(maxHp + amount));
                            hp = Math.Min(increased, hp + increased - maxHp); maxHp = increased;
                            break;
                        case EffectKind.LoseMaxHp when preceding.Target?.Ref is null or "self":
                            hp = Math.Max(0, Math.Min(hp, maxHp - amount));
                            maxHp = Math.Max(1, decimal.Truncate(maxHp - amount)); hp = Math.Min(maxHp, hp);
                            break;
                    }
                }
            }
        }
        var current = card.ActiveForm.AllEffects[index];
        recipient = quantity is null || ReferenceEquals(quantity, current.Hits) || current.Kind == EffectKind.DislodgeArrow && ReferenceEquals(quantity, current.Count)
            ? Recipient(current) : target;
        return quantity is null ? Amount(current, index) : EffectRules.Evaluate(quantity, Read, 1);
    }
}
internal interface IGeneratedPreviewVar { void SetUpgradeHighlight(bool value); }
internal sealed class GeneratedRuleLimitVar(string name, int count) : DynamicVar(name, count), IGeneratedPreviewVar
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        PreviewValue = BaseValue;
        EnchantedValue = BaseValue;
    }
    public void SetUpgradeHighlight(bool value) => WasJustUpgraded = value;
}
internal sealed class GeneratedDamageVar(string name, decimal amount, CardEffect effect, int index) : DamageVar(name, amount, GeneratedEffectPreview.DamageProps(effect)), IGeneratedPreviewVar
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks) => GeneratedEffectPreview.Update((NeowGeneratedCard)card, index, this, previewMode, target, runGlobalHooks);
    public void SetUpgradeHighlight(bool value) => WasJustUpgraded = value;
}
internal sealed class GeneratedBlockVar(string name, decimal amount, int index, bool triggered) : BlockVar(name, amount, GeneratedEffectPreview.BlockProps(triggered)), IGeneratedPreviewVar
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks) => GeneratedEffectPreview.Update((NeowGeneratedCard)card, index, this, previewMode, target, runGlobalHooks);
    public void SetUpgradeHighlight(bool value) => WasJustUpgraded = value;
}
internal sealed class GeneratedAmountVar(string name, decimal amount, int index) : DynamicVar(name, amount), IGeneratedPreviewVar
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks) => GeneratedEffectPreview.Update((NeowGeneratedCard)card, index, this, previewMode, target, runGlobalHooks);
    public void SetUpgradeHighlight(bool value) => WasJustUpgraded = value;
}
internal sealed class GeneratedCountVar(string name, NumberExpression? expression, int index) : DynamicVar(name, expression?.Value is decimal value ? EffectRules.Count(value) : expression is null ? 1 : 0), IGeneratedPreviewVar
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        var generated = (NeowGeneratedCard)card;
        PreviewValue = runGlobalHooks && expression is not null && GeneratedEffectPreview.CanResolve(generated, index)
            ? EffectRules.Count(GeneratedEffectPreview.Resolve(generated, index, target, previewMode, expression)) : BaseValue;
        EnchantedValue = BaseValue;
    }
    public void SetUpgradeHighlight(bool value) => WasJustUpgraded = value;
}
