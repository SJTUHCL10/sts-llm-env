using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Forge.Core;

public static class ObservationProjector
{
    private static JsonObject Pick(JsonObject value, params string[] keys)
    {
        var result = new JsonObject();
        foreach (string key in keys) if (value[key] is { } item) result[key] = item.DeepClone();
        return result;
    }
    private static string Clean(string text)
    {
        text = Regex.Replace(text, @"\[img\][^\[]*star_icon[^\[]*\[/img\]", "★");
        text = Regex.Replace(text, @"\[img\][^\[]*energy_icon[^\[]*\[/img\]", "⚡");
        return Regex.Replace(Regex.Replace(text, @"\[img\].*?\[/img\]", ""), @"\[/?[a-zA-Z_]+\]", "").Replace("\\n", "\n");
    }
    private static JsonObject Card(JsonObject card)
    {
        var result = Pick(card, "upgraded", "enchantment", "affliction");
        if (card["tags"] is JsonArray { Count: > 0 } tags) result["tags"] = tags.DeepClone();
        if (result["enchantment"] is JsonObject enchantment && enchantment.Remove("description", out var enchantmentText)
            && enchantmentText is JsonValue text && text.TryGetValue<string>(out var descriptionText))
            enchantment["text"] = Clean(descriptionText);
        if ((card["name"] ?? card["title"] ?? card["id"]) is { } name) result["name"] = name.DeepClone();
        foreach (string key in new[] { "type", "rarity" })
            if (card[key] is { } value) result[key] = value.ToString().ToLowerInvariant();
        var cost = card["cost"] is JsonObject structured ? structured.DeepClone().AsObject() : new JsonObject();
        void Resource(string source, string target, string xSource, string xTarget)
        {
            if (card[xSource]?.ToString() == "true") { cost[xTarget] = true; cost.Remove(target); }
            else if (card[source] is JsonValue value && value.TryGetValue<int>(out int number) && number >= 0) cost[target] = number;
        }
        Resource("cost", "energy", "x_cost", "energy_x");
        Resource("star_cost", "stars", "star_x_cost", "stars_x");
        if (cost.Count > 0) result["cost"] = cost;
        if (card["description"] is { } description) result["text"] = Clean(description.ToString());
        else if (card["generated_definition"] is { } definition)
        {
            var parsed = Wire.Decode<CardDefinition>(definition.ToJsonString());
            result["text"] = GeneratedText(parsed, card["upgraded"]?.ToString() == "true");
        }
        return result;
    }
    private static string GeneratedText(CardDefinition card, bool upgraded = false) => Clean(string.Join("\n",
        new[] { CardText.Render(card, true, upgraded: upgraded) }
            .Concat(card.Form(upgraded).Tags.Select(keyword => CardText.Name(keyword.ToString().ToLowerInvariant(), true) + "。"))));
    private static JsonObject Creature(JsonObject value)
    {
        var result = Pick(value, "id", "hp", "max_hp", "block");
        if (value["powers"] is JsonArray powers && powers.Count > 0)
            result["powers"] = new JsonArray(powers.OfType<JsonObject>().Select(p => (JsonNode)Pick(p, "id", "amount")).ToArray());
        return result;
    }
    // A design view, not a combat/session serialization. Unknown fields are omitted, never replaced with zero.
    public static JsonElement Project(GenerationContext context, int historyLimit = 100, CharacterMechanics? resolved = null)
    {
        var run = JsonNode.Parse(context.Run.GetRawText()) as JsonObject ?? new();
        var state = JsonNode.Parse(context.State.GetRawText()) as JsonObject ?? new();
        var result = Pick(run, "character", "ascension", "act", "floor", "gold", "hp", "max_hp");
        var mechanics = resolved ?? CharacterMechanics.FromRun(context.Run);
        int? ascension = run["ascension"] is JsonValue ascensionValue && ascensionValue.TryGetValue<int>(out int level) && level >= 0
            ? level : null;
        if (run["planning"] is JsonObject planning)
        {
            var future = Pick(planning, "act_id", "act_title", "elite_act_id", "elite_act_title");
            foreach (string key in new[] { "bosses", "elite_pool" })
                if (planning[key] is JsonArray encounters)
                    future[key] = new JsonArray(encounters.OfType<JsonObject>().Select(encounter =>
                    {
                        var item = Pick(encounter, "id", "title");
                        if (item["title"] is { } title) item["title"] = Clean(title.ToString());
                        if (item["id"] is JsonValue encounterId && encounterId.TryGetValue<string>(out var encounterKey)
                            && GameKnowledge.InitialLineup(encounterKey) is { } lineup)
                            item["initial_lineup"] = new JsonArray(lineup.Select(member => (JsonNode)new JsonObject
                            { ["id"] = member.Id, ["count"] = member.Count, ["role"] = member.Role }).ToArray());
                        if (encounter["monsters"] is JsonArray monsters)
                            item["monsters"] = new JsonArray(monsters.OfType<JsonObject>().Select(monster =>
                            {
                                var entry = Pick(monster, "id", "title", "initial_hp");
                                if (entry["title"] is { } name) entry["title"] = Clean(name.ToString());
                                if (entry["id"] is JsonValue id && id.TryGetValue<string>(out var nativeId)
                                    && GameKnowledge.MonsterMechanics(nativeId, ascension) is { } notes) entry["mechanics"] = notes;
                                return (JsonNode)entry;
                            }).ToArray());
                        return (JsonNode)item;
                    }).ToArray());
            result["planning"] = future;
        }
        if (run["deck"] is JsonArray deck)
            result["deck"] = new JsonArray(deck.Select(node => node is JsonObject card ? Card(card) : new JsonObject { ["name"] = node?.DeepClone() })
                .Select((card, i) => (card, count: deck[i] is JsonObject original ? original["count"]?.GetValue<int>() ?? 1 : 1))
                .GroupBy(item => item.card.ToJsonString()).OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => { var card = group.First().card; card["count"] = group.Sum(item => item.count); return (JsonNode)card; }).ToArray());
        if (run["relics"] is JsonArray relics && relics.Count > 0)
            result["relics"] = new JsonArray(relics.OfType<JsonObject>().Select(relic =>
            {
                var item = Pick(relic, "title");
                if (relic["description"] is { } description) item["text"] = Clean(description.ToString());
                if (relic["state"] is JsonObject counters)
                {
                    var meaningful = Pick(counters, "Amount", "TimesUsed", "Charges", "Counter", "Stacks");
                    if (meaningful.Count > 0) item["counters"] = meaningful;
                }
                return (JsonNode)item;
            }).ToArray());
        if (historyLimit > 0 && context.GenerationHistory.Length > 0)
            result["history"] = new JsonArray(context.GenerationHistory.TakeLast(historyLimit).Select(entry =>
            {
                var history = JsonNode.Parse(entry.GetRawText()) as JsonObject ?? new();
                var item = Pick(history, "name", "status", "type", "rarity", "cost", "text");
                if (history["card"] is JsonObject definition && definition["forms"] is JsonArray)
                {
                    var card = Wire.Decode<CardDefinition>(definition.ToJsonString());
                    item["name"] = card.Name; item["cost"] = JsonSerializer.SerializeToNode(card.Forms[0].Cost, Wire.Json);
                    item["type"] = JsonSerializer.SerializeToNode(card.Type, Wire.Json);
                    item["rarity"] = JsonSerializer.SerializeToNode(card.Rarity, Wire.Json);
                    item["text"] = GeneratedText(card);
                    string[] tags = card.EffectiveTags.ToArray();
                    if (tags.Length > 0) item["tags"] = JsonSerializer.SerializeToNode(tags, Wire.Json);
                }
                return (JsonNode)item;
            }).ToArray());
        var combat = Pick(state, "round", "encounter");
        // Older/offline captures may only have the resolved room type.
        if (!combat.ContainsKey("encounter") && run["room_type"] is { } roomType)
            combat["encounter"] = new JsonObject { ["type"] = roomType.ToString().ToLowerInvariant() };
        if (combat["encounter"]?["type"]?.ToString() == "boss" && result["planning"] is JsonObject futurePlanning)
            futurePlanning["bosses"] = new JsonArray();
        if (state["player"] is JsonObject player)
        {
            var creature = Creature(player);
            creature.Remove("id");
            foreach (string key in new[] { "hp", "max_hp" })
                if (creature.Remove(key, out var field) && !result.ContainsKey(key)) result[key] = field;
            combat["player"] = creature;
        }
        else foreach (string key in new[] { "hp", "max_hp" })
            if (!result.ContainsKey(key) && state[key] is { } field) result[key] = field.DeepClone();
        if (state["player_combat"] is JsonObject pcs)
        {
            foreach (string key in new[] { "energy", "max_energy", "stars", "orb_capacity", "melodies", "arrow_capacity", "arrows_available" })
                if (mechanics.AllowsStat(key == "melodies" ? "melody_count" : key)
                    && pcs[key] is { } field) combat[key] = field.DeepClone();
            if (mechanics.Orbs && pcs["orbs"] is JsonArray orbs && orbs.Count > 0) combat["orbs"] = new JsonArray(orbs.OfType<JsonObject>().Select(o => (JsonNode)Pick(o, "id")).ToArray());
        }
        if (state["allies"] is JsonArray allies && allies.Count > 0) combat["allies"] = new JsonArray(allies.OfType<JsonObject>().Select(c => (JsonNode)Creature(c)).ToArray());
        if (state["enemies"] is JsonArray enemies)
            combat["enemies"] = new JsonArray(enemies.OfType<JsonObject>().Select(e =>
            {
                var creature = Creature(e["creature"] as JsonObject ?? e);
                if (e["intents"] is { } intents) creature["intents"] = intents.DeepClone();
                if (mechanics.Archery && e["impaled_arrows"] is { } arrows) creature["impaled_arrows"] = arrows.DeepClone();
                return (JsonNode)creature;
            }).ToArray());
        if (context.CombatSummary is { ValueKind: JsonValueKind.Object } summary)
        {
            var stats = JsonNode.Parse(summary.GetRawText())!.AsObject();
            var totals = Pick(stats, "complete", "won", "cards_played", "damage_dealt", "damage_taken", "damage_blocked", "block_gained", "energy_spent", "event_counts");
            if (mechanics.Stars)
                foreach (string key in new[] { "stars_gained", "stars_spent" })
                    if (stats[key] is { } amount) totals[key] = amount.DeepClone();
            combat["summary"] = totals;
            if (stats["cards_played"] is JsonArray plays)
                totals["cards_played"] = new JsonArray(plays.OfType<JsonObject>().Select(play =>
                {
                    var card = Card(play);
                    foreach (string key in new[] { "origin", "count" }) if (play[key] is { } field) card[key] = field.DeepClone();
                    return (JsonNode)card;
                }).ToArray());
        }
        else if (context.RecentEvents.Length > 0)
        {
            // Offline/older observations without summaries still provide a bounded, typed event tally.
            var counts = context.RecentEvents.Select(e => e.TryGetProperty("detail", out var d) ? d : e)
                .Where(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("type", out _))
                .GroupBy(e => e.GetProperty("type").GetString()!).ToDictionary(g => g.Key, g => g.Count());
            combat["observed_events"] = JsonSerializer.SerializeToNode(counts);
        }
        result["combat"] = combat;
        return JsonSerializer.SerializeToElement(result, Wire.Json);
    }
    public static JsonElement CompactEvent(JsonElement entry)
    {
        JsonNode? Compact(JsonNode? node)
        {
            if (node is JsonArray array) return new JsonArray(array.Select(Compact).ToArray());
            if (node is not JsonObject obj) return node?.DeepClone();
            if (obj.ContainsKey("hp") && obj.ContainsKey("side")) return Pick(obj, "id", "hp", "block", "alive");
            if (obj.ContainsKey("rarity") && obj.ContainsKey("cost")) return Pick(obj, "id", "title", "type", "origin", "tags");
            var result = new JsonObject();
            foreach (var p in obj) if (p.Key is not ("state" or "powers" or "description" or "generated_definition" or "FollowUpState" or "FollowUpStateId")) result[p.Key] = Compact(p.Value);
            return result;
        }
        return JsonSerializer.SerializeToElement(Compact(JsonNode.Parse(entry.GetRawText())), Wire.Json);
    }
}

