using Spritefury.Arena.Game.Battle;
using Spritefury.Arena.Game.Tower;

namespace Spritefury.Band;

public sealed partial class BandGame
{
    private readonly List<TowerSavedGame> towerSaves = [];

    private void ShowTowerSaves()
    {
        towerSaves.Clear();
        towerSaves.AddRange(saves.Load(packRoot, session));
        ShowSaves();
    }

    private void ShowSaves() => ShowMenu("Torre", towerSaves.Count == 0 ? "Sin partidas" : "Tus partidas",
    [
        new BandRow("Partida nueva", Style: BandRowStyle.Primary, Choose: ShowTowerDifficulty),
        .. towerSaves.Select(save => save.IsAvailable
            ? new BandRow(save.Title, save.ProgressText, save.Run.PlayerTeam.InitialArchetypeId, Choose: () => ShowHub(save))
            : new BandRow(save.Title, "No disponible con este pack", Choose: () => ConfirmDelete(save, ShowSaves))),
    ], ShowHome);

    private void ShowTowerDifficulty() => ShowMenu("Dificultad", "Se puede cambiar luego",
        TowerDifficultyOption.Presets.Select(x => new BandRow(x.Label,
            Style: x == TowerDifficultyOption.Default ? BandRowStyle.Primary : BandRowStyle.Normal,
            Choose: () => ShowTeamPicker(TowerRunService.CombatTeamSize, "Torre", [], 0, team => CreateRun(x, team), ShowTowerDifficulty))),
        ShowSaves);

    private void CreateRun(TowerDifficultyOption difficulty, BattleTeamSetup team)
    {
        var save = new TowerSavedGame($"tower-{Guid.NewGuid():N}", $"Partida {towerSaves.Count + 1}", difficulty,
            TowerRunService.Start(session, team, random.Next()), DateTimeOffset.UtcNow);
        save.AddLog($"Torre iniciada con {save.RosterText} (dificultad {difficulty.Label}).");
        towerSaves.Insert(0, save);
        Persist();
        ShowHub(save);
    }

    private void Persist() => saves.Save(packRoot, session, towerSaves);

    private void Update(TowerSavedGame save, TowerRunState run, string message, TowerDifficultyOption? difficulty = null)
    {
        save.Update(run, difficulty);
        save.AddLog(message);
        Persist();
    }

    private void ShowHub(TowerSavedGame save)
    {
        var run = save.Run;
        var rows = new List<BandRow>();
        if (run.IsCompleted)
        {
            rows.Add(BandRow.Info("¡Torre completada!", save.ProgressText));
        }
        else
        {
            var step = $"Combate {run.StepNumber}/{run.Configuration.StepsPerFloor} · {TowerSavedGame.FormatStepKind(run.CurrentStepKind)}";
            var name = TowerSavedGame.ResolveStepName(run, run.Floor, run.StepIndex);
            rows.Add(TowerRunService.CanBeginEncounter(run)
                ? new BandRow("Combatir", name is null ? step : $"{step}\n{name}", Style: BandRowStyle.Primary, Choose: () => StartEncounter(save))
                : BandRow.Disabled("Combatir", "Faltan rivales para tu equipo"));
        }

        if (TowerTrainingService.CanStartTraining(run))
        {
            rows.Add(new BandRow("Entrenar", "Combates seguidos por monedas", Style: BandRowStyle.Primary,
                Choose: () => StartTrainingRound(save, TowerTrainingService.BeginTraining(save.Run, random.Next()))));
        }

        rows.Add(new BandRow("Equipo", save.RosterText, Choose: () => ShowRoster(save)));
        rows.Add(new BandRow("Tienda", TowerSavedGame.FormatCoins(run.Coins), Choose: () => ShowShop(save)));
        rows.Add(new BandRow("Fichajes", "Rivales vencidos", Choose: () => ShowRecruits(save, 0)));
        rows.Add(new BandRow("Dificultad", save.Difficulty.Label, Choose: () => ShowMenu("Dificultad", save.Difficulty.Label,
            TowerDifficultyOption.Presets.Select(x => new BandRow(x.Label, Style: x == save.Difficulty ? BandRowStyle.Selected : BandRowStyle.Normal, Choose: () =>
            {
                Update(save, save.Run, $"Dificultad cambiada a {x.Label}.", x);
                ShowHub(save);
            })), () => ShowHub(save))));
        rows.Add(new BandRow("Historial", $"Mejor racha: {run.BestWinStreak}", Choose: () =>
            ShowMenu("Historial", save.Title, save.Log.Take(12).Select(x => BandRow.Info(x)), () => ShowHub(save))));
        rows.Add(new BandRow("Borrar partida", Choose: () => ConfirmDelete(save, () => ShowHub(save))));
        var floor = TowerSavedGame.ResolveFloorName(run, run.Floor);
        ShowMenu($"Planta {run.Floor}/{run.Configuration.FloorCount}", floor ?? save.Title, rows, ShowSaves, FromBehind(run.PlayerTeam.Members));
    }

