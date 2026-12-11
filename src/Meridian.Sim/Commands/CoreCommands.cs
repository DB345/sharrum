namespace Meridian.Sim.Commands;

/// <summary>
/// Sets a named world variable. A generic, harmless command used by tests, replays and debug tools
/// to exercise the command pipeline before real gameplay commands exist.
/// </summary>
[CommandType("core.set_variable")]
public sealed class SetVariableCommand : ICommand
{
    public string Name { get; set; } = "";
    public double Value { get; set; }

    public string? Validate(GameState state)
    {
        if (string.IsNullOrWhiteSpace(Name)) return "Variable name is required.";
        if (double.IsNaN(Value) || double.IsInfinity(Value)) return "Value must be a finite number.";
        return null;
    }

    public void Apply(GameState state) => state.Variables[Name] = Value;
}

/// <summary>Adds to a named world variable (starting from 0).</summary>
[CommandType("core.add_variable")]
public sealed class AddVariableCommand : ICommand
{
    public string Name { get; set; } = "";
    public double Delta { get; set; }

    public string? Validate(GameState state)
    {
        if (string.IsNullOrWhiteSpace(Name)) return "Variable name is required.";
        if (double.IsNaN(Delta) || double.IsInfinity(Delta)) return "Delta must be a finite number.";
        return null;
    }

    public void Apply(GameState state)
    {
        state.Variables.TryGetValue(Name, out var v);
        state.Variables[Name] = v + Delta;
    }
}
