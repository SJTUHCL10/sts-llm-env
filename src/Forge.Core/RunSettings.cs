namespace Forge.Core;

public enum MechanicsMode { Auto, CustomExpand, CustomOnly }

public sealed record MechanicsConfig
{
    public MechanicsMode Mode { get; init; }
    public Mechanic[] Enabled { get; init; } = [];

    public void Validate()
    {
        if (!Enum.IsDefined(Mode) || Enabled is null || Enabled.Length != Enabled.Distinct().Count()
            || Enabled.Any(m => !Enum.IsDefined(m) || !int.IsPow2((int)m)))
            throw new FormatException("Invalid mechanics mode or group list.");
    }

    public Mechanic Selected() => Enabled.Aggregate(Mechanic.None, (mask, group) => mask | group);
}

// A run owns its rules, including the chosen style text. Never serialize provider settings here.
public sealed record RunSettings(MechanicsConfig Mechanics, int GeneratedCardsPerReward, GenerationTiming GenerationTiming,
    int CandidatePoolCapacity, string ActiveStyle, StyleConfig Style)
{
    public static RunSettings Capture(ForgeConfig config) => new(config.Mechanics with { Enabled = [..config.Mechanics.Enabled] },
        config.GeneratedCardsPerReward, config.GenerationTiming, config.CandidatePoolCapacity,
        config.ActiveStyle, config.Styles[config.ActiveStyle]);

    public ForgeConfig Apply(ForgeConfig live)
    {
        if (string.IsNullOrWhiteSpace(ActiveStyle)) throw new FormatException("Missing run style.");
        var effective = live with
        {
            Mechanics = Mechanics, GeneratedCardsPerReward = GeneratedCardsPerReward,
            GenerationTiming = GenerationTiming, CandidatePoolCapacity = CandidatePoolCapacity,
            ActiveStyle = ActiveStyle, Styles = new() { [ActiveStyle] = Style }
        };
        effective.Validate();
        return effective;
    }
}
