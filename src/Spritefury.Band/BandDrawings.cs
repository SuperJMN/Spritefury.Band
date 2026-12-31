using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Spritefury.Arena.Game.Packs;

namespace Spritefury.Band;

/// <summary>
/// Sends the drawings of the pack when the band asks for them, already fitted to its screen. <c>{id,d,o,v}</c> asks for <c>v</c>
/// messages of drawing <c>d</c> from its byte <c>o</c>. Each one is <c>{id,n,t,d}</c>: number, total bytes of the drawing and
/// its next bytes in base64. A total of zero means that the pack has no such drawing.
/// </summary>
/// <remarks>
/// Drawings: <c>f:</c>combatant seen from the front, <c>b:</c>from behind, <c>i:</c>its icon, <c>g:</c>background,
/// <c>x40:</c>effect of 40 pixels and <c>q:</c>screen, which has no images and names what that screen will need next.
/// The bytes are a line of JSON and then the PNG images one after another. The line has the size <c>w</c> and <c>h</c>, the
/// bytes of each image <c>l</c> and, for combatants, the loop <c>s</c> as pairs of pose and milliseconds.
/// </remarks>
public sealed class BandDrawings
{
    /// <summary>A multiple of three, so that only the last message is padded. With its envelope it stays under the 1024 bytes SuppaBand carries.</summary>
    public const int MessageBytes = 690;
    private const int MaxMessages = 32;
    private const int IconSide = 48;
    private const int SceneWidth = 212;
    private const int SceneHeight = 286;
    private const int EffectFrames = 8;

    /// <summary>Changes when the same pack would give different drawings, so that the band drops the ones it keeps.</summary>
    private const string Format = "1";

    // Without it every + of the base64 text takes six characters.
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly string[] Images = ["sprite", "animatedSprite", "spriteSheetAnimation", "icon"];
    private static readonly double[] Enlargements = [2, 1.75, 1.5, 1.25, 1];

    private readonly LoadedPackSession session;
    private readonly BandGame game;
    private readonly Dictionary<string, string> portraits;
    private readonly ConcurrentDictionary<string, Lazy<byte[]>> ready = new(StringComparer.Ordinal);

    public BandDrawings(LoadedPackSession session, BandGame game)
    {
        this.session = session;
        this.game = game;
        portraits = session.Pack.Ruleset.CombatantArchetypes
            .Where(x => !string.IsNullOrWhiteSpace(x.PortraitAssetId))
            .ToDictionary(x => x.Id, x => x.PortraitAssetId!, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Combatants whose pack declares an icon.</summary>
    public static IReadOnlySet<string> WithIcon(LoadedPackSession session) => session.Pack.Ruleset.CombatantArchetypes
        .Where(x => x.PortraitAssetId is { } portrait && session.Assets.ContainsKey($"{Root(portrait)}-icon"))
        .Select(x => x.Id)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Identifies the drawings of a pack by their content.</summary>
    public static string Fingerprint(LoadedPackSession session)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(Format));
        foreach (var asset in session.Assets.Values.Where(x => (x.Kind == "background" || Images.Contains(x.Kind)) && File.Exists(x.SourcePath)).OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes($"\n{asset.Id}\n"));
            hash.AppendData(File.ReadAllBytes(asset.SourcePath));
            var sheet = Path.ChangeExtension(asset.SourcePath, ".json");
            if (File.Exists(sheet))
            {
                hash.AppendData(File.ReadAllBytes(sheet));
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..8];
    }

    public static bool IsFor(string message) => JsonNode.Parse(message) is JsonObject request && request.ContainsKey("d");

    public IReadOnlyList<string> Handle(string message)
    {
        if (JsonNode.Parse(message) is not JsonObject request
            || (string?)request["id"] is not { Length: >= 1 and <= 20 } id
            || (string?)request["d"] is not { } name)
        {
            return [];
        }

        var bytes = Find(name);
        if (bytes.Length == 0)
        {
            return [Reply(id, 0, 0, "")];
        }

        var from = Math.Max(0, (int?)request["o"] ?? 0);
        return Enumerable.Range(0, Math.Clamp((int?)request["v"] ?? 1, 1, MaxMessages))
            .Select(i => (Number: i, Start: from + (i * MessageBytes)))
            .TakeWhile(x => x.Start < bytes.Length)
            .Select(x => Reply(id, x.Number, bytes.Length, Convert.ToBase64String(bytes, x.Start, Math.Min(MessageBytes, bytes.Length - x.Start))))
            .ToArray();
    }

    private byte[] Find(string name)
    {
        var (kind, subject) = name.Split(':', 2) is [var a, var b] ? (a, b) : ("", name);
        return kind == "q"
            ? Pack(new JsonObject { ["l"] = new JsonArray(), ["q"] = new JsonArray(Ahead(subject).Select(x => (JsonNode)x).ToArray()) }, [])
            : ready.GetOrAdd(name, _ => new Lazy<byte[]>(() => Draw(kind, subject))).Value;
    }

    private IEnumerable<string> Ahead(string revision)
    {
        var (current, screen) = (game.Revision, game.Screen);
        return revision == current.ToString() ? screen.Ahead().Distinct() : [];
    }

