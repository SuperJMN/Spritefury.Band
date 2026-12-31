using System.Text.Json.Nodes;
using Spritefury.Arena.Game.Battle;
using Spritefury.Arena.Game.Packs;
using Spritefury.Arena.Game.Tower;

namespace Spritefury.Band;

/// <summary>
/// Plays Arena for a screen that can only draw a list or a battle and send back which position was chosen. All rules, navigation
/// and saves stay here.
/// </summary>
public sealed partial class BandGame
{
    private const int PageSize = 12;
    private readonly LoadedPackSession session;
    private readonly string packRoot;
    private readonly TowerSaveStore saves;
    private readonly Random random;
    private readonly IReadOnlySet<string> icons;

    public BandGame(LoadedPackSession session, string packRoot, TowerSaveStore saves, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(packRoot);
        ArgumentNullException.ThrowIfNull(saves);
        this.session = session;
        this.packRoot = packRoot;
        this.saves = saves;
        this.random = random ?? new Random();
        icons = BandDrawings.WithIcon(session);
        Screen = null!;
        ShowHome();
    }

    public BandScreen Screen { get; private set; }

    /// <summary>Changes with every screen, so that a repeated or late touch never lands on another one.</summary>
    public int Revision { get; private set; }

    /// <summary>Chooses a position of the screen <paramref name="revision"/>, or goes back with -1. Anything stale is ignored.</summary>
    public void Choose(int revision, int position)
    {
        if (revision != Revision)
        {
            return;
        }

        var actions = Screen.Actions;
        var action = position == -1 ? Screen.Back
            : position >= 0 && position < actions.Count ? actions[position]
            : null;
        action?.Invoke();
    }

    private void Show(BandScreen screen)
    {
        Screen = screen;
        Revision++;
    }

    private void ShowMenu(string title, string subtitle, IEnumerable<BandRow> rows, Action? back, IEnumerable<string>? ahead = null) =>
        Show(new BandMenu(title, subtitle, Drawn(rows), back, ahead?.ToArray() ?? []));

    /// <summary>Without the icons the pack lacks, so that no room is left for them.</summary>
    private BandRow[] Drawn(IEnumerable<BandRow> rows) => rows.Select(x => icons.Contains(x.Icon) ? x : x with { Icon = "" }).ToArray();

    /// <summary>The team as it is seen in a battle.</summary>
    private static IEnumerable<string> FromBehind(IEnumerable<BattleTeamMemberSetup> team) => team.Select(x => $"b:{x.ArchetypeId}");

    private void ShowPagedMenu(string title, string subtitle, IReadOnlyList<BandRow> fixedRows, IReadOnlyList<BandRow> rows, int page, Action<int> turnTo, Action back, IEnumerable<string>? ahead = null)
    {
        var pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        var visible = fixedRows.ToList();
        var eligible = rows.Where(x => x.Choose is not null && x.Style != BandRowStyle.Selected).ToArray();
        if (pages > 1 && eligible.Length > 0)
        {
            visible.Add(new BandRow("Buscar", $"Escribe el nombre · {eligible.Length}", Style: BandRowStyle.Primary,
                Choose: () => Show(new BandSearch(title, Drawn(eligible), () => turnTo(page)))));
        }

        visible.AddRange(rows.Skip(page * PageSize).Take(PageSize));
        if (page + 1 < pages)
        {
            visible.Add(new BandRow("Ver más", $"Quedan {rows.Count - ((page + 1) * PageSize)}", Choose: () => turnTo(page + 1)));
        }

        if (page > 0)
        {
            visible.Add(new BandRow("Anteriores", $"Página {page + 1} de {pages}", Choose: () => turnTo(page - 1)));
        }

        ShowMenu(title, subtitle, visible, back, ahead);
    }

    private void ShowHome() => ShowMenu("Spritefury", $"{session.Combatants.Count} combatientes",
    [
        new BandRow("Batalla rápida", "Elige equipo o juega al azar", Style: BandRowStyle.Primary, Choose: ShowQuickModes),
        new BandRow("Torre de Batalla", "Sube plantas con tu equipo", Style: BandRowStyle.Primary, Choose: ShowTowerSaves),
        new BandRow("Combatientes", "Tipos, estadísticas y técnicas", Choose: () => ShowDex(0)),
    ], back: null);

    private void ShowQuickModes()
    {
        var rows = QuickBattleMode.Presets
            .Where(mode => session.Combatants.Count >= mode.TeamSize * 2)
            .SelectMany(mode => new[]
            {
                new BandRow($"{mode.Label} · mi equipo", "Elige con quién juegas", Style: BandRowStyle.Primary,
                    Choose: () => ShowTeamPicker(mode.TeamSize, "Batalla rápida", [], 0, team => StartQuickBattle(team, RandomRival(team)), ShowQuickModes)),
                new BandRow($"{mode.Label} · al azar", "Empieza ya", Choose: () =>
                {
                    var team = RandomTeam("player", mode.TeamSize, []);
                    StartQuickBattle(team, RandomRival(team));
                }),
            });
        ShowMenu("Batalla rápida", "Formato", rows, ShowHome);
    }

