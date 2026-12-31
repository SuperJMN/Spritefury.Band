using System.Globalization;
using System.Text;
using Spritefury.Arena.Game.Battle;
using Spritefury.Arena.Game.Packs;
using SuppaBattle.Presentation;

namespace Spritefury.Band;

/// <summary>
/// Translates a pack animation into the light timeline the band can draw. It runs the same tree as the other hosts, declaring
/// the features the band lacks so that each <c>featureGate</c> takes the fallback its pack provides. Nothing here knows about
/// concrete techniques, affinities or packs.
/// </summary>
/// <remarks>
/// Each stroke is a letter and its numbers, joined by semicolons. A particle follows a
/// quadratic curve whose control point is <c>bend</c> away from the middle. Times are 50 ms ticks and sides 0 for the player, 1 for the rival:
/// <c>x</c>side,start,length,dx,dy,easing · <c>o</c>side,start,length,percent · <c>v</c>side,start,length,amplitude,oscillations ·
/// <c>h</c>side,start,length,color,percent · <c>f</c>start,length,color,percent ·
/// <c>p</c>asset or color,start,length,x0,y0,x1,y1,bendX,bendY,easing,size.
/// </remarks>
public sealed class BandChoreography
{
    public const int TickMilliseconds = 50;

    /// <summary>Images and dots the band moves at once.</summary>
    public const int Slots = 4;

    private const double MoveScale = 0.4;
    private const double SizeScale = 0.8;

    /// <summary>Few particles stand for many, and on the wrist a smaller one would not be told apart.</summary>
    private const int SmallestImage = 28;
    private const int SmallestDot = 14;
    private const double SceneWidth = 212;
    private const double SceneHeight = 286;
    private const double FullSceneWidth = 800;
    private const double Body = 96;

    /// <summary>Sizes of the images it launches. Few of them, so that the band keeps few versions of each effect. The last one covers the scene.</summary>
    public static readonly int[] ImageSizes = [16, 24, 40, 64, 88, 212];

    private static readonly HashSet<PresentationFeature> Supported =
    [
        PresentationFeature.AnimatedSprites,
        PresentationFeature.Particles,
        PresentationFeature.CameraTransforms,
    ];

    private static readonly Point[] Centers = [new(58, 236), new(142, 130)];

    private readonly BattleVisualCue cue;
    private readonly int userSide;
    private readonly int targetSide;
    private readonly List<Stroke> strokes = [];
    private readonly Point[] offsets = new Point[2];

    private BandChoreography(BattleVisualCue cue, int userSide, int targetSide)
    {
        this.cue = cue;
        this.userSide = userSide;
        this.targetSide = targetSide;
    }

    /// <summary>The timeline and its length in ticks; empty when nothing of it can be seen on the band.</summary>
    public static (int Ticks, string Strokes) Compile(BattleVisualCue cue, int userSide, int targetSide)
    {
        var choreography = new BandChoreography(cue, userSide, targetSide);
        choreography.Run(cue.Root, 0);
        return choreography.Write();
    }

    /// <summary>The images a technique launches, as the band asks for them.</summary>
    public static IEnumerable<string> Drawings(LoadedPackSession session, string techniqueId) =>
        session.Pack.Presentation.Animations.FirstOrDefault(x => string.Equals(x.Id, techniqueId, StringComparison.OrdinalIgnoreCase)) is not { } animation
            ? []
            : Compile(new BattleVisualCue(animation.Root, null, null, animation.Id, session.Assets, []), 0, 1).Strokes
                .Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Where(x => x[0] == 'p' && x[1] != '#')
                .Select(x => x[1..].Split(','))
                .Select(x => $"x{x[^1]}:{x[0]}");