public sealed class CombatSummary
{
    private readonly Dictionary<string, int> _events = new();
    private readonly Dictionary<string, (string Title, string Type, string Origin, int Count, string[]? Tags)> _plays = new();
    private long _damageDealt, _damageTaken, _blocked, _blockGained, _starsGained, _starsSpent, _energySpent;
    public void Add(JsonElement observation, string character)
    {
        var detail = observation.GetProperty("detail");
        string kind = detail.GetProperty("type").GetString()!;
        _events[kind] = _events.GetValueOrDefault(kind) + 1;
        var fields = detail.GetProperty("fields");
        bool owner = fields.TryGetProperty("Actor", out var actor) && actor.TryGetProperty("id", out var id) && id.GetString() == character;
        if (kind == "CardPlayFinishedEntry" && owner && fields.TryGetProperty("CardPlay", out var play))
        {
            var card = play.GetProperty("card"); string cardId = card.GetProperty("id").GetString()!;
            string title = card.GetProperty("title").GetString() ?? cardId;
            string[]? tags = card.TryGetProperty("tags", out var tagList) && tagList.ValueKind == JsonValueKind.Array && tagList.GetArrayLength() > 0
                ? tagList.EnumerateArray().Select(tag => tag.GetString()!).ToArray() : null;
            string key = cardId + "|" + title + "|" + (tags is null ? "" : string.Join(",", tags));
            var old = _plays.GetValueOrDefault(key);
            _plays[key] = (title, card.TryGetProperty("type", out var type) ? type.GetString() ?? "" : "",
                card.TryGetProperty("origin", out var origin) ? origin.GetString() ?? "native"
                    : cardId == "NEOW_GENERATED_CARD" ? "generated" : "native", old.Count + 1, tags);
            if (play.TryGetProperty("resources", out var resources))
            { _starsSpent += Number(resources, "StarsSpent"); _energySpent += Number(resources, "EnergySpent"); }
        }
        if (kind == "CreatureAttackedEntry" && fields.TryGetProperty("DamageResults", out var damages))
            foreach (var damage in damages.EnumerateArray())
            {
                var receiver = damage.GetProperty("Receiver");
                if (receiver.GetProperty("id").GetString() == character)
                { _damageTaken += Number(damage, "UnblockedDamage"); _blocked += Number(damage, "BlockedDamage"); }
                else if (owner) _damageDealt += Number(damage, "UnblockedDamage");
            }
        if (owner && kind == "BlockGainedEntry") _blockGained += Number(fields, "Amount");
        if (owner && kind == "StarsModifiedEntry") _starsGained += Math.Max(0, Number(fields, "Amount"));
    }
    private static long Number(JsonElement obj, string key) => obj.TryGetProperty(key, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out decimal number) ? (long)number : 0;
    public JsonElement Snapshot(bool complete = false, bool? won = null) => JsonSerializer.SerializeToElement(new
    {
        complete, won, event_counts = _events, cards_played = _plays.Select(p => new
        { name = p.Value.Title, type = p.Value.Type.ToLowerInvariant(), origin = p.Value.Origin, count = p.Value.Count, tags = p.Value.Tags }).ToArray(),
        damage_dealt = _damageDealt, damage_taken = _damageTaken, damage_blocked = _blocked, block_gained = _blockGained,
        stars_gained = _starsGained, stars_spent = _starsSpent, energy_spent = _energySpent
    }, Wire.Json);
}