    private void ConfirmDelete(TowerSavedGame save, Action back) => ShowMenu("¿Borrar partida?", save.Title,
    [
        new BandRow("Conservarla", Style: BandRowStyle.Primary, Choose: back),
        new BandRow("Sí, borrar", "No se puede deshacer", Choose: () =>
        {
            towerSaves.Remove(save);
            Persist();
            ShowSaves();
        }),
    ], back);

    private void StartEncounter(TowerSavedGame save)
    {
        var encounter = TowerRunService.BeginEncounter(save.Run, random.Next());
        var battle = BattleSession.Start(session, encounter.PlayerTeam, encounter.RivalTeam, save.Difficulty.CreateStrategy(), encounter.Seed);
        StartBattle(new BattleStart(battle, $"Planta {encounter.Run.Floor}", "Retrocederás un paso y perderás la racha.",
            TowerBattlefieldResolver.Resolve(session, encounter.Run.Floor)?.AssetId ?? "",
            outcome => Resolve(ToTowerOutcome(outcome)), () => Resolve(TowerBattleOutcome.Forfeit)));

        void Resolve(TowerBattleOutcome outcome)
        {
            var resolution = TowerRunService.ResolveBattle(encounter, battle.CreateTowerBattleSummary(outcome));
            var result = outcome switch
            {
                TowerBattleOutcome.Victory => "Victoria",
                TowerBattleOutcome.Defeat => "Derrota",
                TowerBattleOutcome.Draw => "Empate",
                _ => "Retirada",
            };
            var progress = resolution.MasteryProgressions.SelectMany(DescribeProgress).ToArray();
            foreach (var line in progress)
            {
                save.AddLog(line);
            }

            Update(save, resolution.Run, $"Planta {encounter.Run.Floor} ({TowerSavedGame.FormatStepKind(encounter.StepKind)}): {result.ToLowerInvariant()} (+{TowerSavedGame.FormatCoins(resolution.CoinsAwarded)}).");
            var rows = new List<BandRow>
            {
                BandRow.Info($"+{TowerSavedGame.FormatCoins(resolution.CoinsAwarded)}", $"Tienes {TowerSavedGame.FormatCoins(resolution.Run.Coins)}"),
            };
            rows.AddRange(progress.Select(x => BandRow.Info("Maestría", x)));
            if (resolution.Run.IsCompleted)
            {
                rows.Insert(0, BandRow.Info("¡Torre completada!"));
            }

            if (outcome == TowerBattleOutcome.Victory && TowerRunService.CanBeginEncounter(resolution.Run))
            {
                rows.Add(new BandRow("Siguiente combate", Style: BandRowStyle.Primary, Choose: () => StartEncounter(save)));
            }

            rows.Add(new BandRow("Ir a la Torre", Choose: () => ShowHub(save)));
            ShowMenu(result, TowerSavedGame.FormatTurns(resolution.Summary.TurnCount), rows, () => ShowHub(save));
        }
    }

    private static IEnumerable<string> DescribeProgress(TowerMasteryProgression x)
    {
        if (x.PotentialRankIncreased)
        {
            yield return $"{x.CombatantName} subió a Potencial P{x.NewPotentialRank}.";
        }

        if (x.HasTechniqueUnlock)
        {
            yield return $"{x.CombatantName} {(x.AutoEquipped ? "aprendió" : "tiene gratis en la Tienda")} {x.UnlockedTechniqueName}.";
        }
    }