    /// <summary>What a status shows while it lasts, as a timeline to repeat.</summary>
    public static (int Ticks, string Strokes) Compile(BattleVisualAttachment attachment, int side)
    {
        const int cycle = 1000;
        var root = attachment.Animation ?? new WaitStep(cycle);
        var choreography = new BandChoreography(new BattleVisualCue(root, null, null, attachment.Id, attachment.Assets, []), side, side);
        var center = choreography.Anchor(attachment.Target);
        switch (attachment.Kind)
        {
            case VisualAttachmentKind.Animation:
                choreography.Run(root, 0);
                break;
            case VisualAttachmentKind.Shield:
                choreography.Halo(side, 0, cycle, attachment.Color, (double)attachment.Opacity);
                break;
            case VisualAttachmentKind.Asset when attachment.Asset is { } asset:
                choreography.Particle(asset.Id, 0, cycle, center, center, default, AnimationEasing.Linear, 64);
                break;
            case VisualAttachmentKind.SpriteCluster when attachment is { Asset: { } asset, SpriteCluster: { } cluster }:
                foreach (var sprite in cluster.Sprites.Take(Slots))
                {
                    var at = center + new Point((double)sprite.OffsetX, (double)sprite.OffsetY) * SizeScale;
                    choreography.Particle(asset.Id, 0, cycle, at, at, default, AnimationEasing.Linear, (double)(cluster.SizePixels * sprite.Scale));
                }

                break;
        }

        return choreography.Write();
    }

