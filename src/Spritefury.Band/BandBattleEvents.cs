using System.Text.Json.Nodes;
using Spritefury.Arena.Game.Battle;
using Spritefury.Arena.Game.Packs;

namespace Spritefury.Band;

/// <summary>
/// Reduces a turn playback to the few things the band can draw: <c>t</c> text, <c>s</c> combatant on the field, <c>h</c> health
/// and <c>c</c> pack choreography. The second field of <c>s</c> and <c>h</c> is the side: 0 for the player and 1 for the rival.
/// </summary>
public static class BandBattleEvents
{
    public static JsonArray Combatant(BattleCombatantScreenState x) => new(
        x.ArchetypeId,
        x.DisplayName,
        x.Level ?? 0,
        x.CurrentHealth,
        x.MaxHealth,
        string.Join(" ", x.Tokens.Select(t => t.DisplayName).Concat(x.StatStages.Where(s => s.Stage != 0).Select(s => s.DisplayText))));

    public static JsonArray From(BattleScreenState before, BattleTurnPlayback playback)
    {
        var events = new JsonArray();
        var shown = before;
        foreach (var state in playback.PlaybackFrames)
        {
            Append(events, shown, state);
            shown = state.State;
        }

        AppendChanges(events, shown, playback.ScreenState);
        return events;
    }

    private static void Append(JsonArray events, BattleScreenState shown, BattlePresentationFrame frame)
    {
        // The first frame repeats the last line of the previous turn.
        if (frame.State.CurrentNarration is { Text.Length: > 0 } line && !ReferenceEquals(line, shown.CurrentNarration) && line != shown.CurrentNarration)
        {
            events.Add(new JsonArray("t", line.Text));
        }

        AppendChanges(events, shown, frame.State);
        if (frame.VisualCue is { } cue)
        {
            var user = SideOf(frame.State, cue.SubjectId) ?? 0;
            var (ticks, strokes) = BandChoreography.Compile(cue, user, SideOf(frame.State, cue.TargetId) ?? 1 - user);
            if (strokes.Length > 0)
            {
                events.Add(new JsonArray("c", ticks, strokes));
            }
        }
    }

    /// <summary>Lasting statuses as choreographies to repeat while the player decides.</summary>
    public static JsonArray Statuses(LoadedPackSession session, BattleScreenState state) => new(
        BattleVisualAttachmentProjector.Project(session, state)
            .Where(x => x.Loop)
            .Select(x => BandChoreography.Compile(x, Same(x.OwnerId, state.EnemySide.SideId) ? 1 : SideOf(state, x.OwnerId) ?? 0))
            .Where(x => x.Strokes.Length > 0)
            .Take(2)
            .Select(x => (JsonNode)new JsonArray(x.Ticks, x.Strokes))
            .ToArray());

    private static void AppendChanges(JsonArray events, BattleScreenState shown, BattleScreenState state)
    {
        AppendSide(events, 0, shown.Player, state.Player);
        AppendSide(events, 1, shown.Enemy, state.Enemy);
    }

    private static void AppendSide(JsonArray events, int side, BattleCombatantScreenState shown, BattleCombatantScreenState current)
    {
        if (!string.Equals(shown.BattleId, current.BattleId, StringComparison.OrdinalIgnoreCase))
        {
            events.Add(new JsonArray("s", side, Combatant(current)));
            return;
        }

        if (shown.CurrentHealth == current.CurrentHealth)
        {
            return;
        }

        events.Add(new JsonArray("h", side, current.CurrentHealth));
    }

    private static int? SideOf(BattleScreenState state, string? combatantId) =>
        state.PlayerSide.Team.Any(x => Same(x.BattleId, combatantId)) ? 0
        : state.EnemySide.Team.Any(x => Same(x.BattleId, combatantId)) ? 1
        : null;

    private static bool Same(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
