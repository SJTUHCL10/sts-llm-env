using System.Text.Json;

namespace Forge.Core;

// Native v0.115.0 IDs. Keep the mapping independent of language and of the card's pool.
// An ID can occur in several groups. Include tagged cards here for older snapshots without tags.
internal static class NativeCardMechanics
{
    internal static readonly IReadOnlyDictionary<string, Mechanic> ById = Build();

    private static Dictionary<string, Mechanic> Build()
    {
        var result = new Dictionary<string, Mechanic>(StringComparer.Ordinal);
        void Add(Mechanic group, params string[] ids)
        {
            foreach (string id in ids) result[id] = result.GetValueOrDefault(id) | group;
        }

        Add(Mechanic.Poison,
            "ACCELERANT", "BOUNCING_FLASK", "BUBBLE_BUBBLE", "CONCOCT", "CORROSIVE_WAVE", "DEADLY_POISON",
            "ENVENOM", "HAZE", "MIRAGE", "NOXIOUS_FUMES", "OUTBREAK", "POISONED_STAB", "SNAKEBITE");
        Add(Mechanic.Shiv,
            "ACCURACY", "BLADE_DANCE", "BLADE_OF_INK", "BLADE_SYMPHONY", "CLOAK_AND_DAGGER", "FAN_OF_KNIVES",
            "HIDDEN_DAGGERS", "INFINITE_BLADES", "KNIFE_TRAP", "LEADING_STRIKE", "PHANTOM_BLADES", "SHIV",
            "STORM_OF_STEEL", "THE_MOON", "UP_MY_SLEEVE");
        Add(Mechanic.Sly,
            "ABRASIVE", "FLICK_FLACK", "HAND_TRICK", "MASTER_PLANNER", "MEMENTO_MORI", "REFLEX", "RICOCHET",
            "SNEAKY", "STORM_OF_STEEL", "TACTICIAN", "UNTOUCHABLE");
        Add(Mechanic.Stars,
            "ALIGNMENT", "ASTRAL_PULSE", "BIG_BANG", "BLACK_HOLE", "CHILD_OF_THE_STARS", "CLOAK_OF_STARS",
            "COMET", "CONSTELLATION", "CONVERGENCE", "CRESCENT_SPEAR", "DECISIONS_DECISIONS", "DEVASTATE",
            "DYING_STAR", "FALLING_STAR", "GAMMA_BLAST", "GATHER_LIGHT", "GENESIS", "GLOW", "GUIDING_STAR",
            "HIDDEN_CACHE", "KNOCKOUT_BLOW", "METEOR_SHOWER", "NEUTRON_AEGIS", "PARTICLE_WALL", "QUASAR",
            "RADIATE", "REFLECT", "RESONANCE", "ROYAL_GAMBLE", "SEVEN_STARS", "SHINING_STRIKE", "SOLAR_STRIKE",
            "STARDUST", "THE_SEALED_THRONE", "THE_SMITH", "VENERATE");
        Add(Mechanic.Forge,
            "BEAT_INTO_SHAPE", "BIG_BANG", "BULWARK", "CONQUEROR", "FURNACE", "HAMMER_TIME", "PARRY",
            "REFINE_BLADE", "SEEKING_EDGE", "SOVEREIGN_BLADE", "SPOILS_OF_BATTLE", "SUMMON_FORTH", "SWORD_SAGE",
            "THE_SMITH", "WROUGHT_IN_WAR");
        Add(Mechanic.Generation,
            "ARSENAL", "BEGONE", "BUNDLE_OF_JOY", "CHARGE", "COLLISION_COURSE", "CRASH_LANDING", "DEBRIS",
            "GUARDS", "HEIRLOOM_HAMMER", "JACK_OF_ALL_TRADES", "LARGESSE", "MANIFEST_AUTHORITY",
            "MINION_DIVE_BOMB", "MINION_SACRIFICE", "MINION_STRIKE", "PILLAR_OF_CREATION", "QUASAR",
            "SPECTRUM_SHIFT", "SUPERMASSIVE", "THE_HIEROPHANT");
        Add(Mechanic.Osty,
            "AFTERLIFE", "BODYGUARD", "BONE_SHARDS", "CALCIFY", "CLEANSE", "DEVOUR_LIFE", "DIRGE", "FETCH",
            "FLATTEN", "HIGH_FIVE", "INVOKE", "LEGION_OF_BONE", "NECRO_MASTERY", "POKE", "PROTECTOR",
            "PULL_AGGRO", "RATTLE", "REANIMATE", "RIGHT_HAND_HAND", "SACRIFICE", "SIC_EM", "SNAP", "SPUR",
            "SQUEEZE", "SWEEPING_GAZE", "UNLEASH");
        Add(Mechanic.Soul,
            "CAPTURE_SPIRIT", "DEVOUR_LIFE", "DIRGE", "GLIMPSE_BEYOND", "GRAVE_WARDEN", "HAUNT", "REAVE",
            "SEANCE", "SEVERANCE", "SOUL", "SOULBOUND", "SOUL_STORM");
        Add(Mechanic.Doom,
            "BLIGHT_STRIKE", "COUNTDOWN", "DEATH", "DEATHBRINGER", "DEATHS_DOOR", "END_OF_DAYS", "NEGATIVE_PULSE",
            "NEUROSURGE", "NO_ESCAPE", "OBLIVION", "REAPER_FORM", "SCOURGE", "SHROUD", "TIMES_UP", "UNDERWORLD");
        Add(Mechanic.Orbs,
            "BALL_LIGHTNING", "BARRAGE", "BIASED_COGNITION", "BULK_UP", "CAPACITOR", "CHAOS", "CHILL",
            "COLD_SNAP", "COMPILE_DRIVER", "CONSUMING_SHADOW", "COOLANT", "COOLHEADED", "DARKNESS", "DEFRAGMENT",
            "DUALCAST", "FOCUSED_STRIKE", "FUSION", "GLACIER", "GLASSWORK", "HAILSTORM", "HIBERNATE", "HOTFIX",
            "HYPERBEAM", "ICE_LANCE", "IGNITION", "LIGHTNING_ROD", "LOOP", "METEOR_STRIKE", "MODDED",
            "MULTI_CAST", "NULL", "QUADCAST", "RAINBOW", "REFRACT", "SHADOW_SHIELD", "SHATTER", "SPINNER",
            "STORM", "SYNCHRONIZE", "TEMPEST", "TESLA_COIL", "THE_MAGICIAN", "THUNDER", "TRASH_TO_TREASURE",
            "VOLTAIC", "ZAP");
        Add(Mechanic.Status,
            "BOOST_AWAY", "COMPACT", "FIGHT_THROUGH", "FLAK_CANNON", "FUEL", "GUNK_UP", "ITERATION",
            "MIGHTY_SHIELD", "MIGHTY_WEAPON", "OVERCLOCK", "ROCKET_PUNCH", "SMOKESTACK", "TRASH_TO_TREASURE",
            "TURBO");
        Add(Mechanic.Melodies,
            "CHO_BARBS", "CHO_CHORUS", "CHO_FIRM", "CHO_KI", "CHO_LIMBS", "CHO_READY", "CODA", "HARMONIC_SHIELD",
            "KI_CHANT", "KI_HOP", "KI_REST", "KI_VERSE", "KI_WHIP", "LOST_LUTE", "LULLABY", "MELODIC_SHOT",
            "MOTIF", "RHYTHM_STRIKE", "SONG_PATH", "STEADY_CADENCE", "TUNE", "VIOLENT_CHORD", "WAH_BLAST",
            "WAH_CHO", "WAH_CHO_KI", "WAH_HAMMER", "WAH_KI", "WAH_SWEEP", "WAH_SYMPHONY", "WAH_TOUCH");
        Add(Mechanic.Emotions,
            "ALL_IS_WELL", "ANGUISH", "BRIGHTEN_UP", "ECSTASY", "ENNUI", "GROWTH", "JEST", "JOY", "MOURNING_BLOW",
            "OPTIMISM", "PUNCH_OF_JOY", "RUMMAGE", "SADNESS", "SELF_DEPRECATE", "SORROWFUL_STRIKE", "VITRIOL");
        Add(Mechanic.Stretch,
            "BLOSSOM_SHOT", "BOUNCE", "CHO_KI", "DEEP_STRETCH", "ENRAPTURE", "HIDDEN_ROOTS", "YOGA");
        Add(Mechanic.Tarot, "MYTHIC_FORM");
        Add(Mechanic.Archery,
            "ARCHERY", "ARROW_STAB", "BLOSSOM_SHOT", "BLOT_OUT_THE_SKY", "BOW_SMACK", "BRACE", "CHO_FIRM",
            "CHO_READY", "COVERING_FIRE", "DISLIKE_YOU", "DIVINE_SHOT", "EPIC_RETRIEVAL", "EXPLOSIVE_ARROWS",
            "FLORESCENCE", "FOOLISH_SHOT", "HEAVY_SHOT", "HOBBLING_SHOT", "HONING", "KI_HOP", "LOCKED_IN",
            "MELODIC_SHOT", "NAIL", "NOCK", "QUICK_SHOT", "QUIETUS", "QUIVER", "RAIN_SHOT", "RECALL",
            "REPEAT_SHOT", "SERRATED_ARROWS", "SHOW_OFF", "SKY_SHOT", "THE_SHOT", "TRICK_SHOT", "TUNE",
            "TWIN_SHOT", "UPROOT", "WAH_HAMMER", "WHISTLING_ARROWS", "WREST", "YAH");
        return result;
    }

