using System.Text.Json.Nodes;
using Spritefury.Arena.Game.Battle;

namespace Spritefury.Band;

public sealed partial class BandGame
{
    /// <param name="Finished">Continues after the battle ends, with its outcome.</param>
    /// <param name="Abandoned">Continues when the player leaves halfway.</param>
    private sealed record BattleStart(
        BattleSession Battle,
        string Title,
        string LeaveWarning,
        string Background,
        Action<BattleOutcomeKind> Finished,
        Action Abandoned)
    {
        public List<string> History { get; } = [];
    }

    private void StartBattle(BattleStart start)
    {
        var battle = start.Battle;
        // The opening is already applied, so it plays from the state its first frame shows.
        var events = battle.OpeningPlayback is { PlaybackFrames: [var first, ..] } opening
            ? BandBattleEvents.From(first.State, opening)
            : [];
        ShowBattle(start, events);
    }

    private void ShowBattle(BattleStart start, JsonArray events)
    {
        start.History.AddRange(events.OfType<JsonArray>().Where(x => (string?)x[0] == "t").Select(x => (string)x[1]!));
        var state = start.Battle.ScreenState;
        var buttons = new List<BandBattleAction>();
        string prompt;
        if (state.Outcome.Kind != BattleOutcomeKind.InProgress)
        {
            prompt = state.Outcome.Kind switch
            {
                BattleOutcomeKind.PlayerWon => "¡Has ganado!",
                BattleOutcomeKind.EnemyWon => "Has perdido…",
                _ => "Empate",
            };
            buttons.Add(new BandBattleAction("Continuar", null, "", () => start.Finished(state.Outcome.Kind)));
        }
        else if (state.IsChoosingReplacement)
        {
            prompt = "Elige un relevo";
            buttons.Add(new BandBattleAction("Elegir relevo", null, "", () => ShowSwitch(start)));
        }
        else
        {
            prompt = $"¿Qué hará {state.Player.DisplayName}?";
            buttons.AddRange(state.Actions.Where(x => x.Kind == BattleActionKind.Technique).Select(x => new BandBattleAction(
                x.DisplayName,
                x.VisualStyle?.AccentColor ?? "#4D5468",
                x.Resource is { } resource ? $"{resource.RemainingUses}/{resource.MaximumUses}" : "",
                x.IsEnabled ? () => Play(start, BattleCommand.UseTechnique(x.TechniqueId!)) : null)));
            buttons.Add(new BandBattleAction("Equipo", null, "", () => ShowSwitch(start)));
            buttons.Add(new BandBattleAction("Más", null, "", () => ShowBattleMenu(start)));
        }

        Show(new BandBattle(state.Player, state.Enemy, events, BandBattleEvents.Statuses(session, state), prompt, buttons, start.Background, () => Ahead(state), () => ShowBattleMenu(start)));
    }

    /// <summary>First what this turn may launch, then who may come in.</summary>
    private IEnumerable<string> Ahead(BattleScreenState state) =>
    [
        .. state.Actions.Where(x => x.Kind == BattleActionKind.Technique).SelectMany(x => BandChoreography.Drawings(session, x.TechniqueId!)),
        .. state.PlayerSide.Reserves.Where(x => !x.IsDefeated).Select(x => $"b:{x.ArchetypeId}"),
        .. state.EnemySide.Reserves.Where(x => !x.IsDefeated).Select(x => $"f:{x.ArchetypeId}"),
    ];

    private void Play(BattleStart start, BattleCommand command)
    {
        var before = start.Battle.ScreenState;
        var playback = start.Battle.ChooseCommand(command);
        ShowBattle(start, BandBattleEvents.From(before, playback));
    }

    private void ShowSwitch(BattleStart start)
    {
        var state = start.Battle.ScreenState;
        var rows = state.PlayerSide.Team.Select(member =>
        {
            var detail = member.IsDefeated ? "Debilitado" : $"{member.HealthText} PS";
            var action = state.Actions.FirstOrDefault(x => Same(x.IncomingCombatantId, member.BattleId));
            if (action is not { IsEnabled: true })
            {
                var active = Same(member.BattleId, state.Player.BattleId) && !member.IsDefeated;
                return BandRow.Disabled(member.DisplayName, active ? $"{detail} · en combate" : action?.BlockedReason ?? detail, member.ArchetypeId);
            }

            var command = action.Kind == BattleActionKind.Replacement
                ? BattleCommand.ReplaceWith(member.BattleId)
                : BattleCommand.SwitchTo(member.BattleId);
            return new BandRow(member.DisplayName, $"{detail} · {member.AffinitiesSummary}", member.ArchetypeId, Choose: () => Play(start, command));
        });
        ShowMenu("Equipo", state.IsChoosingReplacement ? "¿Quién sale ahora?" : "Cambiar gasta el turno", rows, () => ShowBattle(start, []));
    }

    private void ShowBattleMenu(BattleStart start)
    {
        var state = start.Battle.ScreenState;
        void Back() => ShowBattle(start, []);
        ShowMenu(start.Title, $"Turno {state.TurnNumber}",
        [
            new BandRow("Seguir jugando", Style: BandRowStyle.Primary, Choose: Back),
            new BandRow("Técnicas", "Qué hace cada una", Choose: () => ShowMenu("Técnicas", state.Player.DisplayName,
                state.Actions.Where(x => x.Kind == BattleActionKind.Technique).Select(x =>
                    BandRow.Info(x.DisplayName, x.BlockedReason ?? (x.MoveDetails is { HasDescription: true } move ? $"{x.Summary}\n{move.Description}" : x.Summary))),
                () => ShowBattleMenu(start))),
            new BandRow("Estado del combate", "Rival y efectos", Choose: () => ShowMenu("Estado", $"Turno {state.TurnNumber}",
            [
                Describe(state.Player),
                Describe(state.Enemy),
                BandRow.Info("Rivales en pie", $"{state.EnemySide.Team.Count(x => !x.IsDefeated)} de {state.EnemySide.Team.Count}"),
                .. state.FieldTokens.Select(x => BandRow.Info(x.DisplayName, x.Duration is { } left ? $"Quedan {left} turnos" : "En el campo")),
            ], () => ShowBattleMenu(start))),
            new BandRow("Historial", "Lo último que ha pasado", Choose: () => ShowMenu("Historial", "Lo más reciente, arriba",
                Enumerable.Reverse(start.History).Take(12).Select(x => BandRow.Info(x)), () => ShowBattleMenu(start))),
            new BandRow("Abandonar", start.LeaveWarning, Choose: () => ShowMenu("¿Abandonar?", start.LeaveWarning,
            [
                new BandRow("Seguir jugando", Style: BandRowStyle.Primary, Choose: Back),
                new BandRow("Sí, abandonar", Choose: start.Abandoned),
            ], Back)),
        ], Back);
    }

    private static BandRow Describe(BattleCombatantScreenState x)
    {
        var effects = x.Tokens.Select(t => t.DisplayName).Concat(x.StatStages.Where(s => s.Stage != 0).Select(s => s.DisplayText)).ToArray();
        return BandRow.Info(x.DisplayTitleText, $"{x.HealthText} PS · {x.AffinitiesSummary}{(effects.Length > 0 ? "\n" + string.Join(", ", effects) : "")}", x.ArchetypeId);
    }
}