    private void StartTrainingRound(TowerSavedGame save, TowerTrainingEncounter training)
    {
        var bank = training.Session.Bank;
        var battle = BattleSession.Start(session, training.PlayerTeam, training.RivalTeam, save.Difficulty.CreateStrategy(), training.Seed,
            playerCarryover: training.Session.PlayerCarryover, postTurnEffects: [TowerTrainingReserveRecoveryEffect.Instance]);
        StartBattle(new BattleStart(battle, $"Entrenamiento {training.RoundNumber}/{TowerTrainingService.MaxVictories}",
            bank > 0
                ? $"Cobrarás {TowerSavedGame.FormatCoins(TowerTrainingService.GetDefeatPayout(bank))} de {TowerSavedGame.FormatCoins(bank)}."
                : "Terminará sin recompensa.",
            TowerBattlefieldResolver.ResolveTraining(session)?.AssetId ?? "",
            outcome => Resolve(ToTowerOutcome(outcome)), () => Resolve(TowerBattleOutcome.Forfeit)));

        void Resolve(TowerBattleOutcome outcome)
        {
            var carryover = outcome == TowerBattleOutcome.Victory
                ? battle.CapturePlayerTeamCarryover(TowerTrainingCarryoverPolicy.CarryoverTokenTag)
                : null;
            var resolution = TowerTrainingService.ResolveBattle(training.Session, outcome, carryover);
            if (resolution.EndReason != TowerTrainingEndReason.Checkpoint)
            {
                Finish(resolution);
                return;
            }

            var next = resolution.Session.NextRoundNumber;
            void Retire() => Finish(TowerTrainingService.Retire(resolution.Session));
            ShowMenu($"Ronda {resolution.Victories} superada", $"Bote: {TowerSavedGame.FormatCoins(resolution.Bank)}",
            [
                new BandRow($"Ronda {next}/{TowerTrainingService.MaxVictories}", "Si caes, cobras la mitad", Style: BandRowStyle.Primary,
                    Choose: () => StartTrainingRound(save, TowerTrainingService.BeginNextRound(resolution.Session))),
                new BandRow("Retirarse", $"+{TowerSavedGame.FormatCoins(resolution.Bank)}", Choose: Retire),
                .. resolution.Session.PlayerCarryover.Members.Select(x => BandRow.Info(NameOf(x.ArchetypeId),
                    x.IsDefeated ? "Debilitado" : $"{x.CurrentHealth}/{x.MaximumHealth} PS", x.ArchetypeId)),
            ], back: null);
        }

        void Finish(TowerTrainingResolution resolution)
        {
            Update(save, resolution.Run, $"Entrenamiento finalizado ({TowerSavedGame.FormatRounds(resolution.Victories)}): +{TowerSavedGame.FormatCoins(resolution.CoinsPaid)}.");
            ShowMenu("Entrenamiento", $"{resolution.Victories} de {TowerTrainingService.MaxVictories} rondas",
            [
                BandRow.Info($"+{TowerSavedGame.FormatCoins(resolution.CoinsPaid)}", $"Tienes {TowerSavedGame.FormatCoins(resolution.Run.Coins)}"),
                new BandRow("Ir a la Torre", Style: BandRowStyle.Primary, Choose: () => ShowHub(save)),
            ], () => ShowHub(save));
        }
    }

    private static TowerBattleOutcome ToTowerOutcome(BattleOutcomeKind kind) => kind switch
    {
        BattleOutcomeKind.PlayerWon => TowerBattleOutcome.Victory,
        BattleOutcomeKind.EnemyWon => TowerBattleOutcome.Defeat,
        _ => TowerBattleOutcome.Draw,
    };

    private void ShowRoster(TowerSavedGame save)
    {
        var run = save.Run;
        ShowMenu("Equipo", $"{run.PlayerTeam.Members.Count} activos, {run.ReserveMembers.Count} en reserva",
        [
            .. run.PlayerTeam.Members.Select(x => new BandRow(NameOf(x.ArchetypeId),
                Level(run, x) + (Same(x.ArchetypeId, run.PlayerTeam.InitialArchetypeId) ? " · titular" : ""), x.ArchetypeId, BandRowStyle.Selected,
                () => ShowMember(save, x, active: true))),
            .. run.ReserveMembers.Select(x => new BandRow(NameOf(x.ArchetypeId), Level(run, x) + " · reserva", x.ArchetypeId,
                Choose: () => ShowMember(save, x, active: false))),
        ], () => ShowHub(save));
    }

