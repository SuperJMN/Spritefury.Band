using System.Text.Json.Nodes;
using Spritefury.Arena.Game.Battle;

namespace Spritefury.Band;

public enum BandRowStyle
{
    Normal,
    Primary,
    Disabled,
    Selected,
    Info,
}

/// <summary>One line of a screen. The band only knows its position; what it does stays on the phone.</summary>
public sealed record BandRow(string Label, string Detail = "", string Icon = "", BandRowStyle Style = BandRowStyle.Normal, Action? Choose = null)
{
    public static BandRow Info(string label, string detail = "", string icon = "") => new(label, detail, icon, BandRowStyle.Info);

    public static BandRow Disabled(string label, string detail = "", string icon = "") => new(label, detail, icon, BandRowStyle.Disabled);
}

/// <summary>What the band shows now. <see cref="Actions"/> are chosen by position and <see cref="Back"/> by the back gesture.</summary>
public abstract record BandScreen(Action? Back)
{
    public abstract IReadOnlyList<Action?> Actions { get; }

    public abstract JsonObject ToJson();

    /// <summary>Drawings this screen does not show yet but will probably need, the most urgent first.</summary>
    public virtual IEnumerable<string> Ahead() => [];
}

public sealed record BandMenu(string Title, string Subtitle, IReadOnlyList<BandRow> Rows, Action? Back, IReadOnlyList<string> Coming) : BandScreen(Back)
{
    public override IEnumerable<string> Ahead() => Coming;

    public override IReadOnlyList<Action?> Actions => Rows.Select(x => x.Choose).ToArray();

    public override JsonObject ToJson() => new()
    {
        ["v"] = "m",
        ["t"] = Title,
        ["s"] = Subtitle,
        ["b"] = Back is null ? 0 : 1,
        ["l"] = new JsonArray(Rows.Select(x => (JsonNode)new JsonArray(x.Label, x.Detail, x.Icon, (int)x.Style)).ToArray()),
    };
}

/// <summary>Names to look for by typing. The band filters them by itself, so that each letter answers at once.</summary>
public sealed record BandSearch(string Title, IReadOnlyList<BandRow> Rows, Action? Back) : BandScreen(Back)
{
    public override IReadOnlyList<Action?> Actions => Rows.Select(x => x.Choose).ToArray();

    public override JsonObject ToJson() => new()
    {
        ["v"] = "k",
        ["t"] = Title,
        ["b"] = Back is null ? 0 : 1,
        ["l"] = new JsonArray(Rows.Select(x => (JsonNode)new JsonArray(x.Label, x.Icon)).ToArray()),
    };
}

/// <summary>A technique or button of the battle screen. A null <see cref="Color"/> makes it a plain button.</summary>
public sealed record BandBattleAction(string Label, string? Color, string Detail, Action? Choose);

public sealed record BandBattle(
    BattleCombatantScreenState Player,
    BattleCombatantScreenState Enemy,
    JsonArray Events,
    JsonArray Statuses,
    string Prompt,
    IReadOnlyList<BandBattleAction> Buttons,
    string Background,
    Func<IEnumerable<string>> Coming,
    Action? Back) : BandScreen(Back)
{
    public override IEnumerable<string> Ahead() => Coming();

    public override IReadOnlyList<Action?> Actions => Buttons.Select(x => x.Choose).ToArray();

    public override JsonObject ToJson() => new()
    {
        ["v"] = "b",
        ["p"] = BandBattleEvents.Combatant(Player),
        ["f"] = BandBattleEvents.Combatant(Enemy),
        ["e"] = Events.DeepClone(),
        ["w"] = Statuses.DeepClone(),
        ["t"] = Prompt,
        ["g"] = Background,
        ["b"] = 1,
        ["l"] = new JsonArray(Buttons.Select(x => (JsonNode)new JsonArray(x.Label, x.Color ?? "", x.Detail, x.Choose is null ? 0 : 1)).ToArray()),
    };
}