    /// <summary>Adds a step that starts at <paramref name="at"/> milliseconds and returns when it ends.</summary>
    private double Run(AnimationStep step, double at)
    {
        switch (step)
        {
            case SequenceStep x:
                return x.Steps.Aggregate(at, (time, child) => Run(child, time));
            case ParallelStep x:
                return x.Steps.Select(child => Run(child, at)).DefaultIfEmpty(at).Max();
            case RepeatStep x:
                return Enumerable.Range(0, Math.Max(0, x.Count)).Aggregate(at, (time, _) => Run(x.Step, time));
            case FeatureGateStep x:
                return (Supported.Contains(x.Feature) ? x.Step : x.Fallback) is { } branch ? Run(branch, at) : at;
            case CalculationSwitchStep x:
                return x.SelectStep(cue.Calculations, cue.SubjectId, cue.TargetId, cue.SourceId) is { } selected ? Run(selected, at) : at;
            case SyncBattleEventStep x:
                return at + x.PauseMs;
            case WaitStep x:
                return at + x.DurationMs;

            case LungeActorStep x when SideOf(x.Actor) is { } side:
                return Move(side, at, x.DurationMs, offsets[side] + Forward(side) * ((double)x.Distance * MoveScale), x.Easing);
            case ShiftActorStep x when SideOf(x.Actor) is { } side:
                return Move(side, at, x.DurationMs,
                    offsets[side] + Forward(side) * ((double)x.ForwardOffset * MoveScale) + new Point(0, (double)x.VerticalOffset * MoveScale), x.Easing);
            case ReturnActorStep x when SideOf(x.Actor) is { } side:
                return Move(side, at, x.DurationMs, default, x.Easing);
            case FadeActorStep x when SideOf(x.Actor) is { } side:
                return Opacity(side, at, x.DurationMs, (double)x.Opacity);
            case SetActorVisibilityStep x when SideOf(x.Actor) is { } side:
                return Opacity(side, at, 0, x.IsVisible ? (double)(x.Opacity ?? 1) : 0);
            case BlinkActorStep x when SideOf(x.Actor) is { } side:
                var half = x.DurationMs / (2d * Math.Max(1, x.Blinks));
                for (var blink = 0; blink < Math.Max(1, x.Blinks); blink++)
                {
                    Opacity(side, at + 2 * blink * half, half, (double)x.MinimumOpacity);
                    Opacity(side, at + (2 * blink + 1) * half, half, 1);
                }

                return at + x.DurationMs;
            case PrepareEntryPoseStep x when SideOf(x.Actor) is { } side:
                Move(side, at, 0, new Point(side == 0 ? -1 : 1, 0) * ((double)x.BackOffset * MoveScale) + new Point(0, (double)x.VerticalOffset * MoveScale), AnimationEasing.Linear);
                return Opacity(side, at, 0, (double)x.Opacity);
            case ResetActorVisualStep x when SideOf(x.Actor) is { } side:
                Move(side, at, 0, default, AnimationEasing.Linear);
                return Opacity(side, at, 0, 1);
            case BurrowActorStep x when SideOf(x.Actor) is { } side:
                Particle(x.SurfaceAssetId, at, x.DurationMs, Feet(side), Feet(side), default, AnimationEasing.Linear, (double)x.SurfaceSizePixels);
                Opacity(side, at, x.DurationMs, 0);
                return Move(side, at, x.DurationMs, offsets[side] + new Point(0, Body / 2), x.Easing);
            case EmergeActorStep x when SideOf(x.Actor) is { } side:
                Particle(x.SurfaceAssetId, at, x.DurationMs, Feet(side), Feet(side), default, AnimationEasing.Linear, (double)x.SurfaceSizePixels);
                Opacity(side, at, x.DurationMs, 1);
                return Move(side, at, x.DurationMs, default, x.Easing);
            case ShakeActorStep x when SideOf(x.Target) is { } side:
                return Shake(side, at, x.DurationMs, (double)x.Amplitude, x.Oscillations);
            case ShakeCameraStep x:
                Shake(0, at, x.DurationMs, (double)x.Magnitude, 4);
                return Shake(1, at, x.DurationMs, (double)x.Magnitude, 4);
            case TintActorStep x when SideOf(x.Target) is { } side:
                return Halo(side, at, x.FadeInMs + x.DurationMs + x.FadeOutMs, x.Color, (double)x.Opacity);
            case FlashStep x:
                return SideOf(x.Target) is { } flashed
                    ? Halo(flashed, at, x.DurationMs, x.Color, (double)x.Opacity)
                    : Flash(at, x.DurationMs, x.Color, (double)x.Opacity);
            case ScreenTintStep x:
                return Flash(at, x.FadeInMs + x.HoldMs + x.FadeOutMs, x.Color, (double)x.Opacity);

            case SpawnProjectileStep x:
                return Particle(x.SpriteKey, at, x.DurationMs, Anchor(x.Origin), Anchor(x.Destination), default, AnimationEasing.CubicEaseOut, (double)x.SizePixels);
            case ArcProjectileStep x:
                return Particle(x.SpriteKey, at, x.DurationMs, Anchor(x.Origin), Anchor(x.Destination),
                    new Point(0, -2 * (double)x.ArcHeight * MoveScale), AnimationEasing.CubicEaseOut, (double)x.SizePixels);
            case ProjectileBarrageStep x:
                return Spray(at, x.Count, x.StaggerDelayMs, x.TravelDurationMs, (index, start) =>
                {
                    var angle = Math.Tau * index / x.Count;
                    var bend = new Point(Math.Cos(angle), Math.Sin(angle)) * ((double)x.Spread * MoveScale);
                    Particle(x.ParticleAssetId ?? x.Color, start, x.TravelDurationMs, Anchor(x.Origin), Anchor(x.Destination), bend, x.Easing, (double)x.SizePixels);
                });
            case ArcProjectileBarrageStep x:
                return Spray(at, x.Count, x.LaunchWindowMs / Math.Max(1d, x.Count - 1), x.TravelDurationMs, (index, start) =>
                {
                    var spread = Sideways(x.Origin, x.Destination) * (Noise(index, (double)x.Seed) * (double)x.Spread * MoveScale);
                    Particle(x.SpriteKey, start, x.TravelDurationMs, Anchor(x.Origin), Anchor(x.Destination) + spread,
                        new Point(0, -2 * (double)x.ArcHeight * MoveScale), x.Easing, (double)x.SizePixels);
                });
            case ProjectileFlockStep x:
                return Spray(at, x.Count, x.LaunchWindowMs / Math.Max(1d, x.Count - 1), x.TravelDurationMs, (index, start) =>
                {
                    var spread = Sideways(x.Origin, x.Destination) * ((double)x.Spread * MoveScale);
                    Particle(x.SpriteKey, start, x.TravelDurationMs, Anchor(x.Origin), Anchor(x.Destination) + spread * Noise(index, (double)x.Seed),
                        spread * (Noise(index + 23, (double)x.Seed) * 0.4), x.Easing, (double)x.SizePixels);
                });
            case BeamStep x:
                return Stream(x.Color, at, x.DurationMs, Anchor(x.Origin), Anchor(x.Destination), (double)x.WidthPixels);
            case TrailStep x:
                return Stream(x.Color, at, x.DurationMs, Anchor(x.Origin), Anchor(x.Destination), (double)x.WidthPixels);
            case ShowSpriteFrameStep x:
                return Still(x.SpriteKey, at, x.DurationMs, x.Target, 76);
            case PlaySpriteAnimationStep x:
                return Still(x.SpriteKey, at, Math.Max(1, x.FrameCount) * Math.Max(1, x.FrameDurationMs), x.Target, 88);
            case ShowTokenOverlayStep x:
                return Still(x.OverlayAssetId, at, x.DurationMs, x.Target, 92);
            case ConvergeSpritePairStep x:
                var axis = (x.Axis == SpritePairAxis.Vertical ? new Point(0, 1) : new Point(1, 0)) * MoveScale;
                foreach (var (asset, direction) in new[] { (x.FirstSpriteKey, axis * -1), (x.SecondSpriteKey, axis) })
                {
                    var open = Anchor(x.Target) + direction * (double)x.OpenOffsetPixels;
                    var closed = Anchor(x.Target) + direction * (double)x.ClosedOffsetPixels;
                    Particle(asset, at, x.DurationMs * 0.45, open, closed, default, AnimationEasing.CubicEaseIn, (double)x.SizePixels);
                    Particle(asset, at + x.DurationMs * 0.45, x.DurationMs * 0.55, closed, closed, default, AnimationEasing.Linear, (double)x.SizePixels);
                }

                return at + x.DurationMs;

            case EmitParticlesStep x:
                return Burst(x.ParticleAssetId, at, x.Count, 0, Math.Max(x.DurationMs, x.ParticleLifetimeMs), x.Origin, (double)x.SpreadRadius, 16);
            case SparkleBurstStep x:
                return Burst(x.Color, at, x.Count, x.StaggerDelayMs, x.DurationMs, x.Target, (double)x.SpreadRadius, (double)x.SizePixels);
            case RisingParticlesStep x:
                return Spray(at, x.Count, x.StaggerDelayMs, x.DurationMs, (index, start) =>
                {
                    var from = Anchor(x.Target) + new Point(Noise(index, 0) * Across(x.Target, (double)x.SpreadX), 10);
                    Particle(x.ParticleAssetId ?? x.Color, start, x.DurationMs, from, from - new Point(0, (double)x.RiseDistance * MoveScale + 10),
                        default, AnimationEasing.CubicEaseOut, (double)x.SizePixels);
                });
            case FallingSpritesStep x:
                return Spray(at, x.Count, x.StaggerDelayMs, x.DurationMs, (index, start) =>
                {
                    var to = Anchor(x.Target) + new Point(Noise(index, 0) * Across(x.Target, (double)x.SpreadX), 0);
                    Particle(x.SpriteKey, start, x.DurationMs, to - new Point(0, (double)x.FallDistance * MoveScale), to, default,
                        AnimationEasing.CubicEaseIn, (double)x.SizePixels);
                });
            case OrbitSpritesStep x:
                var radius = new Point((double)x.RadiusX * MoveScale, (double)x.RadiusY * MoveScale);
                return Particle(x.SpriteKey, at, x.DurationMs, Anchor(x.Target) - new Point(radius.X, 0), Anchor(x.Target) + new Point(radius.X, 0),
                    new Point(0, radius.Y * 2), AnimationEasing.Linear, (double)x.SizePixels);

            // Sound, zoom, scale, rotation and shaders without a fallback leave no trace, but still take their time.
            case ScaleActorStep x:
                return at + x.DurationMs;
            case RotateActorStep x:
                return at + x.DurationMs;
            case ZoomCameraStep x:
                return at + 2 * x.DurationMs;
            case ShaderEffectStep x:
                return at + x.DurationMs;
            default:
                return at;
        }
    }