    private void ShowTeamPicker(
        int size,
        string title,
        IReadOnlyList<BattleTeamMemberSetup> picked,
        int page,
        Action<BattleTeamSetup> start,
        Action back)
    {
        void Again(IReadOnlyList<BattleTeamMemberSetup> next, int nextPage) => ShowTeamPicker(size, title, next, nextPage, start, back);

        var fixedRows = new List<BandRow>
        {
            picked.Count == size
                ? new BandRow("¡Empezar!", string.Join(", ", picked.Select(x => NameOf(x.ArchetypeId))), Style: BandRowStyle.Primary,
                    Choose: () => start(new BattleTeamSetup("player", picked)))
                : BandRow.Info($"Elegidos: {picked.Count} de {size}",
                    picked.Count == 0 ? "El primero sale de titular" : string.Join(", ", picked.Select(x => NameOf(x.ArchetypeId)))),
            new("Al azar", "", Choose: () => Again(RandomTeam("player", size, []).Members, page)),
        };
        var rows = session.Combatants.Select(option =>
        {
            var position = picked.ToList().FindIndex(x => Same(x.ArchetypeId, option.Id));
            if (position >= 0)
            {
                return new BandRow($"{position + 1}. {option.DisplayName}", option.AffinitiesSummary, option.Id, BandRowStyle.Selected,
                    () => Again(picked.Where(x => !Same(x.ArchetypeId, option.Id)).ToArray(), page));
            }

            if (picked.Count == size)
            {
                return BandRow.Disabled(option.DisplayName, option.AffinitiesSummary, option.Id);
            }

            void Add(string? presetId) => Again([.. picked, new BattleTeamMemberSetup(option.Id, presetId)], page);
            return new BandRow(option.DisplayName, option.AffinitiesSummary, option.Id, Choose: option.Presets.Count > 1
                ? () => ShowMenu(option.DisplayName, "Elige variante",
                    option.Presets.Select(x => new BandRow(x.DisplayName, x.FormatDetailsSummary(session.Locale), Choose: () => Add(x.Id))),
                    () => Again(picked, page))
                : () => Add(option.Presets.FirstOrDefault()?.Id));
        }).ToArray();
        ShowPagedMenu(title, "Tu equipo", fixedRows, rows, page, next => Again(picked, next), back, FromBehind(picked));
    }

    private void ShowDex(int page) => ShowPagedMenu("Combatientes", $"{session.Combatants.Count} en el pack", [],
        session.Combatants.Select(x => new BandRow(x.DisplayName, x.AffinitiesSummary, x.Id, Choose: () => ShowDexEntry(x, page))).ToArray(),
        page, ShowDex, ShowHome);

    private void ShowDexEntry(CombatantOption option, int page) => ShowMenu(option.DisplayName, option.AffinitiesSummary,
    [
        BandRow.Info("Estadísticas", option.StatsSummary, option.Id),
        BandRow.Info("Técnicas", option.TechniquesSummary),
        .. option.Traits.Count > 0 ? [BandRow.Info("Rasgos", option.TraitsSummary)] : Array.Empty<BandRow>(),
    ], () => ShowDex(page));

    private void StartQuickBattle(BattleTeamSetup player, BattleTeamSetup rival) => StartBattle(new BattleStart(
        BattleSession.Start(session, player, rival, seed: random.Next()),
        "Batalla rápida",
        "La batalla se perderá.",
        session.BattleBackground?.Id ?? "",
        _ => ShowMenu("Batalla rápida", "¿Otra?",
        [
            new BandRow("Revancha", "Los mismos equipos", Style: BandRowStyle.Primary, Choose: () => StartQuickBattle(player, rival)),
            new BandRow("Otro rival", "Con tu equipo", Choose: () => StartQuickBattle(player, RandomRival(player))),
            new BandRow("Salir", Choose: ShowHome),
        ], ShowHome),
        ShowHome));

    private BattleTeamSetup RandomRival(BattleTeamSetup player) => RandomTeam("rival", player.Members.Count, player.ArchetypeIds);

    private BattleTeamSetup RandomTeam(string side, int size, IReadOnlyCollection<string> except)
    {
        var pool = session.Combatants.Where(x => !except.Contains(x.Id, StringComparer.OrdinalIgnoreCase)).ToArray();
        random.Shuffle(pool);
        return new BattleTeamSetup(side, pool.Take(size).Select(x => new BattleTeamMemberSetup(x.Id, x.Presets.FirstOrDefault()?.Id)).ToArray());
    }

    private string NameOf(string archetypeId) => TowerSavedGame.ResolveCombatantName(session, archetypeId);

    private string TechniqueName(string id) => session.Techniques.FirstOrDefault(x => Same(x.Id, id))?.DisplayName ?? id;

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