    private static string Level(TowerRunState run, BattleTeamMemberSetup member) =>
        TowerShopService.GetCurrentLevel(run, member) is { } level ? $"Nv. {level}" : "";

    private void ShowMember(TowerSavedGame save, BattleTeamMemberSetup member, bool active)
    {
        var run = save.Run;
        var id = member.ArchetypeId;
        var name = NameOf(id);
        var mastery = TowerMasteryService.GetMemberSummary(run, member);
        void Apply(TowerRunState updated, string message)
        {
            Update(save, updated, message);
            ShowRoster(save);
        }

        var rows = new List<BandRow>();
        if (active && TowerTeamManagementService.CanSetLead(run, id))
        {
            rows.Add(new BandRow("Hacer titular", Style: BandRowStyle.Primary,
                Choose: () => Apply(TowerTeamManagementService.SetLead(run, id), $"{name} ahora es el titular del equipo.")));
        }

        if (active && TowerTeamManagementService.CanMoveToReserve(run, id))
        {
            rows.Add(new BandRow("Pasar a la reserva", Choose: () => Apply(TowerTeamManagementService.MoveToReserve(run, id), $"{name} movido a la reserva.")));
        }

        if (!active && TowerTeamManagementService.CanMoveToActive(run, id))
        {
            rows.Add(new BandRow("Pasar al equipo", Style: BandRowStyle.Primary,
                Choose: () => Apply(TowerTeamManagementService.MoveToActive(run, id), $"{name} incorporado al equipo activo.")));
        }

        if (!active)
        {
            rows.AddRange(run.PlayerTeam.Members.Where(x => TowerTeamManagementService.CanSwapWithActive(run, id, x.ArchetypeId))
                .Select(x => new BandRow($"Cambiar por {NameOf(x.ArchetypeId)}", Level(run, x), x.ArchetypeId, Choose: () =>
                    Apply(TowerTeamManagementService.SwapWithActive(run, id, x.ArchetypeId), $"{name} entra al equipo por {NameOf(x.ArchetypeId)}."))));
        }

        rows.Add(BandRow.Info("Técnicas", string.Join(", ", TowerShopService.GetSelectedTechniqueIds(run, member).Select(TechniqueName))));
        rows.Add(BandRow.Info($"Maestría M{mastery.VisualRank}",
            $"{mastery.MasteryPoints} puntos · Potencial P{mastery.PotentialRank}" + (mastery.NextPotentialThreshold is { } next ? $"\nSiguiente a los {next}" : "")));
        rows.Add(BandRow.Info("Estadísticas base", string.Join("\n", mastery.Stats.Select(x =>
            $"{StatName(x.StatId)} {x.EffectiveValue}" + (x.Bonus > 0 ? $" (+{x.Bonus})" : "")))));
        ShowMenu(name, Level(run, member), rows, () => ShowRoster(save));
    }

    private static string StatName(string id) => id.ToLowerInvariant() switch
    {
        "hp" or "health" or "vitality" => "PS",
        "attack" or "force" => "Ataque",
        "defense" or "guard" => "Defensa",
        "specialattack" or "focus" => "At. Esp.",
        "specialdefense" or "ward" => "Def. Esp.",
        "speed" or "tempo" => "Velocidad",
        _ => id,
    };

    private void ShowShop(TowerSavedGame save)
    {
        var offers = TowerShopService.GetOffers(save.Run);
        ShowMenu("Tienda", TowerSavedGame.FormatCoins(save.Run.Coins),
            save.Run.PlayerTeam.Members.Select(x => new BandRow(NameOf(x.ArchetypeId),
                $"{Level(save.Run, x)} · {offers.Count(o => Same(o.ArchetypeId, x.ArchetypeId))} ofertas", x.ArchetypeId,
                Choose: () => ShowOffers(save, x.ArchetypeId, 0))),
            () => ShowHub(save));
    }