    private double Move(int side, double at, double duration, Point to, AnimationEasing easing)
    {
        offsets[side] = to;
        return Add(new Stroke('x', side.ToString(CultureInfo.InvariantCulture), at, duration, [Round(to.X), Round(to.Y), Code(easing)]));
    }

    private double Opacity(int side, double at, double duration, double opacity) =>
        Add(new Stroke('o', side.ToString(CultureInfo.InvariantCulture), at, duration, [Percent(opacity)]));

    private double Shake(int side, double at, double duration, double amplitude, int oscillations) =>
        Add(new Stroke('v', side.ToString(CultureInfo.InvariantCulture), at, duration, [Math.Max(2, Round(amplitude * MoveScale)), Math.Max(1, oscillations)]));

    private double Halo(int side, double at, double duration, string color, double opacity) =>
        Add(new Stroke('h', side.ToString(CultureInfo.InvariantCulture), at, duration, [Color(color), Percent(opacity)]));

    private double Flash(double at, double duration, string color, double opacity) =>
        Add(new Stroke('f', "", at, duration, [Color(color), Percent(opacity)]));

    private double Particle(string assetOrColor, double at, double duration, Point from, Point to, Point bend, AnimationEasing easing, double size)
    {
        var side = Round(size * SizeScale);
        side = assetOrColor.StartsWith('#')
            ? Math.Max(SmallestDot, side)
            : ImageSizes.MinBy(x => Math.Abs(x - Math.Max(SmallestImage, side)));
        return Add(new Stroke('p', assetOrColor.StartsWith('#') ? $"#{Color(assetOrColor)}" : assetOrColor, at, duration,
            [Round(from.X), Round(from.Y), Round(to.X), Round(to.Y), Round(bend.X), Round(bend.Y), Code(easing), side]));
    }

