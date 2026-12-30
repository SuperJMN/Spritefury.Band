using Spritefury.Band;
using Spritefury.Arena.Game.Battle;
using Spritefury.Arena.Game.Packs;
using SuppaBattle.Presentation;

namespace Spritefury.Band.Tests;

public sealed class BandChoreographyTests
{
    [Fact]
    public void Effects_the_band_cannot_draw_use_the_fallback_of_the_pack()
    {
        var gate = new FeatureGateStep(PresentationFeature.GpuEffects, Projectile("shader-only"), Projectile("simple"));

        var (_, strokes) = Compile(gate);

        Assert.Equal(["simple"], Subjects(strokes, 'p'));
    }

    [Fact]
    public void Steps_keep_the_timing_of_the_pack()
    {
        var root = new SequenceStep(
        [
            new WaitStep(200),
            new ParallelStep([Projectile("spark"), new PlaySoundStep("zap")]),
            new FlashStep(ActorAnchor.Target, "#80112233", 100),
        ]);

        var (ticks, strokes) = Compile(root);

        Assert.Equal(16, ticks);
        Assert.StartsWith("pspark,4,10,", strokes);
        Assert.EndsWith("h1,14,2,112233,70", strokes);
    }

    [Fact]
    public void The_rival_moves_the_opposite_way()
    {
        var lunge = new LungeActorStep(ActorAnchor.User, 40m, 100, AnimationEasing.Linear);

        var player = Numbers(BandChoreography.Compile(Cue(lunge), 0, 1).Strokes);
        var rival = Numbers(BandChoreography.Compile(Cue(lunge), 1, 0).Strokes);

        Assert.Equal((-player[3], -player[4]), (rival[3], rival[4]));
        Assert.True(player[3] > 0 && player[4] < 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(48)]
    public void A_barrage_never_needs_more_particles_than_the_band_moves(int count)
    {
        var barrage = new ProjectileBarrageStep("spark", ActorAnchor.User, ActorAnchor.Target, count, 20m, 30m, 0, 500, AnimationEasing.Linear, "#FFFFFF", "effect");

        var (_, strokes) = Compile(new ParallelStep([barrage, barrage]));

        Assert.InRange(Subjects(strokes, 'p').Length, 1, BandChoreography.Slots);
    }

    [Fact]
    public void Sounds_alone_leave_nothing_to_draw() => Assert.Equal((0, ""), Compile(new PlaySoundStep("zap")));

    private static (int Ticks, string Strokes) Compile(AnimationStep root) => BandChoreography.Compile(Cue(root), 0, 1);

    private static BattleVisualCue Cue(AnimationStep root) => new(root, "player:0", "rival:0", "zap", new Dictionary<string, PackAssetReference>(), []);

    private static SpawnProjectileStep Projectile(string asset) => new(asset, ActorAnchor.User, ActorAnchor.Target, 500);

    private static string[] Subjects(string strokes, char kind) =>
        strokes.Split(';').Where(x => x[0] == kind).Select(x => x[1..].Split(',')[0]).ToArray();

    private static int[] Numbers(string stroke) => stroke[1..].Split(',').Select(int.Parse).ToArray();
}