    private void ShowOffers(TowerSavedGame save, string archetypeId, int page)
    {
        var run = save.Run;
        var rows = TowerShopService.GetOffers(run).Where(x => Same(x.ArchetypeId, archetypeId)).Select(offer =>
        {
            var label = offer.Kind == TowerShopOfferKind.LevelUp ? $"Subir a Nv. {offer.NextLevel}" : offer.TechniqueName ?? "";
            var technique = session.Techniques.FirstOrDefault(x => Same(x.Id, offer.TechniqueId));
            var price = offer.Cost == 0 ? "Gratis" : TowerSavedGame.FormatCoins(offer.Cost);
            var detail = technique is null ? price : $"{price}\n{technique.Summary}";
            return TowerShopService.CanPurchase(run, offer)
                ? new BandRow(label, detail, Choose: () => Buy(offer, label))
                : BandRow.Disabled(label, detail);
        }).ToArray();
        ShowPagedMenu(NameOf(archetypeId), TowerSavedGame.FormatCoins(run.Coins), [], rows, page,
            next => ShowOffers(save, archetypeId, next), () => ShowShop(save));

        void Buy(TowerShopOffer offer, string label)
        {
            void Again() => ShowOffers(save, archetypeId, page);
            if (!TowerShopService.RequiresTechniqueReplacement(run, offer))
            {
                ShowMenu(label, NameOf(archetypeId),
                [
                    new BandRow("Comprar", offer.Cost == 0 ? "Gratis" : TowerSavedGame.FormatCoins(offer.Cost), Style: BandRowStyle.Primary, Choose: () => Purchase(null)),
                    new BandRow("Cancelar", Choose: Again),
                ], Again);
                return;
            }

            var member = run.PlayerTeam.Members.First(x => Same(x.ArchetypeId, archetypeId));
            ShowMenu(label, "¿Qué técnica olvida?",
            [
                .. TowerShopService.GetSelectedTechniqueIds(run, member).Select(id => new BandRow(TechniqueName(id),
                    session.Techniques.FirstOrDefault(x => Same(x.Id, id))?.Summary ?? "", Choose: () => Purchase(id))),
                new BandRow("Cancelar", Choose: Again),
            ], Again);

            void Purchase(string? replaced)
            {
                var purchase = TowerShopService.Purchase(run, offer, replaced);
                Update(save, purchase.Run, $"{offer.CombatantName}: {label} (-{TowerSavedGame.FormatCoins(offer.Cost)}).");
                ShowOffers(save, archetypeId, page);
            }
        }
    }

    private void ShowRecruits(TowerSavedGame save, int page)
    {
        var run = save.Run;
        var candidates = TowerRecruitmentService.GetCandidates(run);
        var rows = candidates.Select(candidate =>
        {
            var member = new BattleTeamMemberSetup(candidate.ArchetypeId, candidate.PresetId, candidate.LevelOverride, candidate.SelectedTechniqueIds);
            var detail = $"{Level(run, member)} · {TowerSavedGame.FormatCoins(candidate.Cost)}";
            return TowerRecruitmentService.CanRecruit(run, candidate)
                ? new BandRow(candidate.CombatantName, detail, candidate.ArchetypeId, Choose: () => Offer(candidate, member))
                : BandRow.Disabled(candidate.CombatantName, detail, candidate.ArchetypeId);
        }).ToArray();
        ShowPagedMenu("Fichajes", TowerSavedGame.FormatCoins(run.Coins),
            candidates.Count == 0 ? [BandRow.Info("Aún no hay nadie", "Aquí saldrán los rivales que venzas")] : [],
            rows, page, next => ShowRecruits(save, next), () => ShowHub(save));

        void Offer(TowerRecruitmentCandidate candidate, BattleTeamMemberSetup member) => ShowMenu(candidate.CombatantName, Level(run, member),
        [
            new BandRow("Fichar", TowerSavedGame.FormatCoins(candidate.Cost), candidate.ArchetypeId, BandRowStyle.Primary, () =>
            {
                var purchase = TowerRecruitmentService.Recruit(run, candidate);
                var where = purchase.Placement == TowerRecruitmentPlacement.ActiveRoster ? "al equipo activo" : "a la reserva";
                Update(save, purchase.Run, $"{candidate.CombatantName} fichado, enviado {where} (-{TowerSavedGame.FormatCoins(candidate.Cost)}).");
                ShowRoster(save);
            }),
            BandRow.Info("Técnicas", string.Join(", ", TowerShopService.GetSelectedTechniqueIds(run, member).Select(TechniqueName))),
            new BandRow("Cancelar", Choose: () => ShowRecruits(save, page)),
        ], () => ShowRecruits(save, page));
    }
}