    private double Still(string asset, double at, double duration, ActorAnchor target, double size) =>
        Particle(asset, at, duration, Anchor(target), Anchor(target), default, AnimationEasing.Linear, SideOf(target) is null ? SceneWidth / SizeScale : size);

    /// <summary>A line of dots: the band cannot draw a slanted segment.</summary>
    private double Stream(string color, double at, double duration, Point from, Point to, double width)
    {
        const double travel = 300;
        var last = Math.Max(0, duration - travel);
        for (var start = 0d; start <= last; start += travel / Slots)
        {
            Particle(color, at + start, travel, from, to, default, AnimationEasing.Linear, width);
        }

        return at + Math.Max(duration, travel);
    }

    private double Burst(string assetOrColor, double at, int count, double stagger, double duration, ActorAnchor anchor, double radius, double size) =>
        Spray(at, count, stagger, duration, (index, start) =>
        {
            var angle = index * 2.399963229728653;
            var to = Anchor(anchor) + new Point(Math.Cos(angle), Math.Sin(angle)) * (radius * SizeScale);
            Particle(assetOrColor, start, duration, Anchor(anchor), to, default, AnimationEasing.CubicEaseOut, size);
        });

    /// <summary>Launches as many of the particles as the band can move at once, spread over the same time.</summary>
    private static double Spray(double at, int count, double stagger, double duration, Action<int, double> launch)
    {
        count = Math.Clamp(count, 1, 48);
        var window = (count - 1) * Math.Max(0, stagger);
        var visible = Math.Min(count, Slots * (int)Math.Ceiling((window + duration) / Math.Max(TickMilliseconds, duration)));
        for (var i = 0; i < visible; i++)
        {
            var index = visible == 1 ? 0 : (int)Math.Round(i * (count - 1) / (visible - 1d));
            launch(index, at + index * Math.Max(0, stagger));
        }

        return at + window + duration;
    }

    private double Add(Stroke stroke)
    {
        strokes.Add(stroke);
        return stroke.At + stroke.Duration;
    }