    private byte[] Draw(string kind, string subject)
    {
        try
        {
            return kind switch
            {
                "f" => Combatant(subject, "front", 150, 110),
                "b" => Combatant(subject, "back", 124, 112),
                "i" when Portrait(subject) is { } root && Image($"{root}-icon") is { } path => Still(Trimmed(path).Fit(IconSide)),
                "g" when session.Assets.GetValueOrDefault(subject) is { Kind: "background" } asset => Background(asset.SourcePath),
                ['x', .. var size] when int.TryParse(size, out var side) && BandChoreography.ImageSizes.Contains(side) && Image(subject) is { } path => Effect(path, side),
                _ => [],
            };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or FormatException)
        {
            // A broken image is one that is not seen, like a missing one.
            return [];
        }
    }

    private byte[] Combatant(string id, string side, int maxWidth, int maxHeight)
    {
        if (Portrait(id) is not { } root
            || new[] { $"{root}-{side}-anim-sheet", $"{root}-{side}-anim", $"{root}-{side}", portraits[id] }.Select(Image).FirstOrDefault(x => x is not null) is not { } path)
        {
            return [];
        }

        var poses = new List<BandPicture>();
        var known = new Dictionary<string, int>();
        var loop = new List<int>();
        foreach (var (frame, milliseconds) in BandPicture.Read(path))
        {
            var key = Convert.ToHexString(SHA256.HashData(frame.Pixels));
            if (!known.TryGetValue(key, out var pose))
            {
                known[key] = pose = poses.Count;
                poses.Add(frame);
            }

            if (loop.Count > 0 && loop[^2] == pose)
            {
                loop[^1] += milliseconds;
            }
            else
            {
                loop.AddRange([pose, milliseconds]);
            }
        }

        var (x, y, width, height) = BandPicture.Bounds(poses);
        var factor = Enlargements.FirstOrDefault(k => width * k <= maxWidth && height * k <= maxHeight, Math.Min((double)maxWidth / width, (double)maxHeight / height));
        var (finalWidth, finalHeight) = ((int)Math.Round(width * factor), (int)Math.Round(height * factor));
        return Pack(finalWidth, finalHeight, poses.Select(p => p.Crop(x, y, width, height).Resize(finalWidth, finalHeight)), loop);
    }

    private static byte[] Background(string path)
    {
        var image = BandPicture.Read(path)[0].Picture;
        const int width = SceneWidth / 2;
        const int height = SceneHeight / 2;
        var scaled = image.Resize(Math.Max(width, (int)Math.Round(image.Width * (double)height / image.Height)), height);
        return Still(scaled.Crop((scaled.Width - width) / 2, 0, width, height).Shade(0.75, 24).Resize(SceneWidth, SceneHeight));
    }

    private static byte[] Effect(string path, int side)
    {
        var frames = BandPicture.Read(path);
        var count = Math.Min(frames.Count, EffectFrames);
        var chosen = Enumerable.Range(0, count).Select(i => frames[i * frames.Count / count].Picture).ToArray();
        var (x, y, width, height) = BandPicture.Bounds(chosen);
        return Pack(side, side, chosen.Select(p => p.Crop(x, y, width, height).Fit(side)));
    }

    private static BandPicture Trimmed(string path)
    {
        var image = BandPicture.Read(path)[0].Picture;
        var (x, y, width, height) = BandPicture.Bounds([image]);
        return image.Crop(x, y, width, height);
    }

    private static byte[] Still(BandPicture picture) => Pack(picture.Width, picture.Height, [picture]);

    private static byte[] Pack(int width, int height, IEnumerable<BandPicture> pictures, IReadOnlyList<int>? loop = null)
    {
        var images = pictures.AsParallel().AsOrdered().Select(x => x.ToPng()).ToArray();
        var line = new JsonObject { ["w"] = width, ["h"] = height, ["l"] = new JsonArray(images.Select(x => (JsonNode)x.Length).ToArray()) };
        if (loop is not null)
        {
            line["s"] = new JsonArray(loop.Select(x => (JsonNode)x).ToArray());
        }

        return Pack(line, images);
    }

    private static byte[] Pack(JsonObject line, IEnumerable<byte[]> images) =>
        [.. Encoding.ASCII.GetBytes(line.ToJsonString()), (byte)'\n', .. images.SelectMany(x => x)];

    /// <summary>What the names of the drawings of a combatant start with.</summary>
    private string? Portrait(string id) => portraits.TryGetValue(id, out var portrait) ? Root(portrait) : null;

    private static string Root(string portrait) =>
        portrait[..^(new[] { "-front", "-back" }.FirstOrDefault(portrait.EndsWith) ?? "").Length];

    private string? Image(string id) =>
        session.Assets.GetValueOrDefault(id) is { } asset && File.Exists(asset.SourcePath)
        && Path.GetExtension(asset.SourcePath).ToLowerInvariant() is ".png" or ".gif" or ".webp" or ".jpg"
            ? session.Assets[id].SourcePath
            : null;

    private static string Reply(string id, int number, int total, string text) =>
        new JsonObject { ["id"] = id, ["n"] = number, ["t"] = total, ["d"] = text }.ToJsonString(Json);
}
