using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Forge.Core;
using Forge.Mod;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.Badges;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.ValueProps;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Runs.History;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.TestSupport;

try
{
    string game = args.FirstOrDefault() ?? Environment.GetEnvironmentVariable("STS2_GAME_DIR") ?? throw new ArgumentException("Provide game directory.");
    string lib = Path.Combine(game, "data_sts2_windows_x86_64");
    AssemblyLoadContext.Default.Resolving += (context, name) => File.Exists(Path.Combine(lib, name.Name + ".dll")) ? context.LoadFromAssemblyPath(Path.Combine(lib, name.Name + ".dll")) : null;
    // Keep native types out of the entry-point JIT until the game resolver is registered.
    Assembly.GetExecutingAssembly().GetType("Smoke")!.GetMethod("Run")!.Invoke(null, null);
}
catch (Exception ex)
{
    // A console test failure should retain its stack trace without invoking a Windows crash dialog.
    Console.Error.WriteLine("FAIL game API smoke checks: " + ex);
    Environment.ExitCode = 1;
}

static class Smoke
{
    private static void CheckSettings()
    {
        var hooks = new Harmony("neowscompany.smoke.settings");
        try
        {
            SettingsMenus.Install(hooks);
            foreach (var type in new[] { typeof(MegaCrit.Sts2.Core.Nodes.Screens.MainMenu.NMainMenu),
                typeof(MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu.NPauseMenu) })
            {
                var ready = AccessTools.DeclaredMethod(type, "_Ready");
                Check(typeof(Godot.Control).IsAssignableFrom(type)
                    && Harmony.GetPatchInfo(ready)?.Postfixes.Any(p => p.owner == hooks.Id) == true);
            }
        }
        finally { hooks.UnpatchAll(hooks.Id); }
        var directory = Path.Combine(Path.GetTempPath(), "neow-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        var original = new ForgeConfig { Enabled = false, GeneratedCardsPerReward = 2 };
        var runtime = new ForgeRuntime(directory, original);
        try
        {
            AtomicStore.Write(path, original);
            runtime.ResumeRun("old");
            var next = original with { Enabled = true, GeneratedCardsPerReward = 3, Provider = new() { Model = "live" } };
            runtime.SaveConfig(next);
            Check(runtime.Config.Enabled && runtime.Config.GeneratedCardsPerReward == 2 && runtime.Config.Provider.Model == "live");
            runtime.StopRun();
            runtime.ResumeRun("old");
            Check(runtime.Config.GeneratedCardsPerReward == 2);
            runtime.ResumeRun("next");
            Check(runtime.Config.GeneratedCardsPerReward == 3);
            AtomicStore.Write(path, original);
            bool conflict = false;
            try { runtime.SaveConfig(next); } catch (InvalidOperationException) { conflict = true; }
            Check(conflict && runtime.Config.Enabled);
            runtime.ReloadConfig();
            Check(!runtime.Config.Enabled && runtime.Config.GeneratedCardsPerReward == 3);
            File.WriteAllText(path, "{");
            bool invalid = false;
            try { runtime.ReloadConfig(); } catch (System.Text.Json.JsonException) { invalid = true; }
            Check(invalid && !runtime.Config.Enabled && File.ReadAllText(path) == "{");
        }
        finally { runtime.StopRun(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        Console.WriteLine("PASS native menu hooks and run settings across save, reload, external edits and invalid configuration");
    }

    private static void CheckTaggedSources(Player owner)
    {
        CardModel[] Find(string? tag, string? pool = null, string? type = null) =>
            GeneratedEffectExecutor.Candidates(owner, new() { Pool = pool, Pick = SelectionMode.Random, Filter = new() { Tag = tag, Type = type } });
        Check(Find(null).Select(c => c.Id).SequenceEqual(Find(null, "character").Select(c => c.Id)));
        Check(Find(null).Length > 0 && Find(null).All(c => c.Pool == owner.Character.CardPool));
        foreach (string tag in new[] { "strike", "defend" })
        {
            var cards = Find(tag);
            Check(cards.Select(c => c.Pool).Distinct().Count() > 1 && cards.DistinctBy(c => c.Id).Count() == cards.Length);
            Check(Find(tag, "character").All(c => c.Pool == owner.Character.CardPool));
        }
        Check(Find("strike", "colorless").Length > 0 && Find("strike", "colorless").All(c => c.Pool.IsColorless));
        Check(Find("shoot").Any(c => c.Id.Entry == "TWIN_SHOT") && Find("shoot", "character").Length == 0);
        Check(Find("osty_attack").Length > 0 && Find("shiv").Any(c => c.Id.Entry == "SHIV"));
        Check(Find("minion").Length == 3 && Find("minion", type: "attack").Length == 2);
        var tarot = Find("tarot");
        Check(tarot.Length == 22 && tarot.Select(c => c.Id).ToHashSet().SetEquals(TarotCards.All.Select(c => c.Id)));
        Check(tarot.All(c => NativeMechanics.FilterTags(c).Contains("tarot")));
        var rng = owner.RunState.Rng.CombatCardGeneration;
        foreach (string tag in new[] { "shoot", "minion", "tarot" })
        {
            var candidates = Find(tag);
            var generated = CardFactory.GetForCombat(owner, candidates, 1, rng).Single();
            Check(generated.Owner == owner && NativeMechanics.Matches(generated, new() { Tag = tag }));
            var choices = CardFactory.GetDistinctForCombat(owner, candidates, 3, rng).ToArray();
            Check(choices.Length == 3 && choices.All(c => NativeMechanics.Matches(c, new() { Tag = tag })));
        }
        Check(!NativeMechanics.Matches(NativeMechanics.Card("shiv"), new() { Tag = "tarot" }));
        Console.WriteLine("PASS cross-character tags, explicit pools, Minions and native Tarot membership");
    }

    private static void CheckNativeCardMechanics()
    {
        var nativeCards = ModelDb.All.OfType<CardModel>().Where(c => c is not NeowGeneratedCard && !c.Id.Entry.StartsWith("MOCK_", StringComparison.Ordinal)).ToArray();
        var nativeIds = nativeCards.Select(card => card.Id.Entry).ToHashSet();
        foreach (string id in NativeCardMechanics.ById.Keys)
            if (!nativeIds.Contains(id)) throw new InvalidOperationException($"Unknown mechanic card ID: {id}");
        foreach (var card in nativeCards)
        {
            var metadata = System.Text.Json.JsonSerializer.SerializeToElement(new
            {
                star_cost = card.CanonicalStarCost, star_x_cost = card.HasStarCostX,
                tags = card.Tags.Select(NativeMechanics.TagId), keywords = card.Keywords.Select(k => k.ToString())
            });
            var inferred = NativeCardMechanics.For(metadata, null);
            if (!NativeCardMechanics.ById.GetValueOrDefault(card.Id.Entry).HasFlag(inferred))
                throw new InvalidOperationException($"Missing mechanic metadata for {card.Id.Entry}: {inferred}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run()
    {
        var registry = typeof(CardModel).Assembly.GetTypes().Single(t => t.Name == "AbstractModelSubtypes");
        var native = (IEnumerable<Type>)(AccessTools.Property(registry, "All")?.GetValue(null) ?? AccessTools.Field(registry, "All").GetValue(null))!;
        var types = native.Concat([typeof(NeowGeneratedCard), typeof(GeneratedEffectPower)]).ToArray();
        AccessTools.Field(typeof(ModelDb), "_allAbstractModelSubtypes").SetValue(null, types); ModelDb.Init(types);
        CheckGenerationSessionCleanup().GetAwaiter().GetResult();
        CheckNativeConversionContracts();
        Check(ModelDb.Relic<PrismaticGem>().Id.Entry == "PRISMATIC_GEM");
        CheckSettings();
        CheckNativeCardMechanics();
        foreach (string id in MechanicCatalog.Cards) Check(NativeMechanics.Card(id).IsCanonical);
        foreach (string id in MechanicCatalog.Powers) Check(NativeMechanics.Power(id).IsCanonical);
        foreach (var orb in new MegaCrit.Sts2.Core.Models.OrbModel[]
        {
            ModelDb.Orb<MegaCrit.Sts2.Core.Models.Orbs.LightningOrb>(), ModelDb.Orb<MegaCrit.Sts2.Core.Models.Orbs.FrostOrb>(),
            ModelDb.Orb<MegaCrit.Sts2.Core.Models.Orbs.DarkOrb>(), ModelDb.Orb<MegaCrit.Sts2.Core.Models.Orbs.PlasmaOrb>(),
            ModelDb.Orb<MegaCrit.Sts2.Core.Models.Orbs.GlassOrb>()
        }) Check(orb.IsCanonical);
        foreach (string id in new[] { "strength", "focus" }) foreach (bool negative in new[] { false, true }) Check(NativeMechanics.TemporaryPower(id, negative).IsCanonical);
        Check(ModelDb.Character<Necrobinder>().CardPool.Id.Entry == "NECROBINDER_CARD_POOL" && ModelDb.Character<Defect>().CardPool.Id.Entry == "DEFECT_CARD_POOL");
        Console.WriteLine("PASS native card/power aliases and role pools resolve");
        var definition = new CardDefinition
        {
            Name = "涅奥的试炼", Type = ForgeCardType.Attack, Rarity = ForgeRarity.Uncommon,
            Forms = [new() { Cost = new() { Energy = 2, Stars = 2 }, Keywords = [ForgeKeyword.Exhaust], Effects = [new() { Kind = EffectKind.Damage, Target = "enemy", Amount = 10 }] },
                     new() { Cost = new() { Energy = 1, Stars = 1 }, Keywords = [ForgeKeyword.Retain], Effects = [new() { Kind = EffectKind.Damage, Target = "all_enemies", Amount = 13 }, new() { Kind = EffectKind.Block, Amount = 7 }] }]
        };
        var card = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable();
        _ = ModelDb.Card<NeowGeneratedCard>().Pool; _ = card.Pool;
        _ = card.EnergyCost; _ = card.DynamicVars; _ = card.Keywords;
        card.DefinitionPayload = Wire.Encode(definition);
        Check(card.EnergyCost.Canonical == 2 && card.BaseStarCost == 2 && card.TargetType == TargetType.AnyEnemy && card.Keywords.Contains(CardKeyword.Exhaust));
        var clone = (NeowGeneratedCard)card.ClonePreservingMutability(); clone.DynamicVars["E0"].BaseValue = 19;
        Check(card.DynamicVars["E0"].BaseValue == 10 && clone.DefinitionPayload == card.DefinitionPayload);
        Check(card.InstanceKey != clone.InstanceKey);
        card.EnergyCost.SetThisCombat(2);
        card.UpgradeInternal(); card.FinalizeUpgradeInternal();
        Check(card.TargetType == TargetType.AllEnemies && card.DynamicVars.Count() == 2 && card.DynamicVars["E0"].BaseValue == 13 && card.DynamicVars["E1"].BaseValue == 7);
        Check(card.EnergyCost.Canonical == 1 && card.BaseStarCost == 1 && !card.Keywords.Contains(CardKeyword.Exhaust) && card.Keywords.Contains(CardKeyword.Retain));
        Check(card.EnergyCost.GetWithModifiers(CostModifiers.Local) == 1);
        ModelIdSerializationCache.CacheSavedPropertiesForTypeDebug(typeof(NeowGeneratedCard));
        typeof(ModelIdSerializationCache).GetField("_initialized", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, true);
        var restored = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable());
        Check(restored.IsUpgraded && restored.ActiveForm.Immediate.Length == 2 && restored.DynamicVars["E1"].BaseValue == 7 && restored.BaseStarCost == 1);
        Check(restored.InstanceKey == card.InstanceKey);
        restored.DowngradeInternal();
        Check(restored.TargetType == TargetType.AnyEnemy && restored.DynamicVars.Count() == 1 && restored.EnergyCost.Canonical == 2 && restored.BaseStarCost == 2 && restored.Keywords.Contains(CardKeyword.Exhaust));
        Console.WriteLine("PASS native upgrade/save/load/downgrade changes effect shape, target, costs and keywords");
        var discount = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable();
        discount.DefinitionPayload = Wire.Encode(NeowGeneratedCard.Fallback with
        {
            Forms = [NeowGeneratedCard.Fallback.Forms[0], NeowGeneratedCard.Fallback.Forms[0] with { Cost = new() { Energy = 0 } }]
        });
        discount.UpgradeInternal();
        Check(discount.EnergyCost.WasJustUpgraded);
        discount.FinalizeUpgradeInternal();
        var basePreview = (NeowGeneratedCard)discount.MutableClone();
        basePreview.DowngradeInternal();
        Check(basePreview.EnergyCost.GetWithModifiers(CostModifiers.None) == 1 && !basePreview.EnergyCost.WasJustUpgraded);
        Check(discount.EnergyCost.GetWithModifiers(CostModifiers.None) == 0 && !discount.EnergyCost.WasJustUpgraded);
        Check(GeneratedEnergyPreviewPatch.Begin(basePreview) is null);
        var upgradedPreview = (NeowGeneratedCard)discount.MutableClone();
        var highlight = GeneratedEnergyPreviewPatch.Begin(upgradedPreview);
        Check(upgradedPreview.EnergyCost.WasJustUpgraded && !discount.EnergyCost.WasJustUpgraded);
        GeneratedEnergyPreviewPatch.Finalizer(highlight);
        Check(!upgradedPreview.EnergyCost.WasJustUpgraded);
        discount.DefinitionPayload = Wire.Encode(NeowGeneratedCard.Fallback);
        Check(GeneratedEnergyPreviewPatch.Begin(discount) is null);
        Console.WriteLine("PASS already upgraded reward highlights only the changed energy cost in upgrade preview");
        var x = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable();
        x.DefinitionPayload = Wire.Encode(definition with { Forms = definition.Forms.Select(f => f with { Cost = new() { EnergyX = true, StarsX = true } }).ToArray() });
        x.UpgradeInternal(); x.FinalizeUpgradeInternal();
        Check(x.EnergyCost.CostsX && x.HasStarCostX && x.BaseStarCost == 0 && ((NeowGeneratedCard)CardModel.FromSerializable(x.ToSerializable())).HasStarCostX);
        x.DefinitionPayload = Wire.Encode(definition with { Forms = [definition.Forms[0] with { Cost = new() { Energy = 2, StarsX = true } },
            definition.Forms[1] with { Cost = new() { Energy = 7, EnergyX = true, Stars = 9, StarsX = true } }] });
        x.DowngradeInternal(); Check(!x.EnergyCost.CostsX && x.EnergyCost.Canonical == 2 && x.CanonicalStarCost == 0);
        x.UpgradeInternal(); x.FinalizeUpgradeInternal();
        Check(x.EnergyCost.CostsX && x.EnergyCost.Canonical == 0 && x.CanonicalStarCost == 0);
        x = (NeowGeneratedCard)CardModel.FromSerializable(x.ToSerializable());
        Check(x.EnergyCost.CostsX && x.HasStarCostX);
        x.DowngradeInternal(); Check(!x.EnergyCost.CostsX && x.EnergyCost.Canonical == 2 && x.HasStarCostX);
        Console.WriteLine("PASS native X energy/star cost properties and upgraded serialization");
        var engine = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable();
        engine.DefinitionPayload = Wire.Encode(new CardDefinition
        {
            Name = "余烬之心", Type = ForgeCardType.Power, Rarity = ForgeRarity.Rare,
            Forms = new[] { 1, 2 }.Select(n => new CardForm { Cost = new() { Energy = 1 }, Keywords = [ForgeKeyword.Retain, ForgeKeyword.Sly], Rules = [new() { Trigger = new() { Event = RuleEvent.CardDiscarded, Limit = new() { Count = 1 } }, Effects = [new() { Kind = EffectKind.Draw, Amount = n }, new() { Kind = EffectKind.Block, Amount = n * 2 }] }] }).ToArray()
        });
        engine.UpgradeInternal(); engine.FinalizeUpgradeInternal();
        Check(engine.Keywords.Contains(CardKeyword.Retain) && engine.Keywords.Contains(CardKeyword.Sly));
        var restoredEngine = (NeowGeneratedCard)CardModel.FromSerializable(engine.ToSerializable());
        Check(restoredEngine.Keywords.Contains(CardKeyword.Retain) && restoredEngine.Keywords.Contains(CardKeyword.Sly));
        var power = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable(); power.Configure(engine);
        var snapshot = Wire.Decode<GeneratedPowerSnapshot>(power.RuntimePayload);
        Check(snapshot.SourceUpgraded && snapshot.Amounts.SequenceEqual(new decimal[] { 2, 4 }));
        Check(snapshot.SourceInstanceKey == engine.InstanceKey);
        EffectTriggerRuntime.TryConsume(engine.ActiveForm, snapshot.State, 0, RuleEvent.CardDiscarded);
        power.RuntimePayload = Wire.Encode(snapshot);
        ModelIdSerializationCache.CacheSavedPropertiesForTypeDebug(typeof(GeneratedEffectPower));
        var loadedPower = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable(); SavedProperties.From(power)!.Fill(loadedPower);
        Check(Wire.Decode<GeneratedPowerSnapshot>(loadedPower.RuntimePayload).State.Activations[0] == 1);
        var copiedPower = (GeneratedEffectPower)power.ClonePreservingMutability();
        var copiedSnapshot = (GeneratedPowerSnapshot)AccessTools.Field(typeof(GeneratedEffectPower), "_snapshot").GetValue(copiedPower)!;
        EffectTriggerRuntime.BeginTurn(engine.ActiveForm, copiedSnapshot.State);
        Check(Wire.Decode<GeneratedPowerSnapshot>(power.RuntimePayload).State.Activations[0] == 1);
        engine.DowngradeInternal(); Check(Wire.Decode<GeneratedPowerSnapshot>(power.RuntimePayload).Amounts[0] == 2);
        Console.WriteLine("PASS rule instances preserve captured form, grouped counters and clone isolation through native properties");
        CheckCombatContracts();
        CheckGeneratedDeckIdentity(patched: false);
        var harmony = new Harmony("neowscompany.tests");
        typeof(Bootstrap).GetMethod("VerifyCompatibility", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        harmony.PatchAll(typeof(Bootstrap).Assembly);
        CheckGeneratedDeckIdentity(patched: true);
        var original = typeof(MegaCrit.Sts2.Core.Rewards.CardReward).GetMethod("OnSelect", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Check(Harmony.GetPatchInfo(original)!.Postfixes.Any(p => p.owner == harmony.Id));
        Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(MegaCrit.Sts2.Core.Rewards.RewardsSet), "GenerateWithoutOffering"))!
            .Prefixes.Any(p => p.owner == harmony.Id));
        foreach (string method in new[] { nameof(RunManager.CleanUp), nameof(RunManager.OnEnded) })
            Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(RunManager), method))!.Prefixes.Any(p => p.owner == harmony.Id));
        Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(CombatHistory), "Add"))!.Prefixes.Any(p => p.owner == harmony.Id));
        Check(power.PackedIconPath == ModelDb.Power<DexterityPower>().PackedIconPath);
        foreach (string property in new[] { nameof(PowerModel.Icon), nameof(PowerModel.BigIcon) })
            Check(Harmony.GetPatchInfo(AccessTools.PropertyGetter(typeof(PowerModel), property))!.Prefixes.Any(p => p.owner == harmony.Id));
        foreach (bool large in new[] { false, true })
        {
            byte[] png = GeneratedPowerIcons.ReadPng(large);
            Check(png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
            int size = large ? 256 : 64;
            Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)) == size);
            Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)) == size);
            Check(png[24] == 8 && png[25] == 6); // 8-bit RGBA, without initializing Godot.
        }
        byte[] portrait = SettingsShortcut.ReadPortrait();
        Check(portrait.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
        Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(portrait.AsSpan(16, 4)) == 1469);
        Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(portrait.AsSpan(20, 4)) == 1071);
        Check(portrait[25] == 6); // RGBA
        Console.WriteLine("PASS embedded settings portrait");
        harmony.UnpatchAll(harmony.Id);
        Console.WriteLine("PASS native Harmony reward/history/description hooks and embedded 64/256px power icon contracts");
        Console.WriteLine("PASS game API smoke checks (rendered UI/live combat not exercised)");
    }
    private static void CheckGeneratedDeckIdentity(bool patched)
    {
        NeowGeneratedCard Create(int block)
        {
            var card = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable();
            // Same title, different mechanics: titles alone cannot identify a card kind.
            card.DefinitionPayload = Wire.Encode(NeowGeneratedCard.Fallback with
            {
                Forms = new[] { block, block + 3 }.Select(amount => new CardForm
                {
                    Cost = new() { Energy = 1 }, Effects = [new() { Kind = EffectKind.Block, Amount = amount }]
                }).ToArray()
            });
            return card;
        }
        var player = new SerializablePlayer { NetId = 91 };
        var run = new SerializableRun { Players = [player] };
        var honed = new Honed(run, true, player.NetId);
        var highlander = new Highlander(run, true, player.NetId);
        player.Deck = Enumerable.Range(5, 5).Select(amount => Create(amount).ToSerializable()).ToList();
        if (!patched)
        {
            Check(player.Deck.GroupBy(card => card).Single().Count() == 5);
            Check(honed.IsObtained() && !highlander.IsObtained());
            Console.WriteLine("PASS reproduced native generated-card history merging and false Honed badge");
            return;
        }
        Check(player.Deck.GroupBy(card => card).Count() == 5);
        Check(!honed.IsObtained() && highlander.IsObtained());
        Check(player.Deck.GroupBy(card => card).Select(group => (NeowGeneratedCard)CardModel.FromSerializable(group.Key))
            .Select(card => card.ActiveForm.ImmediateEffects.Single().Amount!.Value).SequenceEqual(new decimal?[] { 5, 6, 7, 8, 9 }));

        foreach (var item in player.Deck)
        {
            var restored = (NeowGeneratedCard)CardModel.FromSerializable(item);
            var roundTrip = restored.ToSerializable();
            Check(item.Equals(roundTrip) && roundTrip.Equals(item) && item.GetHashCode() == roundTrip.GetHashCode());
            Check(restored.InstanceKey == item.Props!.strings!.Single(property => property.name == nameof(NeowGeneratedCard.InstanceKey)).value);
        }

        var source = Create(5);
        var copy = (NeowGeneratedCard)source.ClonePreservingMutability();
        Check(copy.InstanceKey != source.InstanceKey);
        var original = source.ToSerializable();
        var duplicate = copy.ToSerializable(); duplicate.FloorAddedToDeck = 10;
        Check(original.Equals(duplicate) && original.GetHashCode() == duplicate.GetHashCode());
        Func<object?, bool> equals = original.Equals;
        Check(!equals(null) && !equals(new object()));
        copy.UpgradeInternal(); copy.FinalizeUpgradeInternal();
        var upgraded = copy.ToSerializable();
        Check(!original.Equals(upgraded) && !upgraded.Equals(original));
        var enchanted = Create(5).ToSerializable();
        enchanted.Enchantment = new SerializableEnchantment
        {
            Id = ModelDb.Enchantment<MegaCrit.Sts2.Core.Models.Enchantments.Nimble>().Id, Amount = 2
        };
        Check(!original.Equals(enchanted) && !enchanted.Equals(original));
        player.Deck = [original, duplicate, Create(5).ToSerializable(), upgraded, enchanted];
        Check(player.Deck.GroupBy(card => card).Select(group => group.Count()).Order().SequenceEqual(new[] { 1, 1, 3 }));
        Check(honed.IsObtained() && !highlander.IsObtained());
        player.Deck.RemoveAt(0);
        Check(!honed.IsObtained() && !highlander.IsObtained());

        SerializableCard Native<T>() where T : CardModel => ModelDb.Card<T>().ToMutable().ToSerializable();
        player.Deck = Enumerable.Range(0, 5).Select(_ => Native<MegaCrit.Sts2.Core.Models.Cards.StrikeIronclad>()).ToList();
        player.Deck.Add(original);
        Check(!honed.IsObtained() && highlander.IsObtained()); // Basic duplicates are excluded.
        player.Deck.AddRange(Enumerable.Range(0, 5).Select(_ => Native<MegaCrit.Sts2.Core.Models.Cards.ShrugItOff>()));
        Check(honed.IsObtained() && !highlander.IsObtained()); // Native qualifying sets still count.
        player.Deck = Enumerable.Range(0, 5).Select(_ => Native<MegaCrit.Sts2.Core.Models.Cards.ShrugItOff>()).ToList();
        Check(player.Deck.GroupBy(card => card).Single().Count() == 5 && honed.IsObtained() && !highlander.IsObtained());
        Console.WriteLine("PASS generated definition identity in native history grouping, save/load, copies, upgrades, enchantments and deck badges");
    }
    private static void CheckPlanningCapture()
    {
        var player = Player.CreateForNewRun<Regent>(UnlockState.all, 71);
        var run = RunState.CreateForTest([player], acts: [ModelDb.Act<Glory>()], seed: "PLANNING");
        run.Map.StartingMapPoint.AddChildPoint(new MapPoint(1, 1) { PointType = MapPointType.Elite });
        run.Act.SetBossEncounter(ModelDb.Encounter<AeonglassBoss>());
        run.Act.SetSecondBossEncounter(ModelDb.Encounter<QueenBoss>());
        string rng = Wire.Encode(run.Rng.ToSerializable());
        string rooms = Wire.Encode(run.Act.ToSave());
        var capture = new StateCapture();
        var planning = capture.Detach(StateCapture.CapturePlanning(run));
        Check(planning.GetProperty("bosses").GetArrayLength() == 2);
        Check(planning.GetProperty("bosses")[0].GetProperty("id").GetString() == "AEONGLASS_BOSS");
        var hp = planning.GetProperty("bosses")[0].GetProperty("monsters")[0].GetProperty("initial_hp");
        Check(hp.GetProperty("min").GetInt32() == ModelDb.Monster<Aeonglass>().MinInitialHp);
        Check(hp.GetProperty("max").GetInt32() == ModelDb.Monster<Aeonglass>().MaxInitialHp);
        Check(planning.GetProperty("elite_pool").EnumerateArray().Any(e => e.GetProperty("id").GetString() == "MECHA_KNIGHT_ELITE"));
        Check(!planning.TryGetProperty("map", out _));
        Check(Wire.Encode(run.Rng.ToSerializable()) == rng && Wire.Encode(run.Act.ToSave()) == rooms);
        foreach (var encounter in new EncounterModel[] { ModelDb.Encounter<AeonglassBoss>(), ModelDb.Encounter<QueenBoss>(), ModelDb.Encounter<MechaKnightElite>(), ModelDb.Encounter<AxebotsNormal>() })
        {
            run.PushRoom(new CombatRoom(encounter.ToMutable(), run));
            try
            {
                var inRoom = capture.Detach(StateCapture.CapturePlanning(run));
                Check(inRoom.GetProperty("bosses").GetArrayLength() == (encounter.RoomType == RoomType.Boss ? 0 : 2));
                Check(inRoom.GetProperty("elite_pool").GetRawText() == planning.GetProperty("elite_pool").GetRawText());
                Check(Wire.Encode(run.Rng.ToSerializable()) == rng && Wire.Encode(run.Act.ToSave()) == rooms);
            }
            finally { run.PopCurrentRoom(); }
        }
        Check(capture.Detach(StateCapture.CapturePlanning(run)).GetProperty("bosses").GetArrayLength() == 2);
        foreach (var act in new ActModel[] { ModelDb.Act<Underdocks>(), ModelDb.Act<Overgrowth>(), ModelDb.Act<Hive>(), ModelDb.Act<Glory>() })
            foreach (var encounter in act.AllBossEncounters.Concat(act.AllEliteEncounters))
            {
                foreach (var monster in encounter.AllPossibleMonsters)
                    Check(GameKnowledge.MonsterMechanics(monster.Id.Entry) is not null);
                if (GameKnowledge.InitialLineup(encounter.Id.Entry) is { } lineup)
                    foreach (var member in lineup)
                        Check(member.Count > 0 && encounter.AllPossibleMonsters.Any(m => m.Id.Entry == member.Id));
            }
        var projected = ObservationProjector.Project(new GenerationContext { CombatKey = "planning", Run = System.Text.Json.JsonSerializer.SerializeToElement(new { planning }),
            State = System.Text.Json.JsonSerializer.SerializeToElement(new { }), RecentEvents = [] });
        var queen = projected.GetProperty("planning").GetProperty("bosses")[1];
        Check(queen.GetProperty("initial_lineup").GetArrayLength() == 2);
        Check(queen.GetProperty("monsters").GetArrayLength() == 2);
        CheckPlanningHpAscension();
        var current = new MapPoint(1, 1) { PointType = MapPointType.Monster };
        var elite = new MapPoint(2, 1) { PointType = MapPointType.Elite };
        var unknown = new MapPoint(2, 2) { PointType = MapPointType.Unknown };
        var boss = new MapPoint(3, 1) { PointType = MapPointType.Boss };
        current.AddChildPoint(elite); current.AddChildPoint(unknown);
        elite.AddChildPoint(boss); unknown.AddChildPoint(boss);
        Check(StateCapture.CountFutureElites(current) == 1 && StateCapture.CountFutureElites(boss) == 0);
        Check(StateCapture.CountFutureElites(elite) == 0 && current.Children.Count == 2);
        var alternative = new MapPoint(2, 3) { PointType = MapPointType.Elite };
        current.AddChildPoint(alternative); alternative.AddChildPoint(boss);
        Check(StateCapture.CountFutureElites(current) == 1); // Separate branches are not two fights.
        CheckPlanningElitePool();
        Console.WriteLine("PASS planning captures assigned bosses and possible future elites without exposing maps or consuming encounters/RNG");
    }

    private static int _planningAscension;

    private static void CheckPlanningElitePool()
    {
        var player = Player.CreateForNewRun<Regent>(UnlockState.all, 73);
        var run = RunState.CreateForTest([player], acts: [ModelDb.Act<Underdocks>(),
            ModelDb.Act<Overgrowth>(), ModelDb.Act<Glory>()], seed: "PLANNING_ELITES");
        var capture = new StateCapture();
        // Keep the native map object, replacing only the test start's future edges.
        run.ClearVisitedMapCoordsDebug();
        var start = run.Map!.StartingMapPoint;
        foreach (var child in start.Children.ToArray()) start.RemoveChildPoint(child);
        var first = new MapPoint(1, 1) { PointType = MapPointType.Elite };
        var second = new MapPoint(2, 1) { PointType = MapPointType.Elite };
        start.AddChildPoint(first);

        for (int actIndex = 0; actIndex < 3; actIndex++)
        {
            run.CurrentActIndex = actIndex;
            var act = run.Act;
            act.GenerateRooms(run.Rng.UpFront, UnlockState.all, false);
            var saved = act.ToSave();
            var queue = saved.SerializableRooms.EliteEncounterIds;
            var pool = act.AllEliteEncounters.Select(e => e.Id).ToHashSet();
            Check(pool.Count == 3 && queue.Count == 15);
            for (int i = 0; i < queue.Count; i += pool.Count)
                Check(queue.Skip(i).Take(pool.Count).ToHashSet().SetEquals(pool));
            for (int consumed = 0; consumed <= 7; consumed++)
            {
                saved.SerializableRooms.EliteEncountersVisited = consumed;
                var restored = ActModel.FromSave(saved);
                string rng = Wire.Encode(run.Rng.ToSerializable()), rooms = Wire.Encode(restored.ToSave());
                var candidates = StateCapture.PossibleEliteEncounters(restored, 1).Select(e => e.Id).ToHashSet();
                Check(candidates.Contains(queue[consumed]));
                Check(StateCapture.PossibleEliteEncounters(restored, 0).Count() == 0);
                // Inside each bag, previously drawn types are excluded. At refill,
                // the last type is excluded when a non-conflicting choice exists.
                int used = consumed % pool.Count;
                if (used > 0)
                    Check(!candidates.Overlaps(queue.Skip(consumed - used).Take(used)));
                else if (consumed > 0)
                    Check(!candidates.Contains(queue[consumed - 1]));
                var acrossRefill = StateCapture.PossibleEliteEncounters(restored, 4).Select(e => e.Id).ToHashSet();
                Check(acrossRefill.SetEquals(pool));
                if (used == 2)
                {
                    Check(candidates.Count == 1);
                    Check(StateCapture.PossibleEliteEncounters(restored, 2).Select(e => e.Id).ToHashSet().SetEquals(pool));
                }
                Check(Wire.Encode(run.Rng.ToSerializable()) == rng && Wire.Encode(restored.ToSave()) == rooms);
                var reloaded = ActModel.FromSave(restored.ToSave());
                Check(StateCapture.PossibleEliteEncounters(reloaded, 1).Select(e => e.Id).ToHashSet().SetEquals(candidates));
                // Unseen pre-rolls must not affect the possible-candidate projection.
                var hidden = restored.ToSave();
                hidden.SerializableRooms.EliteEncounterIds.Reverse(consumed, queue.Count - consumed);
                Check(StateCapture.PossibleEliteEncounters(ActModel.FromSave(hidden), 1).Select(e => e.Id).ToHashSet().SetEquals(candidates));
            }

            // Entering two native map elites advances the consumed prefix; capture
            // must combine it with the reachable fight count, not the whole act pool.
            act.MarkRoomVisited(RoomType.Elite); act.MarkRoomVisited(RoomType.Elite);
            string beforeRng = Wire.Encode(run.Rng.ToSerializable()), beforeRooms = Wire.Encode(act.ToSave());
            var planning = capture.Detach(StateCapture.CapturePlanning(run));
            Check(planning.GetProperty("elite_act_id").GetString() == act.Id.Entry);
            Check(planning.GetProperty("elite_pool").GetArrayLength() == 1 && !planning.TryGetProperty("map", out _));
            Check(planning.GetProperty("elite_pool")[0].GetProperty("id").GetString() == queue[2].Entry);
            first.AddChildPoint(second);
            Check(capture.Detach(StateCapture.CapturePlanning(run)).GetProperty("elite_pool").GetArrayLength() == 3);
            first.RemoveChildPoint(second);
            start.RemoveChildPoint(first); // No reachable elite: advance the pool only.
            planning = capture.Detach(StateCapture.CapturePlanning(run));
            Check(planning.GetProperty("act_id").GetString() == act.Id.Entry);
            if (actIndex < 2)
            {
                var next = run.Acts[actIndex + 1];
                Check(planning.GetProperty("elite_act_id").GetString() == next.Id.Entry);
                Check(planning.GetProperty("elite_pool").EnumerateArray().Select(e => e.GetProperty("id").GetString())
                    .ToHashSet().SetEquals(next.AllEliteEncounters.Select(e => e.Id.Entry)));
            }
            else
                Check(planning.GetProperty("elite_pool").GetArrayLength() == 0);
            Check(Wire.Encode(run.Rng.ToSerializable()) == beforeRng && Wire.Encode(act.ToSave()) == beforeRooms);
            start.AddChildPoint(first);
            first.AddChildPoint(second);
            Check(StateCapture.CountFutureElites(start) == 2);
            first.RemoveChildPoint(second);
        }
        // A missing map is unknown, rather than evidence that this act has no elites.
        run.Map = null!;
        Check(capture.Detach(StateCapture.CapturePlanning(run)).GetProperty("elite_pool").GetArrayLength() == 3);
        Console.WriteLine("PASS native elite bags, reachable fight counts, next-act/final-act pools, reload and read-only capture");
    }

    private static bool PlanningAscension(MegaCrit.Sts2.Core.Entities.Ascension.AscensionLevel level, ref bool __result)
    {
        __result = (int)level <= _planningAscension;
        return false;
    }

    private static void CheckPlanningHpAscension()
    {
        var player = Player.CreateForNewRun<Regent>(UnlockState.all, 72);
        var run = RunState.CreateForTest([player], acts: [ModelDb.Act<Overgrowth>()], seed: "PLANNING_HP");
        run.Map.StartingMapPoint.AddChildPoint(new MapPoint(1, 1) { PointType = MapPointType.Elite });
        var guard = new Harmony("forge.smoke.planning-hp");
        guard.Patch(AccessTools.Method(typeof(RunManager), "HasAscension"), prefix: new HarmonyMethod(typeof(Smoke), nameof(PlanningAscension)));
        try
        {
            run.Act.SetBossEncounter(ModelDb.Encounter<SoulFyshBoss>());
            foreach (int ascension in new[] { 0, 7, 8, 10 })
            {
                _planningAscension = ascension;
                string rng = Wire.Encode(run.Rng.ToSerializable()), rooms = Wire.Encode(run.Act.ToSave());
                var planning = new StateCapture().Detach(StateCapture.CapturePlanning(run));
                var hp = planning.GetProperty("bosses")[0].GetProperty("monsters")[0].GetProperty("initial_hp");
                Check(hp.GetProperty("min").GetInt32() == (ascension >= 8 ? 221 : 211));
                Check(hp.GetProperty("max").GetInt32() == hp.GetProperty("min").GetInt32());
                var parasite = planning.GetProperty("elite_pool").EnumerateArray().Single(e => e.GetProperty("id").GetString() == "PHROG_PARASITE_ELITE")
                    .GetProperty("monsters").EnumerateArray().Single(m => m.GetProperty("id").GetString() == "PHROG_PARASITE").GetProperty("initial_hp");
                Check(parasite.GetProperty("min").GetInt32() == (ascension >= 8 ? 66 : 61));
                Check(parasite.GetProperty("max").GetInt32() == (ascension >= 8 ? 68 : 64));
                Check(Wire.Encode(run.Rng.ToSerializable()) == rng && Wire.Encode(run.Act.ToSave()) == rooms);
            }
        }
        finally { guard.UnpatchAll(guard.Id); }
        Console.WriteLine("PASS native planning HP ranges follow ascension 8 without rolling HP or changing encounters/RNG");
    }

    private static void CheckCombatRewardEligibility(Player player)
    {
        var run = RunState.CreateForTest([player], acts: [ModelDb.Act<Underdocks>(),
            ModelDb.Act<Overgrowth>(), ModelDb.Act<Glory>()], seed: "REWARDS");
        var bosses = new EncounterModel[] { ModelDb.Encounter<AeonglassBoss>().ToMutable(), ModelDb.Encounter<QueenBoss>().ToMutable() };
        foreach (int act in new[] { 0, 1, 2 })
        {
            run.CurrentActIndex = act;
            foreach (var boss in bosses)
            {
                var state = new CombatState(boss, run);
                Check(ForgeRuntime.HasCombatCardReward(state) == (act < 2));
                Check(new StateCapture().Detach(StateCapture.CaptureEncounter(state, run)).GetProperty("type").GetString() == "boss");
            }
            Check(ForgeRuntime.HasCombatCardReward(new CombatState(ModelDb.Encounter<AxebotsNormal>().ToMutable(), run)));
            Check(ForgeRuntime.HasCombatCardReward(new CombatState(ModelDb.Encounter<MechaKnightElite>().ToMutable(), run)));
        }
        // Native logic follows the actual act list, including shorter custom runs; no floor dependency.
        var shortRun = RunState.CreateForTest([Player.CreateForNewRun<Regent>(UnlockState.all, 4)],
            acts: [ModelDb.Act<Underdocks>()], seed: "SHORT");
        Check(!ForgeRuntime.HasCombatCardReward(new CombatState(bosses[0], shortRun)));
        foreach (var (encounter, type) in new (EncounterModel, string)[] { (ModelDb.Encounter<AxebotsNormal>().ToMutable(), "monster"), (ModelDb.Encounter<MechaKnightElite>().ToMutable(), "elite") })
        {
            var state = new CombatState(encounter, run);
            var capture = new StateCapture();
            Check(capture.Detach(StateCapture.CaptureEncounter(state, run)).GetProperty("type").GetString() == type);
            run.PushRoom(new EventRoom(ModelDb.Event<WoodCarvings>()));
            run.PushRoom(new CombatRoom(state));
            var info = capture.Detach(StateCapture.CaptureEncounter(state, run));
            Check(info.GetProperty("source").GetString() == "event" && info.GetProperty("event_id").GetString() == "WOOD_CARVINGS");
            run.PopCurrentRoom(); run.PopCurrentRoom();
            Check(capture.Detach(StateCapture.CaptureEncounter(state, run)).GetProperty("source").GetString() == "map");
        }
        Console.WriteLine("PASS final-act bosses skip generation, earlier bosses and normal/elite combats remain eligible");
    }

    private static void CheckCombatContracts()
    {
        // Use native localization/formatters with an in-memory table; no Godot assets or save initialization.
        var localization = (LocManager)RuntimeHelpers.GetUninitializedObject(typeof(LocManager));
        AccessTools.Field(typeof(LocManager), "_tables").SetValue(localization,
            new Dictionary<string, LocTable> { ["cards"] = new("cards", new()),
                ["enchantments"] = new("enchantments", new() { ["NIMBLE.description"] = "额外获得[blue]{Amount}[/blue]点格挡。" }),
                ["card_keywords"] = new("card_keywords", new() { ["RETAIN.title"] = "保留", ["EXHAUST.title"] = "消耗", ["PERIOD"] = "。" }) });
        AccessTools.PropertySetter(typeof(LocManager), nameof(LocManager.Language)).Invoke(localization, ["zhs"]);
        AccessTools.PropertySetter(typeof(LocManager), nameof(LocManager.CultureInfo)).Invoke(localization, [System.Globalization.CultureInfo.InvariantCulture]);
        AccessTools.Method(typeof(LocManager), "LoadLocFormatters").Invoke(localization, null);
        AccessTools.PropertySetter(typeof(LocManager), nameof(LocManager.Instance)).Invoke(null, [localization]);
        var enchantedCard = ModelDb.Card<MegaCrit.Sts2.Core.Models.Cards.DefendIronclad>().ToMutable();
        enchantedCard.EnchantInternal(ModelDb.Enchantment<MegaCrit.Sts2.Core.Models.Enchantments.Nimble>().ToMutable(), 2);
        var capturedEnchantment = new StateCapture().Detach(new StateCapture().Card(enchantedCard)).GetProperty("enchantment");
        Check(capturedEnchantment.GetProperty("description").GetString() == "额外获得[blue]2[/blue]点格挡。");
        Console.WriteLine("PASS enchantment capture formats native descriptions with current amounts");
        var guard = new Harmony("neowscompany.tests.saves");
        guard.Patch(AccessTools.PropertyGetter(typeof(SaveManager), nameof(SaveManager.Instance)), prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipSaveManager)));
        guard.Patch(AccessTools.Method(typeof(Player), "PopulateStartingInventory"), prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipStartingInventory)));
        guard.Patch(AccessTools.PropertyGetter(typeof(CardModel), nameof(CardModel.Description)),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(GeneratedDescriptionPatch), "Postfix")));
        var owner = Player.CreateForNewRun<Regent>(UnlockState.all, 1); var other = Player.CreateForNewRun<Regent>(UnlockState.all, 2);
        var run = RunState.CreateForTest([owner, other], acts: [], seed: "PROTOCOL5");
        var combat = new CombatState(runState: run); combat.AddPlayer(owner); combat.AddPlayer(other); owner.ResetCombatState(); other.ResetCombatState();
        owner.PlayerCombatState!.Stars = 5;
        ((StrengthPower)ModelDb.Power<StrengthPower>().ToMutable()).ApplyInternal(owner.Creature, 2, silent: true);
        ((WeakPower)ModelDb.Power<WeakPower>().ToMutable()).ApplyInternal(owner.Creature, 1, silent: true);
        ((VulnerablePower)ModelDb.Power<VulnerablePower>().ToMutable()).ApplyInternal(other.Creature, 1, silent: true);
        var turnField = AccessTools.Field(typeof(CombatManager), "_turnState"); object? previous = turnField.GetValue(CombatManager.Instance);
        object turn = Activator.CreateInstance(turnField.FieldType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [combat], null)!;
        AccessTools.Property(turn.GetType(), "IsInProgress").SetValue(turn, true); turnField.SetValue(CombatManager.Instance, turn);
        try
        {
            var card = combat.CreateCard<NeowGeneratedCard>(owner);
            var amount = new NumberExpression { Add = [8, new() { Mul = [2, new() { Stat = "stars" }] }] };
            var form = new CardForm { Cost = new() { Energy = 1, Stars = 2 }, Effects = [new() { Kind = EffectKind.Damage, Target = "enemy", Amount = amount }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "星潮", Type = ForgeCardType.Attack, Rarity = ForgeRarity.Common, Forms = [form, form] });
            owner.PlayerCombatState.Hand.AddInternal(card);
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, other.Creature, card.DynamicVars);
            Check(card.DynamicVars["E0"].PreviewValue == 18 && card.DynamicVars["E0"].BaseValue == 0 && owner.PlayerCombatState.Stars == 5);
            string attackText = card.GetDescriptionForPile(PileType.Hand, other.Creature);
            Check(attackText.Contains("8 +") && attackText.Contains("\n（造成") && attackText.Contains("18"));
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            Check(card.DynamicVars["E0"].PreviewValue == 12 && card.GetDescriptionForPile(PileType.Hand).Contains("12"));
            var shell = ModelDb.Power<HardenedShellPower>().ToMutable();
            shell.ApplyInternal(other.Creature, 6, silent: true);
            int hp = other.Creature.CurrentHp;
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, other.Creature, card.DynamicVars);
            Check(card.DynamicVars["E0"].PreviewValue == 6 && other.Creature.CurrentHp == hp && shell.DisplayAmount == 6);
            other.Creature.GainBlockInternal(4);
            try
            {
                card.UpdateDynamicVarPreview(CardPreviewMode.Normal, other.Creature, card.DynamicVars);
                Check(card.DynamicVars["E0"].PreviewValue == 10 && other.Creature.Block == 4
                    && other.Creature.CurrentHp == hp && shell.DisplayAmount == 6);
            }
            finally
            {
                other.Creature.DamageBlockInternal(4, ValueProp.Move);
                other.Creature.RemovePowerInternal(shell);
            }
            Console.WriteLine("PASS targeted damage preview respects native HP-loss caps and Block without changing combat state");
            var loaded = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable()); loaded.Owner = owner;
            owner.PlayerCombatState.Hand.RemoveInternal(card); owner.PlayerCombatState.Hand.AddInternal(loaded);
            loaded.UpdateDynamicVarPreview(CardPreviewMode.Normal, other.Creature, loaded.DynamicVars);
            Check(loaded.GetDescriptionForPile(PileType.Hand, other.Creature).Contains("18") && loaded.DynamicVars["E0"].BaseValue == 0);
            owner.PlayerCombatState.Hand.RemoveInternal(loaded); owner.PlayerCombatState.Hand.AddInternal(card);
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, other.Creature, card.DynamicVars);
            Check(card.GetDescriptionForPile(PileType.Hand, other.Creature).Contains("18"));
            card.DowngradeInternal();
            var xForm = form with { Cost = new() { StarsX = true }, Effects = [new() { Kind = EffectKind.Damage, Target = "enemy", Amount = new() { Mul = [5, new() { Stat = "paid_stars" }] } }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "碎星", Type = ForgeCardType.Attack, Rarity = ForgeRarity.Uncommon, Forms = [xForm, xForm] });
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, other.Creature, card.DynamicVars);
            string xText = card.GetDescriptionForPile(PileType.Hand, other.Creature);
            Check(card.DynamicVars["E0"].PreviewValue == 30m && xText.Contains("(5 × X)") && xText.Contains("\n（造成[green]30[/green]点伤害）")
                && owner.PlayerCombatState.Stars == 5);
            owner.PlayerCombatState.Hand.RemoveInternal(card); owner.PlayerCombatState.DrawPile.AddInternal(card);
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            Check(card.RuntimeDescriptionText(true) == "造成(5 × X)点伤害。");
            owner.PlayerCombatState.DrawPile.RemoveInternal(card); owner.PlayerCombatState.Hand.AddInternal(card);
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            Check(card.GetDescriptionForPile(PileType.Hand, other.Creature).Contains("(5 × X)"));
            var savedX = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable()); savedX.Owner = owner;
            Check(savedX.RuntimeDescriptionText(true) == "造成(5 × X)点伤害。");
            card.DowngradeInternal();
            var energyX = xForm with { Cost = new() { EnergyX = true }, Effects = [new() { Kind = EffectKind.Draw, Amount = new() { Stat = "paid_energy" } }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "蓄势", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Common, Forms = [energyX, energyX] });
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            Check(card.GetDescriptionForPile(PileType.Hand).StartsWith("抽X张牌。\n（抽"));
            var slots = new CardForm { Cost = new(), Effects = [new() { Kind = EffectKind.OrbSlots, Amount = -1 }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "球槽压缩", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Uncommon,
                Forms = [slots, slots with { Effects = [new() { Kind = EffectKind.OrbSlots, Amount = -2 }] }] });
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            string slotText = card.GetDescriptionForPile(PileType.Hand);
            Check(slotText.Contains("失去") && slotText.Contains("充能球栏位") && !slotText.Contains("-1"));
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            slotText = card.GetDescriptionForPile(PileType.Hand);
            Check(slotText.Contains("失去") && slotText.Contains("2") && !slotText.Contains("-2"));
            var subtraction = slots with { Effects = [new() { Kind = EffectKind.OrbSlots, Amount = new() { Sub = [2, new() { Stat = "stars" }] } }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "动态栏位", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Uncommon, Forms = [subtraction, subtraction] });
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            slotText = card.GetDescriptionForPile(PileType.Hand);
            Check(card.DynamicVars["E0"].PreviewValue == -3 && slotText.Contains("负数表示失去") && slotText.Contains("\n（失去")
                && slotText.Contains("3") && !slotText.Contains("-3"));
            var savedSlots = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable());
            Check(savedSlots.DefinitionPayload == card.DefinitionPayload);
            Console.WriteLine("PASS signed orb-slot wording and subtraction preview survive upgrade and native serialization");
            Console.WriteLine("PASS expression preview includes payment/Strength/Weak/Vulnerable without mutating state or base values");
            Console.WriteLine("PASS X-energy/X-star descriptions retain symbols in hand/draw piles and through upgrade/save/load");
            CheckTaggedSources(owner);
            CheckBlockContracts(card, owner, guard);
            CheckTextContracts();
            CheckFormulaUpgradeContracts(owner);
            CheckRewardCreationContracts();
            CheckOstyContracts(card, owner, other, combat);
            CheckFatalContracts(card, owner, combat);
            var effect = new CardEffect { Kind = EffectKind.Damage, Target = "all_enemies", Amount = 7 };
            var ruleForm = new CardForm { Cost = new() { Energy = 1 }, Rules = [new() { Trigger = new() { Event = RuleEvent.TurnEnd }, Effects = [effect] }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "星幕", Type = ForgeCardType.Power, Rarity = ForgeRarity.Rare, Forms = [ruleForm, ruleForm] });
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, other.Creature, card.DynamicVars); Check(card.DynamicVars["E0"].PreviewValue == 7);
            var baseForm = ruleForm with { Rules = [new() { Trigger = new() { Event = RuleEvent.CardPlayed, Filter = new() { Type = "skill" }, Occurrence = new() { First = 1 } }, Effects = [new() { Kind = EffectKind.Block, Amount = 1 }] }] };
            var play = new CardPlay { Card = card, Player = owner, Target = null, Resources = new() { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 }, ResultPile = PileType.Discard, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
            var entry = new CardPlayFinishedEntry(play, combat.RoundNumber, combat.CurrentSide, CombatManager.Instance.History, combat.Players);
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "技能", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Common, Forms = [form with { Effects = [new() { Kind = EffectKind.Block, Amount = 1 }] }, form with { Effects = [new() { Kind = EffectKind.Block, Amount = 2 }] }] });
            GeneratedEventFacts.Capture(entry); AccessTools.Method(typeof(CombatHistory), "Add").Invoke(CombatManager.Instance.History, [combat, entry]);
            var trigger = baseForm.Listeners[0].Trigger with { Filter = new() { Type = "skill", Upgraded = false, Cost = 1 } };
            Check(GeneratedEventFacts.Ordinal(trigger, owner.Creature, combat) == 1);
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            Check(GeneratedEventFacts.Ordinal(trigger, owner.Creature, combat) == 1);
            Check(GeneratedEventFacts.MatchesCurrent(trigger, card, owner.Creature, combat));
            Check(NativeMechanics.Matches(NativeMechanics.Card("soul"), new() { Id = "soul", Type = "skill" }));
            Console.WriteLine("PASS native event ordinals include earlier events and snapshot filter properties before later upgrades");
            CheckCombatRewardEligibility(Player.CreateForNewRun<Regent>(UnlockState.all, 3));
            CheckPlanningCapture();
            CheckFirstCombatTiming();
            CheckExtendedEventContracts(card, owner, combat);
            CheckAnySelectionContracts(owner, combat);
            CheckQuantityAndDecimalContracts(owner, other, combat);
            CheckMelodyContracts(owner, combat);
            CheckOrbReservations(card, owner, other);
        }
        finally { CombatManager.Instance.History.Clear(); turnField.SetValue(CombatManager.Instance, previous); guard.UnpatchAll(guard.Id); }
    }
    private static TaskCompletionSource<IEnumerable<Creature>>? _pendingEvoke;
    private static bool EmptyEvoke(ref Task<IEnumerable<Creature>> __result)
    {
        __result = _pendingEvoke?.Task ?? Task.FromResult<IEnumerable<Creature>>([]);
        return false;
    }
    private static void CheckOrbReservations(NeowGeneratedCard card, Player owner, Player other)
    {
        var guard = new Harmony("neowscompany.tests.orb-reservations");
        var queue = owner.PlayerCombatState!.OrbQueue;
        var choice = new BlockingPlayerChoiceContext();
        var powers = new List<GeneratedEffectPower>();
        CardEffect channel = new() { Kind = EffectKind.Channel, Orb = "frost", Amount = 1 };
        void Listen(CardEffect[] effects, bool conditional = false)
        {
            var form = new CardForm { Cost = new(), Rules = [new() {
                Trigger = new() { Event = RuleEvent.OrbEvoked },
                Condition = conditional ? new() { Op = Comparison.Lt, Left = new() { Stat = "orb_count" }, Right = new() { Stat = "orb_capacity" } } : null,
                Effects = effects }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "回涌", Type = ForgeCardType.Power, Rarity = ForgeRarity.Uncommon, Forms = [form, form] });
            var power = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable();
            power.Configure(card);
            power.ApplyInternal(owner.Creature, 1, silent: true);
            powers.Add(power);
        }
        void Reset()
        {
            foreach (var power in powers) owner.Creature.RemovePowerInternal(power);
            powers.Clear();
            queue.Clear();
        }
        void Fill()
        {
            queue.AddCapacity(1);
            NativeMechanics.Channel(choice, owner, "plasma").GetAwaiter().GetResult();
            Check(queue.Orbs.Count == 1);
        }
        try
        {
            guard.CreateClassProcessor(typeof(OrbReservations)).Patch();
            guard.CreateClassProcessor(typeof(OrbReservations.NestedChannel)).Patch();
            guard.CreateClassProcessor(typeof(OrbReservations.SlotLoss)).Patch();
            guard.Patch(AccessTools.PropertyGetter(typeof(CombatManager), nameof(CombatManager.IsOverOrEnding)), prefix: new HarmonyMethod(typeof(Smoke), nameof(SelectionCombatOpen)));
            guard.Patch(AccessTools.Method(queue.GetType(), "SmallWait"), prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipCommandWait)));
            guard.Patch(AccessTools.Method(typeof(OrbModel), nameof(OrbModel.PlayChannelSfx)), prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipSound)));
            guard.Patch(AccessTools.Method(typeof(MegaCrit.Sts2.Core.Models.Orbs.PlasmaOrb), nameof(OrbModel.Evoke)), prefix: new HarmonyMethod(typeof(Smoke), nameof(EmptyEvoke)));
            Fill();
            Listen([channel with { Orb = "random" }], conditional: true);
            NativeMechanics.Channel(choice, owner, "plasma").GetAwaiter().GetResult();
            Check(queue.Orbs.Single() is MegaCrit.Sts2.Core.Models.Orbs.PlasmaOrb);
            Check(Wire.Decode<GeneratedPowerSnapshot>(powers[0].RuntimePayload).State.Activations[0] == 0);
            OrbCmd.EvokeNext(choice, owner).GetAwaiter().GetResult();
            Check(queue.Orbs.Count == 1 && Wire.Decode<GeneratedPowerSnapshot>(powers[0].RuntimePayload).State.Activations[0] == 1);
            Reset();
            Fill();
            Listen([channel with { Amount = 3 }, new() { Kind = EffectKind.OrbSlots, Amount = -1 }]);
            Listen([new() { Kind = EffectKind.OrbSlots, Amount = 1 }, channel with { Amount = 3 }]);
            NativeMechanics.Channel(choice, owner, "plasma").GetAwaiter().GetResult();
            Check(queue.Orbs is [MegaCrit.Sts2.Core.Models.Orbs.FrostOrb, MegaCrit.Sts2.Core.Models.Orbs.PlasmaOrb]);
            Check(OrbReservations.CanChannel(queue) && OrbReservations.CanChannel(other.PlayerCombatState!.OrbQueue));
            Reset();
            Fill();
            Listen([channel]);
            _pendingEvoke = new();
            var interrupted = NativeMechanics.Channel(new BlockingPlayerChoiceContext(), owner, "plasma");
            Check(!interrupted.IsCompleted && queue.Orbs.Count == 0 && OrbReservations.Occupied(queue) == 1);
            Check(!OrbReservations.CanChannel(queue) && OrbReservations.CanChannel(other.PlayerCombatState!.OrbQueue));
            // A native play inside a delayed eviction cannot steal or delete the pending slot.
            OrbCmd.Channel<MegaCrit.Sts2.Core.Models.Orbs.FrostOrb>(choice, owner).GetAwaiter().GetResult();
            OrbCmd.RemoveSlots(owner, 1);
            Check(queue.Orbs.Count == 0 && queue.Capacity == 1);
            _pendingEvoke.SetCanceled();
            try { interrupted.GetAwaiter().GetResult(); throw new Exception("Canceled evoke completed successfully."); }
            catch (OperationCanceledException) { }
            Check(OrbReservations.CanChannel(queue) && OrbReservations.Occupied(queue) == 0);
            NativeMechanics.Channel(choice, owner, "frost").GetAwaiter().GetResult();
            Check(queue.Orbs.Single() is MegaCrit.Sts2.Core.Models.Orbs.FrostOrb);
            Console.WriteLine("PASS forced evictions reserve space across native and generated channels, slot changes and explicit evokes");
        }
        finally { _pendingEvoke = null; Reset(); guard.UnpatchAll(guard.Id); }
    }
    private static void CheckExtendedEventContracts(NeowGeneratedCard card, Player owner, CombatState combat)
    {
        var choice = new BlockingPlayerChoiceContext();
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, null);
        var second = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, null);
        combat.AddCreature(enemy); combat.AddCreature(second);
        enemy.SetMaxHpInternal(50); enemy.SetCurrentHpInternal(50);
        second.SetMaxHpInternal(50); second.SetCurrentHpInternal(50);
        var sourceCard = (CardModel)NativeMechanics.Card("shiv").ToMutable(); sourceCard.Owner = owner;
        var listeners = new List<GeneratedEffectPower>();
        GeneratedEffectPower Listen(EffectTrigger trigger, EffectCondition? condition = null)
        {
            var form = new CardForm { Cost = new(), Rules = [new() { Trigger = trigger, Condition = condition,
                Effects = [new() { Kind = EffectKind.GainEnergy, Amount = 1, Condition = new() { Op = Comparison.Eq, Left = 0, Right = 1 } }] }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "事件契约", Type = ForgeCardType.Power, Rarity = ForgeRarity.Rare, Forms = [form, form] });
            var power = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable(); power.Configure(card);
            power.ApplyInternal(owner.Creature, 1, silent: true); listeners.Add(power); return power;
        }
        int Activations(GeneratedEffectPower power) => Wire.Decode<GeneratedPowerSnapshot>(power.RuntimePayload).State.Activations[0];
        EffectCondition Eq(string stat, decimal amount) => new() { Op = Comparison.Eq, Left = new() { Stat = stat }, Right = amount };
        try
        {
            var selected = new NumberExpression { Stat = "power", Id = "vulnerable", Of = "enemy" };
            var total = new NumberExpression { Stat = "power", Id = "poison", Of = "all_enemies" };
            var count = new NumberExpression { Stat = "enemy_count" };
            var values = new CardForm { Cost = new(), Effects = [
                new() { Kind = EffectKind.ApplyPower, Power = "strength", Amount = selected },
                new() { Kind = EffectKind.Block, Amount = total },
                new() { Kind = EffectKind.Channel, Orb = "frost", Amount = count }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "敌方数值", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Rare, Forms = [values, values] });
            Check(card.TargetType == TargetType.AnyEnemy);
            ModelDb.Power<PoisonPower>().ToMutable().ApplyInternal(enemy, 8, silent: true);
            ModelDb.Power<PoisonPower>().ToMutable().ApplyInternal(second, 3, silent: true);
            var aimed = new CardPlay { Card = card, Player = owner, Target = enemy, Resources = new() { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 }, ResultPile = PileType.Discard, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
            var read = new GeneratedExecutionContext(card, choice, aimed);
            Check(read.Read(selected, owner.Creature) == 0);
            ModelDb.Power<VulnerablePower>().ToMutable().ApplyInternal(enemy, 4, silent: true);
            Check(read.Read(selected, owner.Creature) == 4 && read.Read(selected with { Of = "target" }, owner.Creature) == 0);
            Check(read.Read(total) == 11 && read.Read(count) == 2 && read.Read(total with { Of = "event.targets" }) == 0);
            Check(GeneratedEffectPreview.Resolve(card, 0, enemy, CardPreviewMode.Normal) == 4);
            Check(GeneratedEffectPreview.Resolve(card, 0, second, CardPreviewMode.Normal) == 0);
            Check(GeneratedEffectPreview.Resolve(card, 1, null, CardPreviewMode.Normal) == 11);
            Check(GeneratedEffectPreview.Resolve(card, 2, null, CardPreviewMode.Normal) == 2);
            var noDealer = new GeneratedRuleEvent(RuleEvent.DamageGiven) { Targets = [enemy] };
            var ownerWithoutPet = combat.Players.First(p => p != owner).Creature;
            Check(ownerWithoutPet.Player!.Osty is null && !noDealer.Matches(new() { Event = RuleEvent.DamageGiven }, ownerWithoutPet, noDealer.Facts(ownerWithoutPet)));
            var block = Listen(new() { Event = RuleEvent.BlockGained, Filter = new() { Id = "shiv" }, Where = new() { Actor = "self", Target = "self", Source = "self", SourceKind = "card" } }, Eq("event_amount", 3.5m));
            block.AfterBlockGained(owner.Creature, 0, ValueProp.Unpowered, sourceCard).GetAwaiter().GetResult();
            block.AfterBlockGained(owner.Creature, 3.5m, ValueProp.Unpowered, null).GetAwaiter().GetResult();
            Check(Activations(block) == 0);
            block.AfterBlockGained(owner.Creature, 3.5m, ValueProp.Unpowered, sourceCard).GetAwaiter().GetResult();
            Check(Activations(block) == 1);
            var damage = Listen(new() { Event = RuleEvent.DamageGiven, Filter = new() { Type = "attack", Tag = "shiv", MinCost = 0, MaxCost = 0 }, Where = new() { Actor = "self", Target = "enemy", Attack = true } }, new()
            {
                All = [Eq("event_amount", 7), Eq("event_total_damage", 7), Eq("event_unblocked_damage", 4),
                    new() { All = [Eq("event_target_count", 1), new() { Op = Comparison.Eq, Left = new() { Stat = "hp", Of = "event.target" }, Right = 50 }] }]
            });
            var hit = new DamageResult(enemy, ValueProp.Move) { BlockedDamage = 3, UnblockedDamage = 4 };
            damage.AfterDamageGiven(choice, owner.Creature, hit, ValueProp.Unpowered, enemy, sourceCard).GetAwaiter().GetResult();
            damage.AfterDamageGiven(choice, enemy, hit, ValueProp.Move, enemy, sourceCard).GetAwaiter().GetResult();
            Check(Activations(damage) == 0);
            damage.AfterDamageGiven(choice, owner.Creature, hit, ValueProp.Move, enemy, sourceCard).GetAwaiter().GetResult();
            damage.AfterDamageGiven(choice, owner.Creature, new(second, ValueProp.Move) { UnblockedDamage = 7 }, ValueProp.Move, second, sourceCard).GetAwaiter().GetResult();
            Check(Activations(damage) == 1); // The per-hit unblocked amount differs on the second target.
            Check(damage.RuntimeDescriptionText(true).Contains("每当你对敌人造成攻击伤害时"));
            Check(!damage.RuntimeDescriptionText(true).Contains("执行者为"));
            Check(typeof(GeneratedEffectPower).GetMethod("AfterAttack")!.DeclaringType != typeof(GeneratedEffectPower));
            var repeated = Listen(new() { Event = RuleEvent.DamageGiven, Where = new() { Attack = true } }, Eq("event_amount", 7));
            for (int i = 0; i < 2; i++)
                foreach (var target in new[] { enemy, second })
                    repeated.AfterDamageGiven(choice, owner.Creature, new(target, ValueProp.Move) { UnblockedDamage = 7 }, ValueProp.Move, target, sourceCard).GetAwaiter().GetResult();
            Check(Activations(repeated) == 4);
            repeated.AfterDamageGiven(choice, owner.Creature, new(enemy, ValueProp.Move) { BlockedDamage = 7 }, ValueProp.Move, enemy, sourceCard).GetAwaiter().GetResult();
            Check(Activations(repeated) == 5); // Fully blocked hits still produce damage events.
            var strength = (StrengthPower)ModelDb.Power<StrengthPower>().ToMutable(); strength.ApplyInternal(enemy, -2, silent: true);
            Check(read.Read(new() { Stat = "power", Id = "strength", Of = "all_enemies" }) == -2);
            var changed = Listen(new() { Event = RuleEvent.PowerAmountChanged, Where = new() { Power = "strength", PowerType = "debuff", Temporary = false, Target = "enemy", Actor = "self" } }, Eq("event_amount", -2));
            changed.AfterPowerAmountChanged(choice, strength, -2, owner.Creature, sourceCard).GetAwaiter().GetResult();
            changed.AfterPowerAmountChanged(choice, strength, 2, owner.Creature, sourceCard).GetAwaiter().GetResult();
            Check(Activations(changed) == 1);
            var stretch = (StretchPower)ModelDb.Power<StretchPower>().ToMutable();
            stretch.ApplyInternal(owner.Creature, 3, silent: true);
            var loss = Listen(new() { Event = RuleEvent.PowerAmountChanged, Where = new() { Direction = "decrease" } });
            loss.AfterPowerAmountChanged(choice, strength, -2, owner.Creature, sourceCard).GetAwaiter().GetResult();
            loss.AfterPowerAmountChanged(choice, stretch, 3, owner.Creature, sourceCard).GetAwaiter().GetResult();
            Check(Activations(loss) == 0);
            loss.AfterPowerAmountChanged(choice, stretch, -3, null, null).GetAwaiter().GetResult();
            Check(Activations(loss) == 1);
            var applied = Listen(new() { Event = RuleEvent.PowerAmountChanged, Where = new() { Actor = "self" } });
            applied.AfterPowerAmountChanged(choice, strength, -2, owner.Creature, sourceCard).GetAwaiter().GetResult();
            Check(Activations(applied) == 1);
            var enemyGain = Listen(new() { Event = RuleEvent.PowerAmountChanged, Where = new() { Target = "enemy", Direction = "increase" } });
            enemyGain.AfterPowerAmountChanged(choice, strength, 2, null, null).GetAwaiter().GetResult();
            enemyGain.AfterPowerAmountChanged(choice, stretch, 2, null, null).GetAwaiter().GetResult();
            Check(Activations(enemyGain) == 1);
            var forge = Listen(new() { Event = RuleEvent.Forged, Where = new() { SourceKind = "power", Actor = "self" } }, Eq("event_amount", 4.5m));
            forge.AfterForge(4.5m, owner, sourceCard).GetAwaiter().GetResult();
            forge.AfterForge(4.5m, owner, strength).GetAwaiter().GetResult();
            forge.AfterForge(0, owner, strength).GetAwaiter().GetResult();
            Check(Activations(forge) == 1);
            foreach (var kind in new[] { RuleEvent.StarsGained, RuleEvent.StarsSpent })
            {
                var stars = Listen(new() { Event = kind }, Eq("event_amount", 3));
                (kind == RuleEvent.StarsGained ? stars.AfterStarsGained(3, owner) : stars.AfterStarsSpent(3, owner)).GetAwaiter().GetResult();
                (kind == RuleEvent.StarsGained ? stars.AfterStarsGained(0, owner) : stars.AfterStarsSpent(0, owner)).GetAwaiter().GetResult();
                Check(Activations(stars) == 1);
            }
            var play = new CardPlay { Card = sourceCard, Player = owner, Target = enemy, Resources = new() { EnergySpent = 2, StarsSpent = 3, EnergyValue = 2, StarValue = 3 }, ResultPile = PileType.Discard, PlayCount = 2, PlayIndex = 1, IsAutoPlay = false };
            var spending = Listen(new() { Event = RuleEvent.CardPlayed, Where = new() { LastInSeries = true, AutoPlay = false } }, new() { All = [Eq("event_paid_energy", 2), Eq("event_paid_stars", 3)] });
            spending.AfterCardPlayed(choice, play).GetAwaiter().GetResult(); Check(Activations(spending) == 1);
            var received = Listen(new() { Event = RuleEvent.DamageReceived, Where = new() { Target = "self", Actor = "enemy" } }, new()
            {
                All = [Eq("event_amount", 4), new() { Op = Comparison.Eq, Left = new() { Stat = "hp", Of = "event.actor" }, Right = 50 },
                    new() { Op = Comparison.Eq, Left = new() { Stat = "hp", Of = "event.target" }, Right = owner.Creature.CurrentHp }]
            });
            received.AfterDamageReceived(choice, owner.Creature, new(owner.Creature, ValueProp.Move) { UnblockedDamage = 4 }, ValueProp.Move, enemy, null).GetAwaiter().GetResult();
            Check(Activations(received) == 1);
            var draw = Listen(new() { Event = RuleEvent.CardDrawn, Where = new() { FromHandDraw = false, SourceKind = "unknown" } });
            draw.AfterCardDrawn(choice, sourceCard, true).GetAwaiter().GetResult();
            draw.AfterCardDrawn(choice, sourceCard, false).GetAwaiter().GetResult(); Check(Activations(draw) == 1);
            var drawnSource = Listen(new() { Event = RuleEvent.CardDrawn, Where = new() { SourceKind = "card" } });
            drawnSource.AfterCardDrawn(choice, sourceCard, false).GetAwaiter().GetResult(); Check(Activations(drawnSource) == 0);
            var exhaust = Listen(new() { Event = RuleEvent.CardExhausted, Where = new() { CausedByEthereal = true } });
            exhaust.AfterCardExhausted(choice, sourceCard, false).GetAwaiter().GetResult();
            exhaust.AfterCardExhausted(choice, sourceCard, true).GetAwaiter().GetResult(); Check(Activations(exhaust) == 1);
            var lightning = ModelDb.Orb<MegaCrit.Sts2.Core.Models.Orbs.LightningOrb>().ToMutable(); lightning.Owner = owner;
            var frost = ModelDb.Orb<MegaCrit.Sts2.Core.Models.Orbs.FrostOrb>().ToMutable(); frost.Owner = owner;
            var evoke = Listen(new() { Event = RuleEvent.OrbEvoked, Where = new() { Orb = "lightning" } }, new()
            {
                All = [Eq("event_target_count", 2),
                    new() { Op = Comparison.Eq, Left = total with { Of = "event.target" }, Right = 8 },
                    new() { Op = Comparison.Eq, Left = total with { Of = "event.targets" }, Right = 11 }]
            });
            evoke.AfterOrbEvoked(choice, frost, [enemy, second]).GetAwaiter().GetResult();
            evoke.AfterOrbEvoked(choice, lightning, [enemy, second, enemy]).GetAwaiter().GetResult(); Check(Activations(evoke) == 1);
            // Persistence and clone must retain filters and successful-activation quotas independently.
            var loaded = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable(); loaded.RuntimePayload = evoke.RuntimePayload;
            Check(Activations(loaded) == 1 && Wire.Decode<GeneratedPowerSnapshot>(loaded.RuntimePayload).Definition.Forms[0].Listeners[0].Trigger.Where!.Orb == "lightning");
            var clone = (GeneratedEffectPower)evoke.ClonePreservingMutability();
            var saved = Wire.Decode<GeneratedPowerSnapshot>(clone.RuntimePayload); saved.State.Activations[0] = 9; clone.RuntimePayload = Wire.Encode(saved);
            Check(Activations(evoke) == 1);
            // Execute a real multi-target rule action through native damage commands without visual effects.
            var guard = new Harmony("forge.smoke.extended-event-targets");
            guard.Patch(AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.Damage), [typeof(PlayerChoiceContext), typeof(IEnumerable<Creature>), typeof(decimal), typeof(ValueProp), typeof(Creature), typeof(CardModel), typeof(CardPlay), typeof(ModifyDamageHookType)]), prefix: new HarmonyMethod(typeof(Smoke), nameof(DamageWithoutVisuals)));
            try
            {
                var form = new CardForm { Cost = new(), Effects = [new() { Kind = EffectKind.Damage, Target = "event.targets", Amount = 3 }] };
                card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "多目标契约", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Common, Forms = [form with { Effects = null, Rules = [new() { Trigger = new() { Event = RuleEvent.OrbEvoked }, Effects = form.Effects! }] }, form with { Effects = null, Rules = [new() { Trigger = new() { Event = RuleEvent.OrbEvoked }, Effects = form.Effects! }] }] });
                GeneratedEffectExecutor.ExecuteGroup(new(card, choice) { Triggered = true, EventTargets = [enemy, second, enemy] }, form.Effects!, 0).GetAwaiter().GetResult();
                Check(enemy.CurrentHp == 47 && second.CurrentHp == 47);
            }
            finally { guard.UnpatchAll(guard.Id); }
        }
        finally
        {
            foreach (var power in listeners) owner.Creature.RemovePowerInternal(power);
            combat.RemoveCreature(enemy); combat.RemoveCreature(second);
        }
        Console.WriteLine("PASS native extended events preserve per-hit damage, signed power changes, resource payments, origins, targets, filters and persisted state");
    }
    private static bool SkipSaveManager(ref SaveManager? __result) { __result = null; return false; }
    private sealed class SelectionProbe : MegaCrit.Sts2.Core.TestSupport.ICardSelector
    {
        internal int Wanted, Calls;
        internal CardModel[] Candidates = [];
        internal int Min, Max;
        public Task<IEnumerable<CardModel>> GetSelectedCards(IEnumerable<CardModel> options, int minSelect, int maxSelect)
        {
            Calls++; Candidates = options.ToArray(); Min = minSelect; Max = maxSelect;
            return Task.FromResult(Candidates.Take(Math.Min(Wanted, maxSelect)));
        }
        public CardRewardSelection GetSelectedCardReward(IReadOnlyList<CardCreationResult> options,
            IReadOnlyList<CardRewardAlternative> alternatives) => throw new NotSupportedException();
    }
    private static void CheckAnySelectionContracts(Player owner, CombatState combat)
    {
        var source = combat.CreateCard<NeowGeneratedCard>(owner);
        var probe = new SelectionProbe();
        var guard = new Harmony("neowscompany.tests.any-selection");
        // Native choice logging initializes Godot.OS, unavailable in this console harness.
        guard.Patch(AccessTools.Method(typeof(CardSelectCmd), "LogChoice"), prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipSelectionLog)));
        guard.Patch(AccessTools.PropertyGetter(typeof(CombatManager), nameof(CombatManager.IsOverOrEnding)), prefix: new HarmonyMethod(typeof(Smoke), nameof(SelectionCombatOpen)));
        guard.Patch(AccessTools.PropertyGetter(typeof(CombatManager), nameof(CombatManager.IsEnding)), prefix: new HarmonyMethod(typeof(Smoke), nameof(SelectionCombatOpen)));
        var manager = RunManager.Instance;
        var previousStack = manager.CardSelectorStack;
        var setStack = AccessTools.PropertySetter(typeof(RunManager), nameof(RunManager.CardSelectorStack));
        var stack = new CardSelectorStack(owner.RunState);
        using var selector = stack.PushSelector(owner, probe);
        setStack.Invoke(manager, [stack]);
        try
        {
            foreach (var pileName in Enum.GetValues<CardPileName>())
            {
                var pile = NativeMechanics.Pile(pileName).GetPile(owner);
                var statuses = Enumerable.Range(0, 12).Select(_ => combat.CreateCard<MegaCrit.Sts2.Core.Models.Cards.Wound>(owner)).ToArray();
                var other = combat.CreateCard<MegaCrit.Sts2.Core.Models.Cards.Shiv>(owner);
                pile.AddInternal(source); pile.AddInternal(other);
                foreach (var status in statuses) pile.AddInternal(status);
                try
                {
                    var target = new EffectTarget { Pile = pileName, Pick = SelectionMode.Any, Filter = new() { Type = "status" } };
                    var form = new CardForm { Cost = new(), Effects = [new() { Kind = EffectKind.Select, Target = target, As = "chosen" }] };
                    source.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "任意选择", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Common, Forms = [form, form] });
                    var restored = (NeowGeneratedCard)CardModel.FromSerializable(source.ToSerializable());
                    Check(restored.ActiveForm.Immediate[0].Target!.Pick == SelectionMode.Any && !restored.DynamicVars.Any(v => v.Key == "T0"));
                    GeneratedExecutionContext Execute(EffectTarget selection)
                    {
                        var context = new GeneratedExecutionContext(source, new BlockingPlayerChoiceContext(), null);
                        GeneratedEffectExecutor.ExecuteGroup(context, [form.Immediate[0] with { Target = selection }], 0).GetAwaiter().GetResult();
                        return context;
                    }
                    foreach (int wanted in new[] { 0, 5, 12 })
                    {
                        probe.Wanted = wanted;
                        int before = probe.Calls;
                        Check(Execute(target).Selections["chosen"].Length == wanted);
                        Check(probe.Calls == before + 1 && probe.Min == 0 && probe.Max == 12);
                        Check(probe.Candidates.Length == 12 && probe.Candidates.All(c => statuses.Contains(c)));
                    }
                    probe.Wanted = 12;
                    Check(Execute(target with { Pick = SelectionMode.Choose, Count = 10, UpTo = true }).Selections["chosen"].Length == 10 && probe.Min == 0 && probe.Max == 10);
                    int calls = probe.Calls;
                    Check(Execute(target with { Pick = SelectionMode.All }).Selections["chosen"].Length == 12 && probe.Calls == calls);
                    Check(!Execute(target with { Filter = null }).Selections["chosen"].Contains(source));
                    calls = probe.Calls;
                    Check(Execute(target with { Filter = new() { Type = "curse" } }).Selections["chosen"].Length == 0 && probe.Calls == calls);
                }
                finally
                {
                    foreach (var status in statuses) pile.RemoveInternal(status);
                    pile.RemoveInternal(other); pile.RemoveInternal(source);
                }
            }
        }
        finally { setStack.Invoke(manager, [previousStack]); guard.UnpatchAll(guard.Id); }
        Console.WriteLine("PASS any selection uses native choices for zero/partial/all cards in all piles, filters, source exclusion, save/load and bounded choose compatibility");
    }
    private static bool SelectionCombatOpen(ref bool __result) { __result = false; return false; }
    private static bool SkipSelectionLog() => false;
    private static void CheckFirstCombatTiming()
    {
        foreach (var roomType in new[] { RoomType.Monster, RoomType.Elite, RoomType.Boss })
        {
            var run = RunState.CreateForTest([Player.CreateForNewRun<Regent>(UnlockState.all, 5)],
                acts: [ModelDb.Act<Underdocks>(), ModelDb.Act<Overgrowth>()], seed: "FIRST_COMBAT");
            run.AppendToMapPointHistory(MapPointType.Unknown, RoomType.Event, null);
            run.AppendToMapPointHistory(MapPointType.RestSite, RoomType.RestSite, null);
            run.AppendToMapPointHistory(MapPointType.Unknown, roomType, null);
            Check(run.TotalFloor == 3 && ForgeRuntime.IsFirstCombat(run));
            run.AppendToMapPointHistory(MapPointType.Monster, RoomType.Monster, null);
            Check(!ForgeRuntime.IsFirstCombat(run));
            run.CurrentActIndex = 1;
            run.AppendToMapPointHistory(MapPointType.Monster, RoomType.Monster, null);
            Check(!ForgeRuntime.IsFirstCombat(run));
        }
        var eventRun = RunState.CreateForTest([Player.CreateForNewRun<Regent>(UnlockState.all, 6)], seed: "EVENT_COMBAT");
        eventRun.AppendToMapPointHistory(MapPointType.Unknown, RoomType.Event, null);
        eventRun.CurrentMapPointHistoryEntry!.Rooms.Add(new MapPointRoomHistoryEntry { RoomType = RoomType.Monster });
        Check(ForgeRuntime.IsFirstCombat(eventRun));
        eventRun.CurrentMapPointHistoryEntry.Rooms.Add(new MapPointRoomHistoryEntry { RoomType = RoomType.Elite });
        Check(!ForgeRuntime.IsFirstCombat(eventRun));
        Console.WriteLine("PASS first-combat timing uses native room history across floors, event combats and acts");
    }
    private static void CheckQuantityAndDecimalContracts(Player owner, Player other, CombatState combat)
    {
        CheckCreatedCardPreviewContracts(owner, combat);
        CheckRuleLimitPreviewContracts(owner, combat);
        var card = combat.CreateCard<NeowGeneratedCard>(owner);
        CardForm Form(int count) => new()
        {
            Cost = new() { Energy = 1 }, Effects =
            [
                new() { Kind = EffectKind.Damage, Target = "enemy", Amount = 6, Repeat = count },
                new() { Kind = EffectKind.CreateCard, Card = new() { Id = "shiv" }, To = CardPileName.Hand, Count = count },
                new() { Kind = EffectKind.Exhaust, Target = new() { Pile = CardPileName.Hand, Pick = SelectionMode.Random, Count = count } }
            ]
        };
        card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "暗影飞刃", Type = ForgeCardType.Attack, Rarity = ForgeRarity.Common, Forms = [Form(1), Form(2)] });
        Check(card.GetDescriptionForUpgradePreview().Contains("1张[gold]小刀[/gold]"));
        card.UpgradeInternal(); card.FinalizeUpgradeInternal();
        var flags = card.BeginUpgradePreview();
        try
        {
            string text = card.GetDescriptionForUpgradePreview();
            Check(text.Contains("造成6点伤害[green]2[/green]次。"));
            Check(text.Contains("[green]2[/green]张[gold]小刀[/gold]") && text.Contains("[green]2[/green]次") && text.Contains("随机[green]2[/green]张牌"));
            Check(!text.Contains("[green]6[/green]"));
        }
        finally { card.EndUpgradePreview(flags); }
        Check(card.DynamicVars.Values.All(v => !v.WasJustUpgraded));
        var restored = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable()); restored.Owner = owner;
        flags = restored.BeginUpgradePreview();
        try
        {
            string text = restored.GetDescriptionForUpgradePreview();
            Check(text.Contains("[green]2[/green]张[gold]小刀[/gold]") && text.Contains("造成6点伤害[green]2[/green]次。"));
        }
        finally { restored.EndUpgradePreview(flags); }
        var capture = new StateCapture();
        Check(capture.Detach(capture.Card(card)).GetProperty("origin").GetString() == "generated");
        Check(capture.Detach(capture.Card(NativeMechanics.Card("shiv"))).GetProperty("origin").GetString() == "native");
        var summary = new CombatSummary();
        // Capture the real card; keep the actor detached so headless tests avoid Godot icon assets on its powers.
        summary.Add(ObservationProjector.CompactEvent(System.Text.Json.JsonSerializer.SerializeToElement(new { detail = new { type = "CardPlayFinishedEntry",
            fields = new { Actor = new { id = owner.Character.Id.Entry }, CardPlay = new { card = capture.Detach(capture.Card(card)) } } } })), owner.Character.Id.Entry);
        Check(summary.Snapshot().GetProperty("cards_played")[0].GetProperty("origin").GetString() == "generated");

        var repeated = combat.CreateCard<NeowGeneratedCard>(owner);
        var repeatedForm = new CardForm { Cost = new(), Effects = [
            new() { Kind = EffectKind.GainEnergy, Amount = 1, Repeat = new() { Stat = "hand_size" } },
            new() { Kind = EffectKind.Draw, Amount = 2 }] };
        repeated.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "薪尽火传", Type = ForgeCardType.Skill,
            Rarity = ForgeRarity.Rare, Forms = [repeatedForm, repeatedForm] });
        Check(repeated.RuntimeDescriptionText(true).StartsWith("[gold]手牌[/gold]中每有一张牌，就获得"));
        owner.PlayerCombatState!.Hand.AddInternal(repeated);
        try
        {
            repeated.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, repeated.DynamicVars);
            Check(repeated.RuntimeDescriptionText(true).StartsWith("[gold]手牌[/gold]中每有一张牌，就获得"));
            Check(repeated.GetDescriptionForPile(PileType.Hand).Contains("\n抽2张牌。\n（重复"));
            var reloaded = (NeowGeneratedCard)CardModel.FromSerializable(repeated.ToSerializable()); reloaded.Owner = owner;
            Check(reloaded.RuntimeDescriptionText(true).StartsWith("[gold]手牌[/gold]中每有一张牌，就获得"));
        }
        finally { owner.PlayerCombatState.Hand.RemoveInternal(repeated); }

        owner.Creature.SetMaxHpInternal(79); owner.Creature.SetCurrentHpInternal(39);
        var half = new NumberExpression { Div = [new() { Stat = "max_hp" }, 2] };
        var execution = new GeneratedExecutionContext(card, new BlockingPlayerChoiceContext());
        Check(execution.Number(half) == 39.5m && execution.Matches(new() { Op = Comparison.Lt, Left = new() { Stat = "hp" }, Right = half }));
        var form = new CardForm { Cost = new(), Effects = [new() { Kind = EffectKind.Damage, Target = "enemy", Amount = new() { Mul = [new() { Stat = "max_hp" }, 0.5m] } }, new() { Kind = EffectKind.Draw, Amount = 1.5m }] };
        card.DowngradeInternal();
        card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "小数试炼", Type = ForgeCardType.Attack, Rarity = ForgeRarity.Common, Forms = [form, form] });
        Check(card.GetDescriptionForPile(PileType.Deck).Contains("抽2张牌"));
        owner.PlayerCombatState!.Hand.AddInternal(card);
        card.UpdateDynamicVarPreview(CardPreviewMode.Normal, other.Creature, card.DynamicVars);
        Check(new GeneratedExecutionContext(card, new BlockingPlayerChoiceContext()).Amount(form.Immediate[0], 0) == 39.5m);
        Check(card.DynamicVars["E1"].PreviewValue == 2 && card.GetDescriptionForPile(PileType.Hand).Contains("抽2张牌"));
        owner.PlayerCombatState.Hand.RemoveInternal(card);
        Console.WriteLine("PASS quantity upgrade highlights and reload, generated origins, decimal HP comparisons and native draw preview");
    }
    private static void CheckRuleLimitPreviewContracts(Player owner, CombatState combat)
    {
        foreach (var scope in new[] { CounterScope.Turn, CounterScope.Combat })
        {
            CardForm Form(int count) => new()
            {
                Cost = new() { Energy = 1 }, Rules = [new()
                {
                    Trigger = new() { Event = RuleEvent.OrbChanneled, Limit = new() { Count = count, Within = scope } },
                    Condition = new() { Op = Comparison.Ge, Left = new() { Stat = "orb_count" }, Right = new() { Stat = "orb_capacity" } },
                    Effects = [new() { Kind = EffectKind.Draw, Amount = 1 }]
                }]
            };
            var card = combat.CreateCard<NeowGeneratedCard>(owner);
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "溢流阀", Type = ForgeCardType.Power, Rarity = ForgeRarity.Uncommon, Forms = [Form(1), Form(2)] });
            Check(card.GetDescriptionForUpgradePreview().Contains("最多生效1次"));
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            var restored = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable()); restored.Owner = owner;
            foreach (var preview in new[] { card, restored })
            {
                Check(preview.GetDescriptionForPile(PileType.Deck).Contains("最多生效2次"));
                var flags = preview.BeginUpgradePreview();
                try
                {
                    string text = preview.GetDescriptionForUpgradePreview();
                    Check(text.Contains("最多生效[green]2[/green]次") && text.Contains("抽1张牌") && !text.Contains("[green]1[/green]"));
                    Check(preview.RuntimeDescriptionText(false).Contains("at most {L0:diff()} activations"));
                }
                finally { preview.EndUpgradePreview(flags); }
                Check(preview.DynamicVars.Values.All(v => !v.WasJustUpgraded));
                preview.DowngradeInternal();
                Check(preview.GetDescriptionForUpgradePreview().Contains("最多生效1次"));
            }
            card.DefinitionPayload = Wire.Encode(card.Definition with { Forms = [Form(2), Form(2)] });
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            var unchanged = card.BeginUpgradePreview();
            try { Check(!card.GetDescriptionForUpgradePreview().Contains("[green]")); }
            finally { card.EndUpgradePreview(unchanged); }
        }
        Console.WriteLine("PASS rule limit upgrade highlights, unchanged counts, reload and downgrade for turn/combat quotas");
    }
    private static void CheckOstyContracts(NeowGeneratedCard card, Player owner, Player attacker, CombatState combat)
    {
        var osty = combat.CreateCreature(ModelDb.Monster<Osty>().ToMutable(), CombatSide.Player, null);
        combat.AddCreature(osty); owner.PlayerCombatState!.AddPetInternal(osty);
        osty.SetMaxHpInternal(30); osty.SetCurrentHpInternal(30);
        var ownDamage = new GeneratedRuleEvent(RuleEvent.DamageGiven) { Actor = owner.Creature };
        var ostyDamage = ownDamage with { Actor = osty };
        var otherDamage = ownDamage with { Actor = attacker.Creature };
        var defaultTrigger = new EffectTrigger { Event = RuleEvent.DamageGiven };
        Check(ownDamage.Matches(defaultTrigger, owner.Creature, ownDamage.Facts(owner.Creature)));
        Check(!ostyDamage.Matches(defaultTrigger, owner.Creature, ostyDamage.Facts(owner.Creature)));
        Check(!otherDamage.Matches(defaultTrigger, owner.Creature, otherDamage.Facts(owner.Creature)));
        Check(!ostyDamage.Matches(defaultTrigger with { Where = new() { SourceKind = "unknown" } }, owner.Creature, ostyDamage.Facts(owner.Creature)));
        foreach (string actor in new[] { "osty", "self_or_osty" })
            Check(ostyDamage.Matches(defaultTrigger with { Where = new() { Actor = actor } }, owner.Creature, ostyDamage.Facts(owner.Creature)));
        Check(ownDamage.Matches(defaultTrigger with { Where = new() { Actor = "self_or_osty" } }, owner.Creature, ownDamage.Facts(owner.Creature)));
        Console.WriteLine("PASS damage_given defaults to self with a live Osty; explicit Osty and combined actor filters remain supported");
        ((DieForYouPower)ModelDb.Power<DieForYouPower>().ToMutable()).ApplyInternal(osty, 1, silent: true);
        osty.GainBlockInternal(100);
        var thorns = (ThornsPower)ModelDb.Power<ThornsPower>().ToMutable(); thorns.ApplyInternal(osty, 3, silent: true);
        var vulnerable = (VulnerablePower)ModelDb.Power<VulnerablePower>().ToMutable(); vulnerable.ApplyInternal(osty, 1, silent: true);
        // Native order: damage modifiers / thorns / player's block, then redirect and HP-loss hooks.
        decimal damage = Hook.ModifyDamage(owner.RunState, combat, owner.Creature, attacker.Creature, 10,
            ValueProp.Move, null, null, ModifyDamageHookType.All, CardPreviewMode.None, out _);
        Check(damage == 10); // Osty's Vulnerable does not modify a hit aimed at the player.
        int attackerHp = attacker.Creature.CurrentHp;
        thorns.BeforeDamageReceived(new BlockingPlayerChoiceContext(), owner.Creature, damage, ValueProp.Move, attacker.Creature, null).GetAwaiter().GetResult();
        Check(attacker.Creature.CurrentHp == attackerHp);
        Check(Hook.ModifyUnblockedDamageTarget(combat, owner.Creature, 10, ValueProp.Move, attacker.Creature) == osty);
        Check(Hook.ModifyUnblockedDamageTarget(combat, owner.Creature, 10, ValueProp.Unpowered, attacker.Creature) == owner.Creature);
        Check(Hook.ModifyHpLost(owner.RunState, combat, osty, 10, ValueProp.Move, attacker.Creature, null,
            DamagePreviewTiming.None, HpLossHookPhase.AfterOsty, out _) == 10);
        Check(osty.Block == 100);
        var buffer = (BufferPower)ModelDb.Power<BufferPower>().ToMutable(); buffer.ApplyInternal(osty, 1, silent: true);
        Check(Hook.ModifyHpLost(owner.RunState, combat, osty, 10, ValueProp.Move, attacker.Creature, null,
            DamagePreviewTiming.None, HpLossHookPhase.AfterOsty, out _) == 0);
        osty.RemovePowerInternal(buffer);
        var intangible = (IntangiblePower)ModelDb.Power<IntangiblePower>().ToMutable(); intangible.ApplyInternal(osty, 1, silent: true);
        Check(Hook.ModifyHpLost(owner.RunState, combat, osty, 10, ValueProp.Move, attacker.Creature, null,
            DamagePreviewTiming.None, HpLossHookPhase.AfterOsty, out _) == 1);
        var artifact = (ArtifactPower)ModelDb.Power<ArtifactPower>().ToMutable(); artifact.ApplyInternal(osty, 1, silent: true);
        Check(artifact.TryModifyPowerAmountReceived(ModelDb.Power<WeakPower>(), osty, 1, null, out decimal blockedPower) && blockedPower == 0);
        Check(!artifact.TryModifyPowerAmountReceived(ModelDb.Power<StrengthPower>(), osty, 1, null, out _));
        var strength = (StrengthPower)ModelDb.Power<StrengthPower>().ToMutable(); strength.ApplyInternal(osty, 2, silent: true);
        var vigor = (VigorPower)ModelDb.Power<VigorPower>().ToMutable(); vigor.ApplyInternal(osty, 3, silent: true);
        var weak = (WeakPower)ModelDb.Power<WeakPower>().ToMutable(); weak.ApplyInternal(osty, 1, silent: true);
        Check(strength.ModifyDamageAdditive(attacker.Creature, 10, ValueProp.Move, osty, card, null) == 2);
        Check(vigor.ModifyDamageAdditive(attacker.Creature, 10, ValueProp.Move, osty, card, null) == 3);
        Check(weak.ModifyDamageMultiplicative(attacker.Creature, 10, ValueProp.Move, osty, card, null) == 0.75m);
        Check(strength.ModifyDamageAdditive(attacker.Creature, 10, ValueProp.Unpowered, osty, card, null) == 0);
        Check(vigor.ModifyDamageAdditive(attacker.Creature, 10, ValueProp.Unpowered, osty, card, null) == 0);
        Check(weak.ModifyDamageMultiplicative(attacker.Creature, 10, ValueProp.Unpowered, osty, card, null) == 1);
        // Reward text retains the expression; a hand preview still displays the resolved number.
        var form = new CardForm { Cost = new() { Energy = 1 }, Effects = [new() { Kind = EffectKind.Block, Amount = new() { Stat = "hp", Of = "osty" } }] };
        var description = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable(); description.Owner = owner;
        description.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "缚魂护壁", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Uncommon, Forms = [form, form] });
        Check(description.RuntimeDescriptionText(true) == "获得等量于[gold]奥斯提[/gold]的当前生命值的[gold]格挡[/gold]。");
        PileType.Hand.GetPile(owner).AddInternal(description);
        description.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, description.DynamicVars);
        Check(description.GetDescriptionForPile(PileType.Hand).Contains("点[gold]格挡[/gold]"));
        var ruleForm = form with { Effects = null, Rules = [new() { Trigger = new() { Event = RuleEvent.Summoned }, Effects = [new() { Kind = EffectKind.Damage, Actor = "osty", Target = "random_enemy", Amount = new() { Stat = "event_amount" } }] }] };
        description.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "噬魂回响", Type = ForgeCardType.Power, Rarity = ForgeRarity.Uncommon, Forms = [ruleForm, ruleForm] });
        Check(description.RuntimeDescriptionText(true) == "每当你[gold]召唤[/gold]时，[gold]奥斯提[/gold]对随机敌人造成等量于本次[gold]召唤[/gold]量的伤害。");
        var restored = (NeowGeneratedCard)CardModel.FromSerializable(description.ToSerializable());
        Check(restored.RuntimeDescriptionText(true) == description.RuntimeDescriptionText(true));
        combat.RemoveCreature(osty);
        Console.WriteLine("PASS native Osty redirection, ineffective block/thorns/vulnerable, effective powers and symbolic text/save contracts");
    }
    private static void CheckBlockContracts(NeowGeneratedCard card, Player owner, Harmony guard)
    {
        // Keep the native block hooks and rounding; bypass only audiovisual command work.
        // This test combat has no enemies, so keep its lifecycle open for executor checks.
        guard.Patch(AccessTools.PropertyGetter(typeof(CombatManager), nameof(CombatManager.IsEnding)), prefix: new HarmonyMethod(typeof(Smoke), nameof(KeepCombatOpen)));
        guard.Patch(AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.GainBlock), [typeof(Creature), typeof(decimal), typeof(ValueProp), typeof(CardPlay), typeof(bool)]),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(GainBlockWithoutVisuals)));
        CheckNimbleBlockContracts(card, owner);
        ((DexterityPower)ModelDb.Power<DexterityPower>().ToMutable()).ApplyInternal(owner.Creature, 3, silent: true);
        var immediate = new CardEffect { Kind = EffectKind.Block, Amount = 4 };
        var listener = new CardRule { Trigger = new() { Event = RuleEvent.CardPlayed, Filter = new() { Cost = 0 } }, Effects = [new() { Kind = EffectKind.Block, Amount = 2 }] };
        var form = new CardForm { Cost = new() { Energy = 1 }, Effects = [immediate], Rules = [listener] };
        foreach (bool frail in new[] { false, true })
        {
            if (frail) ((FrailPower)ModelDb.Power<FrailPower>().ToMutable()).ApplyInternal(owner.Creature, 1, silent: true);
            foreach (ForgeCardType type in new[] { ForgeCardType.Power, ForgeCardType.Skill })
            {
                if (card.IsUpgraded) card.DowngradeInternal();
                card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "触发格挡", Type = type, Rarity = ForgeRarity.Uncommon, Forms = [form, form] });
                card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
                Check(card.DynamicVars["E0"].PreviewValue == (frail ? 5.25m : 7m) && card.DynamicVars["E1"].PreviewValue == 2m);
                Check(((BlockVar)card.DynamicVars["E0"]).Props == ValueProp.Move && ((BlockVar)card.DynamicVars["E1"]).Props == ValueProp.Unpowered);
                var play = new CardPlay { Card = card, Player = owner, Target = null, IsAutoPlay = false, Resources = new() { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 }, ResultPile = PileType.Discard, PlayIndex = 0, PlayCount = 1 };
                int before = owner.Creature.Block;
                var context = new GeneratedExecutionContext(card, new BlockingPlayerChoiceContext(), play);
                GeneratedEffectExecutor.ExecuteGroup(context, form.Immediate, 0).GetAwaiter().GetResult();
                Check(owner.Creature.Block - before == (frail ? 5 : 7) && BlockCapture.Props == ValueProp.Move && BlockCapture.Play == play);
                before = owner.Creature.Block;
                context = new GeneratedExecutionContext(card, new BlockingPlayerChoiceContext(), play) { Triggered = true };
                GeneratedEffectExecutor.ExecuteGroup(context, listener.Effects, 1).GetAwaiter().GetResult();
                Check(owner.Creature.Block - before == 2 && BlockCapture.Props == ValueProp.Unpowered && BlockCapture.Play is null);
                card.UpgradeInternal(); card.FinalizeUpgradeInternal();
                var loaded = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable()); loaded.Owner = owner;
                loaded.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, loaded.DynamicVars);
                Check(loaded.DynamicVars["E1"].PreviewValue == 2 && ((BlockVar)loaded.DynamicVars["E1"]).Props == ValueProp.Unpowered);
            }
        }
        card.DowngradeInternal();
        Console.WriteLine("PASS native Dexterity/Frail apply to direct block only, with matching executor/preview/upgrade/save properties");
    }
    private static void CheckNimbleBlockContracts(NeowGeneratedCard card, Player owner)
    {
        if (card.IsUpgraded) card.DowngradeInternal();
        var hand = owner.PlayerCombatState!.Hand;
        var playPile = PileType.Play.GetPile(owner);
        hand.RemoveInternal(card);
        var combat = owner.Creature.CombatState!;
        var fillers = Enumerable.Range(0, 3).Select(_ => combat.CreateCard<MegaCrit.Sts2.Core.Models.Cards.DefendIronclad>(owner)).ToArray();
        foreach (var filler in fillers) hand.AddInternal(filler);
        card.EnchantInternal(ModelDb.Enchantment<MegaCrit.Sts2.Core.Models.Enchantments.Nimble>().ToMutable(), 2);
        int originalBlock = owner.Creature.Block;
        foreach (bool formula in new[] { false, true })
        {
            NumberExpression amount = formula ? new NumberExpression { Mul = [new() { Stat = "hand_size" }, 3] } : 5;
            var block = new CardEffect { Kind = EffectKind.Block, Amount = amount };
            var discard = new CardEffect { Kind = EffectKind.Discard, Target = new() { Pile = CardPileName.Hand, Pick = SelectionMode.All } };
            var form = new CardForm { Cost = new() { Energy = 1 }, Effects = formula ? [block, discard] : [block] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "断尾求生", Type = ForgeCardType.Skill, Rarity = ForgeRarity.Uncommon, Forms = [form, form] });
            int expected = formula ? 3 * hand.Cards.Count + 2 : 7;
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            string deckText = card.GetDescriptionForPile(PileType.Deck);
            Check(deckText == (formula ? "获得等量于(你的[gold]手牌[/gold]数 × 3)的[gold]格挡[/gold]。\n丢弃你的[gold]手牌[/gold]中的所有牌。" : "获得7点[gold]格挡[/gold]。"));

            hand.AddInternal(card);
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            string handText = card.GetDescriptionForPile(PileType.Hand);
            Check(card.DynamicVars["E0"].PreviewValue == expected);
            Check(handText == (formula ? $"{deckText}\n（获得[green]{expected}[/green]点[gold]格挡[/gold]）" : deckText));

            hand.RemoveInternal(card);
            playPile.AddInternal(card);
            var play = new CardPlay { Card = card, Player = owner, Target = null, IsAutoPlay = false,
                Resources = new() { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 }, ResultPile = PileType.Discard, PlayIndex = 0, PlayCount = 1 };
            int before = owner.Creature.Block;
            GeneratedEffectExecutor.ExecuteGroup(new(card, new BlockingPlayerChoiceContext(), play), [block], 0).GetAwaiter().GetResult();
            Check(owner.Creature.Block - before == expected);
            playPile.RemoveInternal(card);
        }
        owner.Creature.LoseBlockInternal(owner.Creature.Block - originalBlock);
        card.ClearEnchantmentInternal();
        foreach (var filler in fillers) hand.RemoveInternal(filler);
        hand.AddInternal(card);
        Console.WriteLine("PASS Nimble adds two block once in deck previews, hand previews and execution; calculated block retains its formula");
    }
    private static void CheckCreatedCardPreviewContracts(Player owner, CombatState combat)
    {
        CardForm Form(bool upgraded) => new() { Cost = new() { Energy = 1 }, Keywords = [ForgeKeyword.Exhaust], Effects =
        [
            new() { Kind = EffectKind.CreateCard, Card = new() { Id = "minion_strike", Upgraded = upgraded }, To = CardPileName.Hand },
            new() { Kind = EffectKind.CreateCard, Card = new() { Id = "minion_sacrifice", Upgraded = upgraded }, To = CardPileName.Hand }
        ] };
        void CheckTips(NeowGeneratedCard card, bool upgraded)
        {
            var tips = NeowGeneratedCard.EffectHoverTips(card.ActiveForm).OfType<MegaCrit.Sts2.Core.HoverTips.CardHoverTip>().ToArray();
            Check(tips.Length == 2 && tips.All(t => t.Card.IsUpgraded == upgraded));
            Check(tips[0].Card.DynamicVars.Damage.BaseValue == (upgraded ? 9 : 6));
            Check(tips[1].Card.DynamicVars.Block.BaseValue == (upgraded ? 10 : 7));
        }
        var card = combat.CreateCard<NeowGeneratedCard>(owner);
        card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "点兵成阵", Type = ForgeCardType.Skill,
            Rarity = ForgeRarity.Uncommon, Forms = [Form(false), Form(true)] });
        CheckTips(card, false);
        card.UpgradeInternal(); card.FinalizeUpgradeInternal();
        var restored = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable()); restored.Owner = owner;
        foreach (var preview in new[] { card, (NeowGeneratedCard)card.MutableClone(), restored })
        {
            CheckTips(preview, true);
            var flags = preview.BeginUpgradePreview();
            try
            {
                string text = preview.GetDescriptionForUpgradePreview();
                Check(text.Contains("[green]仆从打击+[/green]") && text.Contains("[green]仆从捐躯+[/green]"));
                Check(!text.Contains("[green]1[/green]"));
            }
            finally { preview.EndUpgradePreview(flags); }
            Check(!preview.RuntimeDescriptionText(true).Contains("[green]"));
        }
        card.DowngradeInternal(); CheckTips(card, false);
        var mixed = Form(false) with { Effects = [Form(false).Immediate[0], Form(true).Immediate[0], Form(true).Immediate[0]] };
        var mixedTips = NeowGeneratedCard.EffectHoverTips(mixed).OfType<MegaCrit.Sts2.Core.HoverTips.CardHoverTip>().ToArray();
        Check(mixedTips.Length == 2 && !mixedTips[0].Card.IsUpgraded && mixedTips[1].Card.IsUpgraded && mixedTips[0].Id != mixedTips[1].Id);
        foreach (string id in new[] { "minion_strike", "minion_sacrifice", "minion_dive" })
        {
            var minion = NativeMechanics.Card(id);
            Check(minion.IsCanonical && !minion.IsUpgraded && NativeMechanics.Matches(minion, new() { Tag = "minion" }));
        }
        Check(!NativeMechanics.Matches(NativeMechanics.Card("shiv"), new() { Tag = "minion" }));
        Console.WriteLine("PASS created-card hover previews preserve upgrades, distinct forms, clone/save restoration and native Minion tags");
    }
    private static int _generatedUpgradeRolls;
    private static void CaptureUpgradeRoll(CardModel card)
    {
        if (card is NeowGeneratedCard) { Check(!card.IsUpgraded); _generatedUpgradeRolls++; }
    }
    private static void ForceUpgradeOdds(ref decimal __result) => __result = 1;
    private static bool UpgradeWithoutVisuals(CardModel card)
    {
        card.UpgradeInternal(); card.FinalizeUpgradeInternal(); return false;
    }
    private static bool SkipRewardButtons(ref IReadOnlyList<CardRewardAlternative> __result)
    {
        __result = []; return false;
    }
    private static bool SingleplayerRewardFixture(ref bool __result) { __result = true; return false; }
    private static void CheckMultipleRewardGroups(Harmony guard, CardDefinition definition)
    {
        guard.Patch(AccessTools.PropertyGetter(typeof(ForgeRuntime), nameof(ForgeRuntime.IsSingleplayer)),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(SingleplayerRewardFixture)));
        var eligibility = new ForgeRuntime(Path.GetTempPath(), new ForgeConfig { GeneratedCardsPerReward = 1 });
        foreach (var mode in new[] { GameMode.Standard, GameMode.Daily, GameMode.Blitz, GameMode.Dread })
        {
            var player = Player.CreateForNewRun<Fool>(UnlockState.all, 20);
            var run = RunState.CreateForTest([player], acts: [ModelDb.Act<Overgrowth>()], gameMode: mode, seed: "REWARD_MODE");
            Check(eligibility.CanGenerate(run) == (mode == GameMode.Standard));
        }
        Console.WriteLine("PASS standard singleplayer mode allows generation for Fool and excludes Daily, Blitz and Dread");
        guard.Patch(AccessTools.Method(typeof(MegaCrit.Sts2.Core.Rewards.CardReward), "Populate"),
            prefix: new HarmonyMethod(typeof(RewardPopulatePatch), "Prefix"),
            postfix: new HarmonyMethod(typeof(RewardPopulatePatch), "Postfix"),
            finalizer: new HarmonyMethod(typeof(RewardPopulatePatch), "Finalizer"));
        var runtimeField = AccessTools.Field(typeof(Bootstrap), "<Runtime>k__BackingField");
        var previousRuntime = runtimeField.GetValue(null);
        foreach (var (relic, roomType) in new (RelicModel, RoomType)[]
            { (ModelDb.Relic<PrayerWheel>().ToMutable(), RoomType.Monster), (ModelDb.Relic<WhiteStar>().ToMutable(), RoomType.Elite) })
        {
            string directory = Path.Combine(Path.GetTempPath(), "neow-reward-groups-" + Guid.NewGuid().ToString("N"));
            var runtime = new ForgeRuntime(directory, new ForgeConfig { GeneratedCardsPerReward = 2 });
            try
            {
                var owner = Player.CreateForNewRun<Regent>(UnlockState.all, 21);
                var run = RunState.CreateForTest([owner], acts: [ModelDb.Act<Overgrowth>()], seed: "REWARD_GROUPS");
                var room = new CombatRoom(roomType == RoomType.Monster
                    ? ModelDb.Encounter<AxebotsNormal>().ToMutable() : ModelDb.Encounter<MechaKnightElite>().ToMutable(), run);
                run.PushRoom(room);
                owner.AddRelicInternal(relic, -1, true);
                AccessTools.Method(typeof(ForgeRuntime), "EnsurePool").Invoke(runtime, [owner]);
                var pool = (CandidatePool)AccessTools.Field(typeof(ForgeRuntime), "_pool").GetValue(runtime)!;
                string combatKey = ForgeRuntime.CombatKey(owner);
                var definitions = Enumerable.Range(20, 5).Select(amount => definition with
                {
                    Name = "多组奖励" + amount,
                    Forms = definition.Forms.Select(f => f with { Effects = [new() { Kind = EffectKind.Block, Amount = amount }] }).ToArray()
                }).ToArray();
                pool.Add(combatKey, definitions);
                // Match the live session path, including the combat-level frozen flag.
                using var session = new GenerationSession(combatKey, runtime.Config, new PendingGeneration(), (_, _) => { });
                AccessTools.Field(typeof(ForgeRuntime), "_session").SetValue(runtime, session);
                runtimeField.SetValue(null, runtime);
                List<MegaCrit.Sts2.Core.Rewards.CardReward> Groups()
                {
                    var rewards = new List<MegaCrit.Sts2.Core.Rewards.Reward>
                        { new MegaCrit.Sts2.Core.Rewards.CardReward(CardCreationOptions.ForRoom(owner, roomType), 3, owner) };
                    Check(relic.TryModifyRewards(owner, rewards, room));
                    var groups = rewards.Cast<MegaCrit.Sts2.Core.Rewards.CardReward>().ToList();
                    // Also cover more than two groups, partial fill and an exhausted pool.
                    groups.Add(new(CardCreationOptions.ForRoom(owner, roomType), 3, owner));
                    groups.Add(new(CardCreationOptions.ForRoom(owner, roomType), 3, owner));
                    foreach (var group in groups)
                    {
                        // Encounter rarity logging initializes Godot; allocation does not depend on rarity odds.
                        foreach (string field in new[] { "<Options>k__BackingField", "<RerollOptions>k__BackingField" })
                        {
                            var info = AccessTools.Field(typeof(MegaCrit.Sts2.Core.Rewards.CardReward), field);
                            info.SetValue(group, ((CardCreationOptions)info.GetValue(group)!).WithRarityOdds(CardRarityOddsType.Uniform));
                        }
                        group.Populate();
                    }
                    return groups;
                }
                var groups = Groups();
                CardDefinition[][] Offered() => groups.Select(group => group.Cards.OfType<NeowGeneratedCard>().Select(card => card.Definition).ToArray()).ToArray();
                var offered = Offered();
                Check(offered.Select(cards => cards.Length).SequenceEqual(new[] { 2, 2, 1, 0 }));
                Check(offered.SelectMany(cards => cards).Select(CandidatePool.Fingerprint).Distinct().Count() == 5);
                Check(pool.History().All(card => card.Status == "shown"));
                var chosen = groups[0].Cards.OfType<NeowGeneratedCard>().First();
                owner.Deck.AddInternal(chosen);
                runtime.RecordRewardChoice(groups[0]);
                Check(pool.History().Count(card => card.Status == "selected") == 1);
                Check(pool.History().Count(card => card.Status == "skipped") == 1);
                Check(pool.History().Count(card => card.Status == "shown") == 3);
                // Re-population and reroll retain this group's definitions, without taking more candidates.
                groups[1].Populate();
                var backingCards = (List<CardCreationResult>)AccessTools.Field(typeof(MegaCrit.Sts2.Core.Rewards.CardReward), "_cards").GetValue(groups[1])!;
                backingCards.Clear();
                AccessTools.Field(typeof(MegaCrit.Sts2.Core.Rewards.CardReward), "_hasBeenRerolled").SetValue(groups[1], true);
                groups[1].Populate();
                Check(Wire.Encode(offered) == Wire.Encode(Offered()));
                runtime.StopRun();
                groups = Groups(); // New native objects after reload must map back to the same frozen groups.
                Check(Wire.Encode(offered) == Wire.Encode(Offered()));
                Console.WriteLine($"PASS {relic.GetType().Name} allocates distinct generated reward groups, partial/empty pools, per-group choices, rerolls and reload");
            }
            finally
            {
                runtimeField.SetValue(null, previousRuntime);
                runtime.StopRun();
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
    private static void CheckRewardCreationContracts()
    {
        var guard = new Harmony("neowscompany.tests.reward-creation");
        var factory = AccessTools.Method(typeof(MegaCrit.Sts2.Core.Factories.CardFactory), "CreateForReward",
            [typeof(Player), typeof(int), typeof(CardCreationOptions)]);
        guard.Patch(factory, transpiler: new HarmonyMethod(typeof(GeneratedRewardFactoryPatch), "Transpiler"));
        guard.Patch(AccessTools.Method(typeof(MegaCrit.Sts2.Core.Factories.CardFactory), "RollForUpgrade",
            [typeof(Player), typeof(CardModel), typeof(decimal), typeof(MegaCrit.Sts2.Core.Random.Rng)]),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(CaptureUpgradeRoll)));
        guard.Patch(AccessTools.Method(typeof(Hook), nameof(Hook.ModifyCardRewardUpgradeOdds)),
            postfix: new HarmonyMethod(typeof(Smoke), nameof(ForceUpgradeOdds)));
        guard.Patch(AccessTools.Method(typeof(CardCmd), nameof(CardCmd.Upgrade),
            [typeof(CardModel), typeof(MegaCrit.Sts2.Core.Nodes.CommonUi.CardPreviewStyle)]),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(UpgradeWithoutVisuals)));
        guard.Patch(AccessTools.Method(typeof(CardRewardAlternative), nameof(CardRewardAlternative.Generate)),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipRewardButtons)));
        try
        {
            var owner = Player.CreateForNewRun<Regent>(UnlockState.all, 20);
            _ = RunState.CreateForTest([owner], acts: [ModelDb.Act<Overgrowth>()], seed: "REWARD_PIPELINE");
            var direct = new CardForm { Cost = new() { Energy = 1 }, Effects = [new() { Kind = EffectKind.Block, Amount = 5 }] };
            var listener = new CardForm { Cost = new() { Energy = 1 }, Rules = [new() { Trigger = new() { Event = RuleEvent.TurnEnd }, Effects = [new() { Kind = EffectKind.Block, Amount = 4 }] }] };
            var attack = direct with { Effects = [new() { Kind = EffectKind.Damage, Target = "enemy", Amount = 5 }] };
            CardDefinition Definition(ForgeCardType type, CardForm form) => new()
            {
                Name = "奖励流程", Type = type, Rarity = ForgeRarity.Uncommon, Forms = [form, form]
            };
            CardDefinition[] definitions = [Definition(ForgeCardType.Skill, direct), Definition(ForgeCardType.Power, listener), Definition(ForgeCardType.Attack, attack)];
            var options = CardCreationOptions.ForRoom(owner, RoomType.Monster)
                .WithRarityOdds(CardRarityOddsType.Uniform).WithFlags(CardCreationFlags.IsCardReward);
            List<CardCreationResult> Create(CardCreationOptions creationOptions)
            {
                using var scope = new GeneratedRewardCreation(owner, creationOptions, () => definitions);
                return MegaCrit.Sts2.Core.Factories.CardFactory.CreateForReward(owner, 3, creationOptions).ToList();
            }
            _generatedUpgradeRolls = 0;
            var results = Create(options);
            Check(results.Count == 6 && results.Take(3).All(c => c.Card is not NeowGeneratedCard));
            Check(_generatedUpgradeRolls == 3 && results.Skip(3).All(c => c.Card.IsUpgraded));
            Check(MegaCrit.Sts2.Core.Factories.CardFactory.CreateForReward(owner, 3, options).All(c => c.Card is not NeowGeneratedCard));
            _generatedUpgradeRolls = 0;
            results = Create(options.WithFlags(CardCreationFlags.NoUpgradeRoll));
            Check(_generatedUpgradeRolls == 0 && results.Skip(3).All(c => !c.Card.IsUpgraded));

            foreach (var relic in new RelicModel[] { ModelDb.Relic<FrozenEgg>().ToMutable(), ModelDb.Relic<ToxicEgg>().ToMutable(), ModelDb.Relic<MoltenEgg>().ToMutable() })
                owner.AddRelicInternal(relic, -1, true);
            results = Create(options.WithFlags(CardCreationFlags.NoUpgradeRoll));
            Check(results.Skip(3).All(c => c.Card.IsUpgraded && c.ModifyingRelics.Count() == 1));
            results = Create(options.WithFlags(CardCreationFlags.NoUpgrades));
            Check(results.Skip(3).All(c => !c.Card.IsUpgraded));
            foreach (var relic in owner.Relics.ToArray()) owner.RemoveRelicInternal(relic, true);

            owner.AddRelicInternal(ModelDb.Relic<FresnelLens>().ToMutable(), -1, true);
            results = Create(options.WithFlags(CardCreationFlags.NoUpgradeRoll));
            var blockCard = (NeowGeneratedCard)results[3].Card;
            Check(blockCard.GainsBlock && blockCard.Enchantment is MegaCrit.Sts2.Core.Models.Enchantments.Nimble { Amount: 2 });
            Check(GeneratedEffectPreview.EnchantBlock(blockCard, 5) == 7);
            Check(!results[4].Card.GainsBlock && results[4].Card.Enchantment is null);
            foreach (var type in new[] { ForgeCardType.Skill, ForgeCardType.Power })
            {
                var card = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable();
                card.DefinitionPayload = Wire.Encode(Definition(type, listener));
                Check(!card.GainsBlock);
                card.DefinitionPayload = Wire.Encode(Definition(type, direct with { Rules = listener.Rules }));
                Check(card.GainsBlock);
                var nested = attack with { Effects = [attack.Effects![0] with { OnFatal = direct.Effects }] };
                card.DefinitionPayload = Wire.Encode(Definition(ForgeCardType.Attack, nested));
                Check(card.GainsBlock);
            }
            foreach (var relic in owner.Relics.ToArray()) owner.RemoveRelicInternal(relic, true);
            var crucible = (SilverCrucible)ModelDb.Relic<SilverCrucible>().ToMutable();
            crucible.TimesUsed = 2;
            owner.AddRelicInternal(crucible, -1, true);
            results = Create(options.WithFlags(CardCreationFlags.NoUpgradeRoll));
            Check(crucible.TimesUsed == 3 && results.Skip(3).All(c => c.Card.IsUpgraded && c.ModifyingRelics.Single() == crucible));
            foreach (var relic in owner.Relics.ToArray()) owner.RemoveRelicInternal(relic, true);
            var reward = new MegaCrit.Sts2.Core.Rewards.CardReward(options, 3, owner, null);
            using (new GeneratedRewardCreation(owner, options, () => definitions))
            {
                reward.Populate();
                var cards = reward.Cards.ToArray();
                Check(cards.Length == 6 && cards.Skip(3).All(c => c is NeowGeneratedCard));
                reward.Populate();
                Check(reward.Cards.SequenceEqual(cards));
            }
            using (new GeneratedRewardCreation(owner, options, () => []))
                Check(MegaCrit.Sts2.Core.Factories.CardFactory.CreateForReward(owner, 3, options).Count() == 3);
            // A failed definition batch leaves vanilla creation usable and unwinds the scope.
            using (new GeneratedRewardCreation(owner, options, () => throw new FormatException("fixture")))
                Check(MegaCrit.Sts2.Core.Factories.CardFactory.CreateForReward(owner, 3, options).Count() == 3);
            Console.WriteLine("PASS generated rewards use native random upgrades, flags, all three eggs, Fresnel eligibility and one Silver Crucible charge; scope/failure isolation");
            CheckMultipleRewardGroups(guard, definitions[0]);
        }
        finally { guard.UnpatchAll(guard.Id); }
    }
    private static class BlockCapture
    {
        internal static ValueProp Props;
        internal static CardPlay? Play;
    }
    private static bool KeepCombatOpen(ref bool __result) { __result = FatalCapture.Ending; return false; }
    private static void CheckFatalContracts(NeowGeneratedCard card, Player owner, CombatState combat)
    {
        // Execute real resource commands and native HP-loss results. Bypass damage animations,
        // attack orchestration and sound; this harness does not establish live combat/UI correctness.
        var guard = new Harmony("neowscompany.tests.fatal");
        guard.Patch(AccessTools.Method(typeof(AttackCommand), nameof(AttackCommand.Execute)), prefix: new HarmonyMethod(typeof(Smoke), nameof(AttackWithoutVisuals)));
        guard.Patch(AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.Damage),
            [typeof(PlayerChoiceContext), typeof(IEnumerable<Creature>), typeof(decimal), typeof(ValueProp), typeof(Creature), typeof(CardModel), typeof(CardPlay), typeof(ModifyDamageHookType)]),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(DamageWithoutVisuals)));
        guard.Patch(AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.Heal)), prefix: new HarmonyMethod(typeof(Smoke), nameof(HealWithoutAnimation)));
        guard.Patch(AccessTools.Method(typeof(Cmd), nameof(Cmd.CustomScaledWait)), prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipCommandWait)));
        guard.Patch(AccessTools.Method(typeof(SfxCmd), nameof(SfxCmd.Play), [typeof(string), typeof(float)]), prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipSound)));
        guard.Patch(AccessTools.Method(typeof(ImpaledPower), nameof(ImpaledPower.AfterApplied)),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipCommandWait)));
        var added = new List<Creature>();
        int oldMaxHp = owner.Creature.MaxHp, oldHp = owner.Creature.CurrentHp, oldGold = owner.Gold;
        Creature Enemy(int hp)
        {
            var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, null);
            enemy.SetMaxHpInternal(hp); enemy.SetCurrentHpInternal(hp); combat.AddCreature(enemy); added.Add(enemy);
            return enemy;
        }
        void ResetEnemies()
        {
            foreach (var enemy in added) combat.RemoveCreature(enemy);
            added.Clear(); FatalCapture.Ending = false; FatalCapture.EndAfterKill = false; FatalCapture.Attacks = 0;
        }
        void Configure(CardEffect[] effects, ForgeCardType type = ForgeCardType.Attack, CardRule[]? rules = null)
        {
            if (card.IsUpgraded) card.DowngradeInternal();
            var form = new CardForm { Cost = new(), Effects = effects, Rules = rules };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "斩杀试炼", Type = type, Rarity = ForgeRarity.Rare, Forms = [form, form] });
        }
        GeneratedExecutionContext Execute(Creature? target, bool triggered = false, CardEffect[]? effects = null, int offset = 0)
        {
            var play = new CardPlay { Card = card, Player = owner, Target = target, Resources = new() { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 }, ResultPile = PileType.Discard, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
            var context = new GeneratedExecutionContext(card, new BlockingPlayerChoiceContext(), play) { Triggered = triggered, EventTargets = target is null ? [] : [target] };
            GeneratedEffectExecutor.ExecuteGroup(context, effects ?? card.ActiveForm.Immediate, offset).GetAwaiter().GetResult();
            return context;
        }
        var gold = new CardEffect { Kind = EffectKind.GainGold, Amount = 7 };
        var damage = new CardEffect { Kind = EffectKind.Damage, Target = "enemy", Amount = 10, OnFatal = [gold] };
        try
        {
            // Native permanent changes, including gain healing, loss above the new cap and gold floor.
            owner.Creature.SetMaxHpInternal(80); owner.Creature.SetCurrentHpInternal(40); owner.Gold = 20;
            Configure([new() { Kind = EffectKind.GainMaxHp, Amount = 3 }, new() { Kind = EffectKind.GainGold, Amount = new() { Stat = "max_hp" } },
                new() { Kind = EffectKind.LoseGold, Amount = 5 }], ForgeCardType.Skill);
            Execute(null);
            Check(owner.Creature.MaxHp == 83 && owner.Creature.CurrentHp == 43 && owner.Gold == 98);
            Check(new GeneratedExecutionContext(card, new BlockingPlayerChoiceContext()).Read(new() { Stat = "gold" }) == 98);
            owner.Creature.SetCurrentHpInternal(83);
            Configure([new() { Kind = EffectKind.LoseMaxHp, Amount = 4 }, new() { Kind = EffectKind.LoseGold, Amount = 999 }], ForgeCardType.Skill);
            Execute(null);
            Check(owner.Creature.MaxHp == 79 && owner.Creature.CurrentHp == 79 && owner.Gold == 0);
            Configure([new() { Kind = EffectKind.GainMaxHp, Amount = 3 }, new() { Kind = EffectKind.GainGold, Amount = 12 },
                new() { Kind = EffectKind.LoseGold, Amount = 2 }, new() { Kind = EffectKind.Block, Amount = new() { Add = [new() { Stat = "max_hp" }, new() { Stat = "gold" }] } }], ForgeCardType.Skill);
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, card.DynamicVars);
            Check(GeneratedEffectPreview.Resolve(card, 3, null, CardPreviewMode.Normal) == 92);
            Check(owner.Creature.MaxHp == 79 && owner.Gold == 0);

            // Nonlethal, skipped and disallowed native fatalities never pay out.
            var enemy = Enemy(20); Configure([damage]); Execute(enemy); Check(owner.Gold == 0 && enemy.CurrentHp == 10);
            Configure([damage with { Condition = new() { Op = Comparison.Eq, Left = 1, Right = 0 } }]); Execute(enemy);
            Check(owner.Gold == 0 && enemy.CurrentHp == 10);
            ((MinionPower)ModelDb.Power<MinionPower>().ToMutable()).ApplyInternal(enemy, 1, silent: true);
            Configure([damage]); Execute(enemy); Check(owner.Gold == 0 && enemy.IsDead);
            ResetEnemies(); enemy = Enemy(10); Execute(enemy); Check(owner.Gold == 7);

            // Uniform and per-target-expression AoEs each pay once, independent of native commands.
            ResetEnemies(); Enemy(5); Enemy(8); owner.Gold = 0;
            Configure([damage with { Target = "all_enemies" }]); Execute(null);
            Check(owner.Gold == 7 && FatalCapture.Attacks == 1);
            ResetEnemies(); Enemy(5); Enemy(8); owner.Gold = 0;
            Configure([damage with { Target = "all_enemies", Amount = new() { Stat = "hp", Of = "target" } }]); Execute(null);
            Check(owner.Gold == 7 && FatalCapture.Attacks == 2);
            ResetEnemies(); Enemy(5); enemy = Enemy(8);
            ((MinionPower)ModelDb.Power<MinionPower>().ToMutable()).ApplyInternal(enemy, 1, silent: true);
            owner.Gold = 0; Configure([damage with { Target = "all_enemies" }]); Execute(null); Check(owner.Gold == 7);

            // Each repeat has its own result. Nested damage is allowed and pays before continuing.
            ResetEnemies(); Enemy(5); Enemy(5); owner.Gold = 0;
            Configure([damage with { Target = "random_enemy", Repeat = 2 }]); Execute(null); Check(owner.Gold == 14);
            ResetEnemies(); enemy = Enemy(5); Enemy(5); owner.Gold = 0;
            Configure([damage with { OnFatal = [damage with { Target = "random_enemy" }, gold] }]); Execute(enemy); Check(owner.Gold == 14);
            ResetEnemies(); enemy = Enemy(5); owner.Gold = 0;
            Configure([damage with { OnFatal = [gold with { Amount = new() { Stat = "damage_dealt" } }] }]); Execute(enemy); Check(owner.Gold == 5);

            // Last-kill payoffs complete; ordinary subsequent effects remain blocked by ending.
            ResetEnemies(); enemy = Enemy(5); owner.Gold = 0; FatalCapture.EndAfterKill = true;
            int beforeMax = owner.Creature.MaxHp;
            Configure([damage with { OnFatal = [new() { Kind = EffectKind.GainMaxHp, Amount = 3 }, gold] }, gold with { Amount = 100 }]);
            var last = Execute(enemy);
            Check(FatalCapture.Ending && owner.Gold == 7 && owner.Creature.MaxHp == beforeMax + 3 && !last.ResolvingFatal);

            ResetEnemies(); enemy = Enemy(20);
            owner.Gold = 0;
            var shot = new CardEffect { Kind = EffectKind.ShootArrow, Target = "enemy", Amount = 5, Hits = 2,
                OnFatal = [gold], OnShoot = [gold with { Amount = new() { Stat = "gold" } }, gold with { Amount = 2 }] };
            Configure([shot]);
            Check(card.Tags.Contains(CardTag.Shoot) && NativeMechanics.Matches(card, new() { Tag = "shoot" }));
            Check(ArrowCmd.GetAvailableArrowCount(owner) == 0);
            Execute(enemy);
            Check(FatalCapture.Attacks == 0 && enemy.CurrentHp == 20 && owner.Gold == 0);
            var hand = owner.PlayerCombatState!.Hand;
            bool wasInHand = card.Pile?.Type == PileType.Hand;
            if (wasInHand) hand.RemoveInternal(card);
            hand.AddInternal(card); // Native cross-character fallback gives a slot when Shoot enters an active pile.
            Check(owner.PlayerCombatState.Arrows.Count == 1 && ArrowCmd.GetAvailableArrowCount(owner) == 1);
            var aim = ModelDb.Power<AimPower>().ToMutable();
            aim.ApplyInternal(owner.Creature, 3, silent: true);
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, enemy, card.DynamicVars);
            Check(card.DynamicVars["E0"].PreviewValue == 7 && ArrowCmd.GetAvailableArrowCount(owner) == 1);
            owner.Creature.RemovePowerInternal(aim);
            Check(card.DynamicVars["E1"].BaseValue == 7 && card.DynamicVars["E3"].BaseValue == 2);
            Execute(enemy);
            Check(FatalCapture.Attacks == 1 && enemy.CurrentHp == 10 && owner.Gold == 2
                && NativeMechanics.ImpaledArrows(enemy, owner) == 1 && ArrowCmd.GetAvailableArrowCount(owner) == 0);
            Execute(enemy);
            Check(FatalCapture.Attacks == 1 && owner.Gold == 2 && enemy.CurrentHp == 10);
            var recall = new CardEffect { Kind = EffectKind.DislodgeArrow, Target = "enemy" };
            Configure([recall], ForgeCardType.Skill);
            Execute(enemy);
            Check(NativeMechanics.ImpaledArrows(enemy, owner) == 0 && ArrowCmd.GetAvailableArrowCount(owner) == 1);

            Configure([shot]);
            owner.Gold = 0;
            Execute(enemy);
            Check(enemy.IsDead && owner.Gold == 16 && ArrowCmd.GetAvailableArrowCount(owner) == 1); // Fatal 7, then derive 7 + 2.
            ResetEnemies(); enemy = Enemy(10);
            owner.Gold = 0; FatalCapture.EndAfterKill = true;
            Execute(enemy);
            Check(enemy.IsDead && owner.Gold == 7 && ArrowCmd.GetAvailableArrowCount(owner) == 1);
            // One slot: killing the original target returns the same arrow before the fatal branch.
            ResetEnemies(); enemy = Enemy(10);
            var survivor = Enemy(25);
            var randomShot = new CardEffect { Kind = EffectKind.ShootArrow, Target = "random_enemy", Amount = 12 };
            Configure([randomShot with { Target = "enemy", OnFatal = [randomShot] }]);
            Check(card.TargetType == TargetType.AnyEnemy && card.Tags.Contains(CardTag.Shoot));
            Execute(enemy);
            Check(enemy.IsDead && survivor.CurrentHp == 13 && FatalCapture.Attacks == 2
                && NativeMechanics.ImpaledArrows(survivor, owner) == 1 && ArrowCmd.GetAvailableArrowCount(owner) == 0);
            var arrows = new NumberExpression { Stat = "impaled_arrows", Of = "enemy" };
            Configure([gold with { Amount = arrows }, gold with { Amount = arrows with { Of = "all_enemies" } }], ForgeCardType.Skill);
            Check(card.TargetType == TargetType.AnyEnemy);
            owner.Gold = 0;
            Execute(survivor);
            Check(owner.Gold == 2);
            Configure([recall], ForgeCardType.Skill); Execute(survivor);

            // A surviving target keeps the arrow, so the nested shot and its payoff both skip.
            ResetEnemies(); enemy = Enemy(30); owner.Gold = 0;
            Configure([randomShot with { OnShoot = [randomShot with { OnShoot = [gold] }] }]);
            Check(card.TargetType == TargetType.Self);
            Execute(null);
            Check(enemy.CurrentHp == 18 && FatalCapture.Attacks == 1 && owner.Gold == 0);
            Configure([recall], ForgeCardType.Skill); Execute(enemy);
            ResetEnemies(); enemy = Enemy(5);
            Configure([damage with { OnFatal = [randomShot with { OnShoot = [gold] }] }]);
            Check(card.Tags.Contains(CardTag.Shoot));
            Execute(enemy);
            Check(enemy.IsDead && owner.Gold == 0 && ArrowCmd.GetAvailableArrowCount(owner) == 1);
            Console.WriteLine("PASS fatal retargeting reuses recovered arrows and skips missing targets or arrows");

            if (!wasInHand) hand.RemoveInternal(card);
            Console.WriteLine("PASS native cross-character arrow slots, aim preview, multi-hit shot, recall and fatal payoff ordering");

            ResetEnemies(); enemy = Enemy(20);
            owner.Gold = 0;
            var arrowRules = new[] { RuleEvent.ArrowShot, RuleEvent.ArrowImpaled, RuleEvent.ArrowDislodged }.Select((kind, i) => new CardRule
            {
                Trigger = new() { Event = kind, Where = kind == RuleEvent.ArrowShot ? null : new() { Target = "enemy" } },
                Condition = new() { Op = Comparison.Eq, Left = new() { Stat = "arrows_available" }, Right = 0 },
                Effects = [gold with { Amount = 1 << i }]
            }).ToArray();
            var listener = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable();
            Configure([], ForgeCardType.Power, arrowRules);
            listener.Configure(card); listener.ApplyInternal(owner.Creature, 1, silent: true);
            try
            {
                Configure([shot with { OnFatal = null, OnShoot = null }]);
                Execute(enemy); Execute(enemy);
                Check(owner.Gold == 3);
                Configure([recall], ForgeCardType.Skill);
                Execute(enemy);
                Check(owner.Gold == 7 && ArrowCmd.GetAvailableArrowCount(owner) == 1);
            }
            finally { owner.Creature.RemovePowerInternal(listener); }
            ResetEnemies(); enemy = Enemy(4);
            Configure([], ForgeCardType.Power,
                [new() { Trigger = new() { Event = RuleEvent.ArrowShot },
                    Effects = [new() { Kind = EffectKind.Damage, Target = "random_enemy", Amount = 9 }] }]);
            listener = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable();
            listener.Configure(card); listener.ApplyInternal(owner.Creature, 1, silent: true);
            try
            {
                owner.Gold = 0;
                Configure([shot]);
                Check(Execute(enemy).DamageDealt == 0 && FatalCapture.Attacks == 0 && enemy.IsDead
                    && owner.Gold == 2 && ArrowCmd.GetAvailableArrowCount(owner) == 1);
            }
            finally { owner.Creature.RemovePowerInternal(listener); }
            Configure([new() { Kind = EffectKind.GainArrowSlots, Amount = 2 }], ForgeCardType.Power);
            Execute(null);
            Check(owner.PlayerCombatState.Arrows.Count == 3 && ArrowCmd.GetAvailableArrowCount(owner) == 3);
            Console.WriteLine("PASS native arrow events observe release, impalement and pre-return dislodge; premature death returns the arrow without claiming Fatal");

            ResetEnemies(); enemy = Enemy(40); owner.Gold = 0;
            Configure([randomShot with { OnShoot = [randomShot with { Hits = 2, OnShoot = [gold] }] }]);
            Execute(null);
            Check(FatalCapture.Attacks == 2 && enemy.CurrentHp == 4 && owner.Gold == 7
                && ArrowCmd.GetAvailableArrowCount(owner) == 1 && NativeMechanics.ImpaledArrows(enemy, owner) == 2);
            Configure([recall], ForgeCardType.Skill); Execute(enemy);
            Check(ArrowCmd.GetAvailableArrowCount(owner) == 3);
            Console.WriteLine("PASS on_shoot nested multi-hit shots consume one arrow per shot and resolve their own payoffs");

            ResetEnemies(); Enemy(20);
            var sad = combat.CreateCard(NativeMechanics.Card("sadness"), owner); hand.AddInternal(sad);
            var otherSad = combat.CreateCard(NativeMechanics.Card("sadness"), owner); hand.AddInternal(otherSad);
            var joyful = combat.CreateCard(NativeMechanics.Card("joy"), owner); hand.AddInternal(joyful);
            var exhaust = new CardEffect { Kind = EffectKind.Exhaust, As = "spent",
                Target = new() { Pile = CardPileName.Hand, Pick = SelectionMode.All, Filter = new() { Id = "sadness" } } };
            var selectSad = exhaust with { Kind = EffectKind.Select, As = "chosen" };
            var chosenCount = new NumberExpression { Stat = "result_count", Id = "chosen" };
            Configure([selectSad, exhaust with { Target = "selected:chosen" },
                gold with { Amount = new() { Add = [chosenCount, new() { Stat = "result_count", Id = "spent" }] } }], ForgeCardType.Skill);
            owner.Gold = 0;
            Check(card.RuntimeDescriptionText(false).Contains("the number of cards selected"));
            var selectedSad = Execute(null);
            Check(selectedSad.Results["chosen"] == 2 && selectedSad.Results["spent"] == 2 && owner.Gold == 4
                && sad.Pile?.Type == PileType.Exhaust && otherSad.Pile?.Type == PileType.Exhaust && joyful.Pile == hand);
            var emptySad = Execute(null);
            Check(emptySad.Results["chosen"] == 0 && emptySad.Results["spent"] == 0 && owner.Gold == 4);
            owner.PlayerCombatState.ExhaustPile.RemoveInternal(sad);
            owner.PlayerCombatState.ExhaustPile.RemoveInternal(otherSad);
            hand.RemoveInternal(joyful);
            Console.WriteLine("PASS native Sadness and Joy filtering, actual exhaust counts and empty selection");

            // Rule damage uses native unpowered results and flattened slots after immediate groups.
            ResetEnemies(); enemy = Enemy(5); owner.Gold = 0;
            var rule = new CardRule { Trigger = new() { Event = RuleEvent.TurnEnd }, Effects = [damage with { Target = "event.target" }, gold with { Amount = 2 }] };
            Configure([damage with { OnFatal = [gold with { Amount = 100 }] }], rules: [rule]);
            Execute(enemy, true, rule.Effects, card.ActiveForm.ImmediateEffects.Length);
            Check(owner.Gold == 9);

            // Nested numeric slots, symbolic payoff amounts, powered block, upgrades and saves.
            ResetEnemies(); enemy = Enemy(5);
            var baseForm = new CardForm { Cost = new(), Effects = [damage with { OnFatal = [new() { Kind = EffectKind.Block, Amount = 4 }, new() { Kind = EffectKind.GainMaxHp, Amount = 3 }] }, new() { Kind = EffectKind.GainGold, Amount = 2 }], Rules = [rule] };
            var upgraded = baseForm with { Effects = [damage with { OnFatal = [new() { Kind = EffectKind.Block, Amount = 4 }, new() { Kind = EffectKind.GainMaxHp, Amount = 4 }] }, new() { Kind = EffectKind.GainGold, Amount = 2 }] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "成长试炼", Type = ForgeCardType.Attack, Rarity = ForgeRarity.Rare, Forms = [baseForm, upgraded] });
            Check(card.DynamicVars["E2"].BaseValue == 3 && ((BlockVar)card.DynamicVars["E1"]).Props == ValueProp.Move);
            bool addedToHand = card.Pile?.Type != PileType.Hand;
            if (addedToHand) owner.PlayerCombatState!.Hand.AddInternal(card);
            card.UpdateDynamicVarPreview(CardPreviewMode.Normal, enemy, card.DynamicVars);
            Check(card.GetDescriptionForPile(PileType.Hand).Contains("斩杀") && card.DynamicVars["E3"].PreviewValue == 2);
            if (addedToHand) owner.PlayerCombatState!.Hand.RemoveInternal(card);
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            Check(card.DynamicVars["E2"].BaseValue == 4);
            var flags = card.BeginUpgradePreview();
            try { Check(card.GetDescriptionForUpgradePreview().Contains("[green]4[/green]点最大生命")); }
            finally { card.EndUpgradePreview(flags); }
            var saved = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable()); saved.Owner = owner;
            Check(saved.DefinitionPayload == card.DefinitionPayload && saved.DynamicVars["E2"].BaseValue == 4);
            var power = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable(); power.Configure(card);
            var restored = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable(); restored.RuntimePayload = power.RuntimePayload;
            Check(restored.RuntimeDescriptionText(true).Contains("获得7枚[gold]金币[/gold]") && restored.RuntimeDescriptionText(true).Contains("获得2枚[gold]金币[/gold]"));

            ResetEnemies(); enemy = Enemy(5); owner.Gold = 0;
            Configure([damage with { OnFatal = [gold with { Amount = new() { Stat = "gold" } }] }, gold]);
            Check(card.RuntimeDescriptionText(true).Contains("你的[gold]金币[/gold]"));
            var inherited = Execute(enemy);
            Check(owner.Gold == 7 && inherited.Selections.Count == 0);
            ResetEnemies(); enemy = Enemy(5);
            var chosen = combat.CreateCard<NeowGeneratedCard>(owner);
            owner.PlayerCombatState!.Hand.AddInternal(chosen);
            try
            {
                var select = new CardEffect { Kind = EffectKind.Select, Target = new() { Pile = CardPileName.Hand, Pick = SelectionMode.All }, As = "outer" };
                Configure([select, damage with { OnFatal = [select with { As = "inner" }, new() { Kind = EffectKind.Upgrade, Target = "selected:outer" }] }]);
                inherited = Execute(enemy);
                Check(chosen.IsUpgraded && inherited.Selections.ContainsKey("outer") && !inherited.Selections.ContainsKey("inner"));
            }
            finally { owner.PlayerCombatState.Hand.RemoveInternal(chosen); }
            ResetEnemies(); enemy = Enemy(5);
            Configure([damage with { OnFatal = [new() { Kind = EffectKind.GainGold, Amount = new() { Stat = "damage_dealt" } }] }]);
            // A failing nested action restores scope/fatal state and clears the shared operation budget.
            var failurePlay = new CardPlay { Card = card, Player = owner, Target = enemy, Resources = new() { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 }, ResultPile = PileType.Discard, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
            var failure = new GeneratedExecutionContext(card, new BlockingPlayerChoiceContext(), failurePlay);
            failure.Amounts[1] = decimal.MaxValue;
            try { GeneratedEffectExecutor.ExecuteGroup(failure, card.ActiveForm.Immediate, 0).GetAwaiter().GetResult(); throw new Exception("Expected fatal expression overflow."); }
            catch (OverflowException) { Check(!failure.ResolvingFatal); }
            Console.WriteLine("PASS native HP/gold commands, fatal eligibility/results, AoE/repeat/nesting/last kill and nested preview/upgrade/save slots");
        }
        finally
        {
            ResetEnemies(); guard.UnpatchAll(guard.Id);
            owner.Creature.SetMaxHpInternal(oldMaxHp); owner.Creature.SetCurrentHpInternal(oldHp); owner.Gold = oldGold;
        }
    }
    private static void CheckMelodyContracts(Player owner, CombatState combat)
    {
        var history = CombatManager.Instance.History;
        history.Clear();
        var card = combat.CreateCard<NeowGeneratedCard>(owner);
        var form = new CardForm { Cost = new(), Effects = [new() { Kind = EffectKind.Block, Amount = new() { Stat = "melody_count" } }] };
        card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "旋律契约", Type = ForgeCardType.Skill,
            Rarity = ForgeRarity.Common, Tags = ["wah", "cho", "ki"], Forms = [form, form] });
        Check(card.Title == "哇 啾 叽 旋律契约" && card.RuntimeTitle().GetFormattedText() == card.Title);
        Check(!card.RuntimeDescriptionText(true).Contains("哇[gold]旋律[/gold]"));
        var rule = new CardRule
        {
            Trigger = new() { Event = RuleEvent.MelodyGained, Where = new() { Melody = "ki" }, Filter = new() { Tag = "wah" } },
            Effects = [new() { Kind = EffectKind.GainGold, Amount = 1 }]
        };
        var anyMelody = rule with { Trigger = new() { Event = RuleEvent.MelodyGained }, Effects = [new() { Kind = EffectKind.GainGold, Amount = 2 }] };
        var ruleForm = new CardForm { Cost = new(), Rules = [rule, anyMelody] };
        var powerCard = combat.CreateCard<NeowGeneratedCard>(owner);
        powerCard.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "旋律监听", Type = ForgeCardType.Power,
            Rarity = ForgeRarity.Common, Forms = [ruleForm, ruleForm] });
        var power = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable();
        power.Configure(powerCard); power.ApplyInternal(owner.Creature, 1, silent: true);
        var hand = owner.PlayerCombatState!.Hand;
        int previousGold = owner.Gold;
        var guard = new Harmony("neowscompany.tests.melody");
        guard.Patch(AccessTools.Method(typeof(SfxCmd), nameof(SfxCmd.Play), [typeof(string), typeof(float)]),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipSound)));
        guard.Patch(AccessTools.PropertyGetter(typeof(PowerModel), nameof(PowerModel.ResolvedBigIconPath)),
            prefix: new HarmonyMethod(typeof(Smoke), nameof(SkipPowerIconPath)));
        try
        {
            hand.AddInternal(card);
            Check(GeneratedEffectPreview.Resolve(card, 0, null, CardPreviewMode.Normal) == 3 && MelodyCmd.MelodyCount(owner) == 0);
            card.UpgradeInternal(silent: true); card.FinalizeUpgradeInternal();
            var restored = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable());
            Check(restored.Tags.ToHashSet().SetEquals([CardTag.Wah, CardTag.Cho, CardTag.Ki]));
            CardPlay MakePlay(int index) => new()
            {
                Card = card, Player = owner, Target = null, Resources = new() { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 },
                ResultPile = PileType.Discard, PlayIndex = index, PlayCount = 2, IsAutoPlay = index > 0
            };
            var play = MakePlay(0);
            var nested = MakePlay(1);
            history.CardPlayStarted(combat, play);
            history.CardPlayStarted(combat, nested);
            var choice = new BlockingPlayerChoiceContext();
            power.AfterCardPlayed(choice, nested).GetAwaiter().GetResult();
            Check(owner.Gold == previousGold);
            power.AfterCardPlayed(choice, play).GetAwaiter().GetResult();
            Check(owner.Gold == previousGold + 7 && MelodyCmd.MelodyCount(owner) == 3);
            var context = new GeneratedExecutionContext(card, choice, play);
            Check(context.Read(new() { Stat = "melody", Id = "ki" }) == 1);
            var capture = new StateCapture();
            var state = capture.Detach(capture.State(combat, owner)).GetProperty("player_combat");
            Check(state.GetProperty("melodies").EnumerateArray().Select(melody => melody.GetString()).SequenceEqual(["wah", "cho", "ki"]));
            Check(capture.Detach(capture.Card(card)).GetProperty("tags").GetArrayLength() == 3);

            MelodyCmd.LoseAll(owner);
            Check(context.Read(new() { Stat = "melody_count" }) == 0 && context.Read(new() { Stat = "melody", Id = "ki" }) == 0);
            Check(capture.Detach(capture.State(combat, owner)).GetProperty("player_combat").GetProperty("melodies").GetArrayLength() == 0);
            Check(GeneratedEffectPreview.Resolve(card, 0, null, CardPreviewMode.Normal) == 3);
            var regained = MakePlay(0);
            history.CardPlayStarted(combat, regained);
            power.AfterCardPlayed(choice, regained).GetAwaiter().GetResult();
            Check(owner.Gold == previousGold + 14 && context.Read(new() { Stat = "melody_count" }) == 3);
        }
        finally
        {
            hand.RemoveInternal(card); owner.Creature.RemovePowerInternal(power); owner.Gold = previousGold;
            history.Clear(); guard.UnpatchAll(guard.Id);
        }
        Console.WriteLine("PASS native melody gain across nested plays and same-turn resets, preview, event filtering and saved tags");
    }
    private static bool SkipPowerIconPath(ref string __result) { __result = ""; return false; }

    private static class FatalCapture
    {
        internal static bool Ending;
        internal static bool EndAfterKill;
        internal static int Attacks;
    }
    private static DamageResult[] NativeTestDamage(IEnumerable<Creature> targets, decimal amount, ValueProp props)
    {
        var creatures = targets.Where(t => t.IsAlive).ToArray();
        var results = creatures.Select(target =>
        {
            var loss = target.LoseHpInternal(amount);
            return new DamageResult(target, props)
            {
                UnblockedDamage = loss.hpLost, OverkillDamage = loss.overkillAmount, WasTargetKilled = loss.killed
            };
        }).ToArray();
        if (FatalCapture.EndAfterKill && creatures.FirstOrDefault()?.CombatState is { } combat && combat.Enemies.All(t => t.IsDead)) FatalCapture.Ending = true;
        return results;
    }
    private static bool AttackWithoutVisuals(AttackCommand __instance, ref Task<AttackCommand> __result)
    {
        FatalCapture.Attacks++;
        var targets = (IReadOnlyList<Creature>)AccessTools.Method(typeof(AttackCommand), "GetPossibleTargets").Invoke(__instance, null)!;
        decimal amount = (decimal)AccessTools.Field(typeof(AttackCommand), "_damagePerHit").GetValue(__instance)!;
        var results = (List<List<DamageResult>>)AccessTools.Field(typeof(AttackCommand), "_results").GetValue(__instance)!;
        int hits = (int)AccessTools.Field(typeof(AttackCommand), "_hitCount").GetValue(__instance)!;
        for (int hit = 0; hit < hits; hit++) results.Add(NativeTestDamage(targets, amount, __instance.DamageProps).ToList());
        __result = Task.FromResult(__instance); return false;
    }
    private static bool DamageWithoutVisuals(IEnumerable<Creature>? targets, decimal amount, ValueProp props, ref Task<IEnumerable<DamageResult>> __result)
    {
        __result = Task.FromResult<IEnumerable<DamageResult>>(NativeTestDamage(targets ?? [], amount, props)); return false;
    }
    private static void HealWithoutAnimation(ref bool playAnim) => playAnim = false;
    private static bool SkipCommandWait(ref Task __result) { __result = Task.CompletedTask; return false; }
    private static bool SkipSound() => false;
    private static bool GainBlockWithoutVisuals(Creature creature, decimal amount, ValueProp props, CardPlay? cardPlay, ref Task<decimal> __result)
    {
        BlockCapture.Props = props; BlockCapture.Play = cardPlay;
        decimal modified = Math.Max(0, Hook.ModifyBlock(creature.CombatState!, creature, amount, props, cardPlay?.Card, cardPlay, out _));
        creature.GainBlockInternal(modified);
        __result = Task.FromResult(modified);
        return false;
    }
    private static void CheckTextContracts()
    {
        foreach (var character in new CharacterModel[] { ModelDb.Character<Ironclad>(), ModelDb.Character<Silent>(), ModelDb.Character<Regent>(), ModelDb.Character<Necrobinder>(), ModelDb.Character<Defect>(), ModelDb.Character<Fool>() })
        {
            var owner = Player.CreateForNewRun(character, UnlockState.all, 10);
            // Text requires an owner for the native character energy icon, no inventory or combat effects.
            var card = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable(); card.Owner = owner;
            Check(card.Pool == character.CardPool && card.VisualCardPool == character.CardPool);
            Check(((NeowGeneratedCard)card.ClonePreservingMutability()).Pool == character.CardPool);
            var rule = new CardRule { Trigger = new() { Event = RuleEvent.CardPlayed, Filter = new() { Cost = 0 } }, Effects = [new() { Kind = EffectKind.GainEnergy, Amount = 2 }, new() { Kind = EffectKind.GainStars, Amount = 3 }, new() { Kind = EffectKind.Block, Amount = 1 }] };
            var form = new CardForm { Cost = new() { Energy = 1 }, Rules = [rule] };
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "费用图标", Type = ForgeCardType.Power, Rarity = ForgeRarity.Rare, Forms = [form, form] });
            string prefix = EnergyIconHelper.GetPrefix(card);
            string icon = $"[img]res://images/packed/sprite_fonts/{prefix}_energy_icon.png[/img]";
            string text = card.RuntimeDescriptionText(true);
            Check(prefix == character.CardPool.EnergyColorName && text.Contains("耗能为0" + icon + "的牌") && text.Contains("获得" + icon + icon) && !text.Contains("本场战斗") && !text.Contains("点星"));
            card.DynamicVars["E2"].BaseValue = 5;
            var power = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable(); power.Configure(card);
            power.ApplyInternal(owner.Creature, 1, silent: true);
            string description = power.RuntimeDescriptionText(true);
            Check(description.Contains("耗能为0" + icon + "的牌") && description.Contains("获得5点[gold]格挡[/gold]") && !description.Contains("本场战斗"));
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            text = card.RuntimeDescriptionText(true);
            Check(text.Contains("耗能为0" + icon + "的牌") && !text.Contains("本场战斗"));
        }
        Console.WriteLine("PASS all six character card/visual pools, cloned pools, energy icons in card/upgrade/power text and captured listener amounts");
    }
    private static void CheckFormulaUpgradeContracts(Player owner)
    {
        NumberExpression Event(int multiplier) => new() { Mul = [multiplier, new() { Stat = "event_amount" }] };
        NumberExpression Hand(int multiplier) => new() { Add = [multiplier, new() { Mul = [multiplier, new() { Stat = "hand_size" }] }] };
        NumberExpression Debuffs(int flat, int multiplier) => new() { Add = [flat,
            new() { Mul = [multiplier, new() { Stat = "power", Of = "target", Id = "weak" }] },
            new() { Mul = [multiplier, new() { Stat = "power", Of = "target", Id = "vulnerable" }] }] };
        var fixtures = new[] { ("星轨回响", Event(2), Event(3), true, 1), ("星火燎原", Hand(2), Hand(3), false, 2),
            ("双星裁决", Debuffs(4, 2), Debuffs(6, 3), false, 3) };
        foreach (var (name, before, after, triggered, greenCount) in fixtures)
        {
            CardForm Form(NumberExpression expression)
            {
                var effect = new CardEffect { Kind = EffectKind.Damage, Target = triggered ? "random_enemy" : "enemy", Amount = expression };
                return triggered ? new() { Cost = new() { Energy = 1 }, Rules = [new() { Trigger = new() { Event = RuleEvent.StarsSpent }, Effects = [effect] }] }
                    : new() { Cost = new() { Energy = 1 }, Effects = [effect] };
            }
            var card = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable(); card.Owner = owner;
            card.DefinitionPayload = Wire.Encode(new CardDefinition { Name = name, Type = triggered ? ForgeCardType.Power : ForgeCardType.Attack,
                Rarity = ForgeRarity.Uncommon, Forms = [Form(before), Form(after)] });
            card.UpgradeInternal(); card.FinalizeUpgradeInternal();
            Check(!card.RuntimeDescriptionText(true).Contains("[green]"));
            void Preview(NeowGeneratedCard preview)
            {
                var flags = preview.BeginUpgradePreview();
                try
                {
                    string text = preview.GetDescriptionForUpgradePreview();
                    Check(text.Split("[green]").Length - 1 == greenCount && text.Contains("[green]3[/green]"));
                    if (name == "双星裁决") Check(text.Contains("[green]6[/green]") && !text.Contains("[green]目标"));
                    if (triggered) Check(text.Contains("花费[img]res://images/packed/sprite_fonts/star_icon.png[/img]时"));
                }
                finally { preview.EndUpgradePreview(flags); }
            }
            Preview(card);
            var loaded = (NeowGeneratedCard)CardModel.FromSerializable(card.ToSerializable()); loaded.Owner = owner;
            Preview(loaded);
            card.DowngradeInternal();
            var baseFlags = card.BeginUpgradePreview();
            try { Check(!card.GetDescriptionForUpgradePreview().Contains("[green]")); }
            finally { card.EndUpgradePreview(baseFlags); }
        }
        var block = new NumberExpression { Stat = "block", Of = "self" };
        CardForm Punch(NumberExpression amount) => new() { Cost = new() { Energy = 1 }, Keywords = [ForgeKeyword.Retain],
            Effects = [new() { Kind = EffectKind.Damage, Target = "enemy", Amount = amount }] };
        CardForm Barrage(int threshold, int damage) => new() { Cost = new() { Energy = 2 }, Rules = [new()
        {
            Trigger = new() { Event = RuleEvent.TurnEnd },
            Condition = new() { Op = Comparison.Ge, Left = new() { Stat = "block" }, Right = threshold },
            Effects = [new() { Kind = EffectKind.Damage, Target = "all_enemies", Amount = damage }]
        }] };
        foreach (var definition in new[]
        {
            new CardDefinition { Name = "蓄甲崩拳", Type = ForgeCardType.Attack, Rarity = ForgeRarity.Uncommon,
                Forms = [Punch(block), Punch(new() { Add = [block, 4] })] },
            new CardDefinition { Name = "壁垒炮击", Type = ForgeCardType.Power, Rarity = ForgeRarity.Rare,
                Forms = [Barrage(15, 12), Barrage(12, 16)] }
        })
        {
            var upgraded = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable(); upgraded.Owner = owner;
            upgraded.DefinitionPayload = Wire.Encode(definition);
            upgraded.UpgradeInternal(); upgraded.FinalizeUpgradeInternal();
            var loaded = (NeowGeneratedCard)CardModel.FromSerializable(upgraded.ToSerializable()); loaded.Owner = owner;
            foreach (var preview in new[] { upgraded, loaded })
            {
                Check(!preview.RuntimeDescriptionText(true).Contains("[green]"));
                var flags = preview.BeginUpgradePreview();
                try
                {
                    string text = preview.GetDescriptionForUpgradePreview();
                    Check(!text.Contains("[green]你的[gold]格挡[/gold]"));
                    if (definition.Type == ForgeCardType.Attack)
                        Check(text.Contains("(你的[gold]格挡[/gold] + [green]4[/green])") && text.Split("[green]").Length == 2);
                    else
                        Check(text.Contains("你的[gold]格挡[/gold] ≥ [green]12[/green]") && text.Contains("[green]16[/green]点伤害"));
                }
                finally { preview.EndUpgradePreview(flags); }
                Check(!preview.RuntimeDescriptionText(true).Contains("[green]"));
                preview.DowngradeInternal();
                Check(!preview.GetDescriptionForUpgradePreview().Contains("[green]"));
            }
        }
        Console.WriteLine("PASS added formula terms and rule thresholds highlight independently through native upgrade/save/load/downgrade previews");
        var furnaceForm = new CardForm { Cost = new() { Energy = 1 }, Rules = [new() { Trigger = new() { Event = RuleEvent.StarsSpent, Limit = new() { Count = 2, Within = CounterScope.Turn } }, Effects = [new() { Kind = EffectKind.Forge, Amount = 1 }] }] };
        var furnace = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable(); furnace.Owner = owner;
        furnace.DefinitionPayload = Wire.Encode(new CardDefinition { Name = "星火熔炉", Type = ForgeCardType.Power, Rarity = ForgeRarity.Uncommon, Forms = [furnaceForm, furnaceForm] });
        var power = (GeneratedEffectPower)ModelDb.Power<GeneratedEffectPower>().ToMutable(); power.Configure(furnace); power.ApplyInternal(owner.Creature, 1, silent: true);
        const string iconTrigger = "每当你花费[img]res://images/packed/sprite_fonts/star_icon.png[/img]时";
        Check(furnace.RuntimeDescriptionText(true).Contains(iconTrigger) && power.RuntimeDescriptionText(true).Contains(iconTrigger));
        Console.WriteLine("PASS all three Regent formula upgrades highlight changed coefficients through native descriptions/save/load/downgrade; star event icons in card and power text");
    }
    private static void CheckNativeConversionContracts()
    {
        NativeCardSnapshot Capture<T>() where T : CardModel
        {
            var canonical = ModelDb.Card<T>();
            var native = (CardModel)canonical.ToMutable();
            NativeCardForm Form() => new()
            {
                Cost = new() { Energy = native.EnergyCost.GetWithModifiers(CostModifiers.None),
                    Stars = native.BaseStarCost >= 0 ? native.BaseStarCost : null,
                    EnergyX = native.EnergyCost.CostsX ? true : null, StarsX = native.HasStarCostX ? true : null },
                Variables = native.DynamicVars.ToDictionary(v => v.Key, v => v.Value.BaseValue),
                Keywords = native.Keywords.Select(k => k.ToString()).ToArray(), Tags = native.Tags.Select(t => t.ToString()).ToArray(),
                Target = native.TargetType.ToString()
            };
            var basic = Form(); native.UpgradeInternal(); native.FinalizeUpgradeInternal();
            return new() { Id = canonical.Id.Entry, ClassName = typeof(T).Name, Name = typeof(T).Name,
                Type = canonical.Type.ToString(), Rarity = canonical.Rarity.ToString(), Forms = [basic, Form()] };
        }
        var armaments = NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.Armaments>());
        Check(armaments.Status == NativeConversionStatus.EffectsMapped && armaments.Definition!.Forms[1].Immediate[1].Target!.Pick == SelectionMode.All);
        var grit = NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.TrueGrit>()).Definition!;
        Check(grit.Forms[0].Immediate[0].Amount!.Value == 7 && grit.Forms[1].Immediate[0].Amount!.Value == 9);
        Check(grit.Forms[0].Immediate[1].Target!.Pick == SelectionMode.Random && grit.Forms[1].Immediate[1].Target!.Pick == SelectionMode.Choose);
        var bash = NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.Bash>());
        Check(bash.Status == NativeConversionStatus.Partial && bash.Definition!.Forms[1].Immediate[1].Amount!.Value == 3);
        var feed = NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.Feed>()).Definition!;
        Check(feed.Forms[1].Immediate[0].Amount!.Value == 12 && feed.Forms[1].Immediate[0].OnFatal![0].Amount!.Value == 4);
        var gamble = NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.RoyalGamble>()).Definition!;
        Check(gamble.Forms[0].Cost.Stars == 5 && gamble.Forms[1].Tags.Contains(ForgeKeyword.Retain));
        var hotfix = NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.Hotfix>()).Definition!;
        Check(hotfix.Forms[0].Tags.Contains(ForgeKeyword.Exhaust) && !hotfix.Forms[1].Tags.Contains(ForgeKeyword.Exhaust));
        Check(hotfix.Forms[0].Immediate[0].Until == LifetimeKind.Turn);
        var slam = NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.BodySlam>()).Definition!;
        Check(slam.Forms[0].Cost.Energy == 1 && slam.Forms[1].Cost.Energy == 0 && slam.Forms[0].Immediate[0].Amount!.Stat == "block");
        var whirlwind = NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.Whirlwind>());
        Check(whirlwind.Status == NativeConversionStatus.Partial && whirlwind.Definition!.Forms[0].Cost.EnergyX == true);
        Check(NativeCardConversion.Convert(Capture<MegaCrit.Sts2.Core.Models.Cards.Darkness>()).Status == NativeConversionStatus.Unsupported);
        foreach (var definition in new[] { armaments.Definition!, grit, bash.Definition!, feed, gamble, hotfix, slam, whirlwind.Definition! })
        {
            var generated = (NeowGeneratedCard)ModelDb.Card<NeowGeneratedCard>().ToMutable();
            generated.DefinitionPayload = Wire.Encode(definition);
            Check(generated.ActiveForm.Cost.Energy == definition.Forms[0].Cost.Energy);
            generated.UpgradeInternal(); generated.FinalizeUpgradeInternal();
            Check(Wire.Encode(generated.ActiveForm) == Wire.Encode(definition.Forms[1]));
        }
        Console.WriteLine("PASS native-to-protocol mapping preserves upgrade costs, keywords, selections, fatal rewards and generated-card reconstruction; gaps remain explicit");
    }
    private static async Task CheckGenerationSessionCleanup()
    {
        string directory = Path.Combine(Path.GetTempPath(), "neow-session-tests-" + Guid.NewGuid().ToString("N"));
        var config = new ForgeConfig { GenerationTiming = GenerationTiming.WaitOnReward, RecordGenerationPrompts = false };
        var card = new CardDefinition
        {
            Name = "历史层候选", Type = ForgeCardType.Attack, Rarity = ForgeRarity.Common,
            Forms = new[] { 5, 7 }.Select(amount => new CardForm
            { Cost = new() { Energy = 1 }, Effects = [new() { Kind = EffectKind.Damage, Target = "enemy", Amount = amount }] }).ToArray()
        };
        var runtime = new ForgeRuntime(directory, config);
        var pending = new List<(GenerationSession Session, PendingGeneration Generator)>();
        CandidatePool Pool() => (CandidatePool)AccessTools.Field(typeof(ForgeRuntime), "_pool").GetValue(runtime)!;
        async Task<(GenerationSession Session, PendingGeneration Generator)> Attach(int floor, bool won = false)
        {
            var generator = new PendingGeneration();
            string key = "floor-" + floor;
            var pool = Pool();
            var session = new GenerationSession(key, config, generator, (_, _) => { }, cards => pool.Add(key, cards));
            var context = new GenerationContext
            {
                CombatKey = key, Run = System.Text.Json.JsonSerializer.SerializeToElement(new { character = "IRONCLAD" }),
                State = System.Text.Json.JsonSerializer.SerializeToElement(new { hp = 50 }), RecentEvents = []
            };
            AccessTools.Field(typeof(ForgeRuntime), "_session").SetValue(runtime, session);
            AccessTools.Field(typeof(ForgeRuntime), "_sessionFloor").SetValue(runtime, floor);
            AccessTools.Field(typeof(ForgeRuntime), "_won").SetValue(runtime, won);
            Check(session.TryPrefetch(context, DateTimeOffset.UtcNow));
            pending.Add((session, generator));
            await generator.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            return (session, generator);
        }
        async Task Finish((GenerationSession Session, PendingGeneration Generator) request)
        {
            // Also exercise a provider that returns after cancellation instead of observing its token.
            request.Generator.Result.TrySetResult(new() { Cards = [card] });
            await request.Session.WaitForPendingAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        try
        {
            runtime.ResumeRun("run-a");
            var pool = Pool();
            var retired = await Attach(3, won: true);
            runtime.Reset();
            var paused = await Attach(5);
            AtomicStore.Write(Path.Combine(directory, "config.json"), config);
            runtime.SaveConfig(config with { Enabled = false });
            Check(paused.Generator.Token.IsCancellationRequested && retired.Generator.Token.IsCancellationRequested);
            await Finish(paused);
            await Finish(retired);
            Check(!pool.HasCandidates);
            runtime.SaveConfig(config);
            runtime.Reset();
            var history = await Attach(3, won: true);
            runtime.Reset(); // Native room teardown has already detached the successful combat.
            var current = await Attach(5);
            Check(pool.FreezeReward("floor-5", 1).Length == 0);
            runtime.UnloadRun(5, graceful: true);
            Check(current.Generator.Token.IsCancellationRequested && !history.Generator.Token.IsCancellationRequested);
            runtime.ResumeRun("run-a");
            runtime.UnloadRun(5, graceful: true); runtime.ResumeRun("run-a");
            Check(ReferenceEquals(pool, Pool()) && !history.Generator.Token.IsCancellationRequested);
            await Finish(current); Check(!pool.HasCandidates);
            await Finish(history);
            Check(pool.HasCandidates && pool.FreezeReward("floor-5", 1).Length == 0);
            var restored = new CandidatePool(Path.Combine(directory, "data", "runs", "run-a.json"), "run-a", config.CandidatePoolCapacity);
            Check(restored.HasCandidates && pool.FreezeReward("floor-6", 1).Single().Name == card.Name);
            Console.WriteLine("PASS repeated same-run reload cancels only the current floor and preserves historical publication, persistence and frozen rewards");

            var rewardPending = await Attach(6, won: true);
            runtime.Reset(); // A won session from this floor is retired before CleanUp is called.
            runtime.UnloadRun(6, graceful: true);
            Check(rewardPending.Generator.Token.IsCancellationRequested);
            await Finish(rewardPending); Check(!pool.HasCandidates);

            var previousRoom = await Attach(7, won: true);
            runtime.UnloadRun(8, graceful: true); // An event floor may have no session of its own.
            runtime.ResumeRun("run-a");
            Check(!previousRoom.Generator.Token.IsCancellationRequested);
            runtime.UnloadRun(8, graceful: true);
            Check(!previousRoom.Generator.Token.IsCancellationRequested);
            Console.WriteLine("PASS reload cancels retired requests from this floor and retains the previous combat across event-room reloads");

            runtime.ResumeRun("run-b");
            Check(previousRoom.Generator.Token.IsCancellationRequested && !ReferenceEquals(pool, Pool()));
            await Finish(previousRoom);
            Check(!pool.HasCandidates && !Pool().HasCandidates);
            foreach (bool shutdown in new[] { false, true })
            {
                var older = await Attach(2, won: true); runtime.Reset();
                var active = await Attach(4);
                if (shutdown) runtime.UnloadRun(4, graceful: false);
                else runtime.StopRun();
                Check(older.Generator.Token.IsCancellationRequested && active.Generator.Token.IsCancellationRequested);
                await Finish(older); await Finish(active);
                runtime.ResumeRun("run-b"); Check(!Pool().HasCandidates);
            }
            Console.WriteLine("PASS new runs, run endings and process shutdown cancel all sessions without leaking late results into either pool");
        }
        finally
        {
            runtime.StopRun();
            foreach (var request in pending) await Finish(request);
        }
    }

    private sealed class PendingGeneration : IContentGenerator<CardBatch>
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<CardBatch> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken Token { get; private set; }
        public Task<CardBatch> GenerateAsync(Prompt prompt, CancellationToken cancellationToken)
        {
            Token = cancellationToken; Started.TrySetResult(); return Result.Task;
        }
    }

    private static bool SkipStartingInventory() => false;
    private static void Check(bool value) { if (!value) throw new Exception("Game contract assertion failed."); }
}