    internal static Mechanic For(JsonElement card, string? id)
    {
        var groups = id is null ? Mechanic.None : ById.GetValueOrDefault(id);
        if ((card.TryGetProperty("star_cost", out var cost) && cost.ValueKind == JsonValueKind.Number
            && cost.TryGetInt32(out int stars) && stars >= 0)
            || (card.TryGetProperty("star_x_cost", out var x) && x.ValueKind == JsonValueKind.True))
            groups |= Mechanic.Stars;
        if (card.TryGetProperty("keywords", out var keywords) && keywords.ValueKind == JsonValueKind.Array
            && keywords.EnumerateArray().Any(k => k.ValueKind == JsonValueKind.String && k.GetString() is "Sly" or "sly"))
            groups |= Mechanic.Sly;
        if (card.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
            foreach (var tag in tags.EnumerateArray())
                if (tag.ValueKind == JsonValueKind.String)
                    groups |= tag.GetString() switch
                    {
                        "shiv" or "Shiv" => Mechanic.Shiv,
                        "minion" or "Minion" => Mechanic.Generation,
                        "osty_attack" or "OstyAttack" => Mechanic.Osty,
                        "wah" or "cho" or "ki" or "Wah" or "Cho" or "Ki" => Mechanic.Melodies,
                        "tarot" => Mechanic.Tarot,
                        "shoot" or "Shoot" => Mechanic.Archery,
                        _ => Mechanic.None
                    };
        return groups;
    }
}