    private (int Ticks, string Strokes) Write()
    {
        var text = new StringBuilder();
        var free = new int[Slots];
        var ticks = 0;
        foreach (var stroke in strokes.OrderBy(x => x.At))
        {
            var start = (int)Math.Round(stroke.At / TickMilliseconds);
            var length = stroke.Duration <= 0 ? 0 : Math.Max(1, (int)Math.Round((stroke.At + stroke.Duration) / TickMilliseconds) - start);
            if (stroke.Kind == 'p')
            {
                var slot = Array.FindIndex(free, x => x <= start);
                if (slot < 0)
                {
                    continue;
                }

                free[slot] = start + length;
            }

            ticks = Math.Max(ticks, start + length);
            text.Append(text.Length > 0 ? ";" : "").Append(stroke.Kind)
                .AppendJoin(',', new object[] { stroke.Subject, start, length }.Concat(stroke.Values).Skip(stroke.Kind == 'f' ? 1 : 0));
        }

        return (ticks, text.ToString());
    }

    private int? SideOf(ActorAnchor anchor) => anchor switch
    {
        ActorAnchor.Scene or ActorAnchor.Field => null,
        ActorAnchor.Target or ActorAnchor.TargetFront or ActorAnchor.TargetBack or ActorAnchor.TargetBench or ActorAnchor.TargetCenter => targetSide,
        _ => userSide,
    };

    private Point Anchor(ActorAnchor anchor)
    {
        if (SideOf(anchor) is not { } side)
        {
            return new Point(SceneWidth / 2, SceneHeight / 2);
        }

        var toward = side == 0 ? 1 : -1;
        return Centers[side] + anchor switch
        {
            ActorAnchor.UserFront or ActorAnchor.TargetFront or ActorAnchor.ProjectileOrigin => new Point(Body * 0.35, -Body * 0.2) * toward,
            ActorAnchor.UserBack or ActorAnchor.TargetBack => new Point(-Body * 0.35, Body * 0.2) * toward,
            ActorAnchor.UserBench or ActorAnchor.TargetBench => new Point(-Body * 0.5, Body * 0.25) * toward,
            _ => default,
        };
    }

    private static Point Feet(int side) => Centers[side] + new Point(0, Body * 0.4);

    /// <summary>Horizontal spread: over the whole scene it follows its width, and over a combatant, its size.</summary>
    private double Across(ActorAnchor anchor, double spread) =>
        spread * (SideOf(anchor) is null ? SceneWidth / FullSceneWidth : SizeScale);

    private static Point Forward(int side) => (Centers[1 - side] - Centers[side]).Unit;

    private Point Sideways(ActorAnchor from, ActorAnchor to)
    {
        var direction = (Anchor(to) - Anchor(from)).Unit;
        return new Point(-direction.Y, direction.X);
    }

    private static double Noise(int index, double seed)
    {
        var value = Math.Sin((index + 1) * 12.9898 + seed * 78.233) * 43758.5453;
        return (value - Math.Floor(value)) * 2 - 1;
    }

    private static int Code(AnimationEasing easing) => easing switch
    {
        AnimationEasing.CubicEaseIn => 1,
        AnimationEasing.CubicEaseOut => 2,
        _ => 0,
    };

    private static int Round(double value) => (int)Math.Round(value);

    private static int Percent(double value) => Round(Math.Clamp(value, 0, 1) * 100);

    /// <summary>Six digits; packs may put the opacity first in eight.</summary>
    private static string Color(string value)
    {
        var digits = value.TrimStart('#');
        return digits.Length >= 6 ? digits[^6..] : "FFFFFF";
    }

    private sealed record Stroke(char Kind, string Subject, double At, double Duration, object[] Values);

    private readonly record struct Point(double X, double Y)
    {
        public Point Unit => Math.Sqrt(X * X + Y * Y) is var length and > 0.001 ? new Point(X / length, Y / length) : default;

        public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);

        public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);

        public static Point operator *(Point a, double k) => new(a.X * k, a.Y * k);
    }
}
