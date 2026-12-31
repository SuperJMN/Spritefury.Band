using System.Text;
using System.Text.Json.Nodes;
using SkiaSharp;
using Spritefury.Arena.Game.Packs;
using Spritefury.Arena.Game.Tower;

namespace Spritefury.Band.Tests;

public sealed class BandDrawingsTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"spritefury-arena-band-{Guid.NewGuid():N}");

    public BandDrawingsTests()
    {
        Directory.CreateDirectory(Pack);
        File.WriteAllText(Path.Combine(Pack, "pack.json"), """
        {
          "id": "arena-band",
          "ruleset": {
            "id": "arena-band",
            "statSchema": { "health": "hp", "action": "speed", "offenseByCategory": { "default": "attack" }, "defenseByCategory": { "default": "defense" } },
            "damageModel": { "kind": "powerPlusStatDelta", "criticalMultiplier": 1.5 },
            "affinities": [ { "id": "neutral" } ],
            "techniques": [ { "id": "jab", "displayName": "Golpe", "affinityId": "neutral", "categoryId": "physical", "power": 1, "accuracy": 100 } ],
            "combatants": [
              { "id": "a", "displayName": "Ana", "portraitAssetId": "ana-front", "affinityIds": [ "neutral" ], "stats": { "hp": 90, "attack": 1, "defense": 0, "speed": 2 }, "techniqueIds": [ "jab" ] },
              { "id": "b", "displayName": "Blas", "affinityIds": [ "neutral" ], "stats": { "hp": 90, "attack": 1, "defense": 0, "speed": 2 }, "techniqueIds": [ "jab" ] },
              { "id": "c", "displayName": "Cleo", "affinityIds": [ "neutral" ], "stats": { "hp": 90, "attack": 1, "defense": 0, "speed": 2 }, "techniqueIds": [ "jab" ] },
              { "id": "d", "displayName": "Dora", "affinityIds": [ "neutral" ], "stats": { "hp": 90, "attack": 1, "defense": 0, "speed": 2 }, "techniqueIds": [ "jab" ] },
              { "id": "e", "displayName": "Eloy", "affinityIds": [ "neutral" ], "stats": { "hp": 90, "attack": 1, "defense": 0, "speed": 2 }, "techniqueIds": [ "jab" ] },
              { "id": "f", "displayName": "Fina", "affinityIds": [ "neutral" ], "stats": { "hp": 90, "attack": 1, "defense": 0, "speed": 2 }, "techniqueIds": [ "jab" ] }
            ]
          },
          "presentation": {
            "assets": [
              { "id": "ana-front", "kind": "sprite", "path": "front.png" },
              { "id": "ana-front-anim-sheet", "kind": "spriteSheetAnimation", "path": "front-anim.png" },
              { "id": "ana-icon", "kind": "icon", "path": "front.png" },
              { "id": "spark", "kind": "sprite", "path": "front.png" },
              { "id": "broken", "kind": "sprite", "path": "broken.png" }
            ],
            "animations": [
              { "id": "jab", "root": { "kind": "spawnProjectile", "spriteKey": "spark", "origin": "user", "destination": "target", "durationMs": 200, "sizePixels": 50 } }
            ]
          }
        }
        """);
        // Two poses of ten by ten in a sheet of three frames: the first one comes back at the end.
        Paint("front-anim.png", 30, (0, SKColors.Red), (10, SKColors.Blue), (20, SKColors.Red));
        File.WriteAllText(Path.Combine(Pack, "front-anim.json"),
            """{ "frameWidth": 10, "frameHeight": 10, "columns": 3, "frameCount": 3, "defaultDurationMs": 80, "durationOverrides": { "1": 200 } }""");
        Paint("front.png", 10, (0, SKColors.Lime));
        File.WriteAllText(Path.Combine(Pack, "broken.png"), "no es una imagen");
    }

    private string Pack => Path.Combine(root, "pack");

    [Fact]
    public void A_combatant_brings_each_pose_once_and_the_loop_of_its_pack()
    {
        var (line, images) = Ask("f:a");

        Assert.Equal([0, 80, 1, 200, 0, 80], line["s"]!.AsArray().Select(x => (int)x!));
        Assert.Equal([SKColors.Red, SKColors.Blue], images.Select(x => x.GetPixel(x.Width / 2, x.Height / 2)));
        // Only its visible part, of six by six, and twice as big.
        Assert.All(images, x => Assert.Equal((12, 12, (int)line["w"]!, (int)line["h"]!), (x.Width, x.Height, 12, 12)));
    }

    [Fact]
    public void An_effect_fills_the_size_it_is_asked_for()
    {
        var (_, images) = Ask("x40:spark");

        var image = Assert.Single(images);
        Assert.Equal((40, 40), (image.Width, image.Height));
        Assert.Equal(SKColors.Lime, image.GetPixel(20, 20));
        Assert.Equal(0, image.GetPixel(0, 0).Alpha);
    }

    [Theory]
    [InlineData("f:b")]
    [InlineData("i:nobody")]
    [InlineData("x40:broken")]
    [InlineData("x41:spark")]
    [InlineData("g:spark")]
    [InlineData("")]
    public void What_the_pack_cannot_draw_is_empty(string drawing)
    {
        var reply = Assert.Single(Open().Drawings.Handle(Request(drawing)));

        Assert.Equal(0, (int)JsonNode.Parse(reply)!["t"]!);
    }

    [Fact]
    public void Only_combatants_with_an_icon_leave_room_for_it()
    {
        var game = Open().Game;
        game.Choose(game.Revision, 2);

        var icons = game.Screen.ToJson()["l"]!.AsArray().Select(x => (string)x![2]!);

        Assert.Equal(["a", "", "", "", "", ""], icons);
    }

    [Fact]
    public void A_battle_announces_its_effects_and_the_reserves_of_both_sides()
    {
        var (game, drawings) = Open();
        game.Choose(game.Revision, 0);
        game.Choose(game.Revision, 1);
        var screen = game.Screen.ToJson();

        var ahead = Ask($"q:{game.Revision}", drawings).Line["q"]!.AsArray().Select(x => (string)x!).ToArray();

        Assert.Equal("x40:spark", ahead[0]);
        Assert.Equal(["b:", "b:", "f:", "f:"], ahead[1..].Select(x => x[..2]));
        Assert.DoesNotContain($"b:{(string)screen["p"]![0]!}", ahead);
        Assert.DoesNotContain($"f:{(string)screen["f"]![0]!}", ahead);
    }

    [Fact]
    public void Another_image_is_another_pack_for_the_band()
    {
        var before = BandDrawings.Fingerprint(new PackLoadService().Load(Pack));
        Assert.Equal(before, BandDrawings.Fingerprint(new PackLoadService().Load(Pack)));

        Paint("front.png", 10, (0, SKColors.Yellow));

        Assert.NotEqual(before, BandDrawings.Fingerprint(new PackLoadService().Load(Pack)));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static string Request(string drawing, int from = 0) =>
        new JsonObject { ["id"] = "d1", ["d"] = drawing, ["o"] = from, ["v"] = 2 }.ToJsonString();

    private (BandGame Game, BandDrawings Drawings) Open()
    {
        var session = new PackLoadService().Load(Pack);
        var game = new BandGame(session, Pack, new TowerSaveStore(Path.Combine(root, "saves")), new Random(3));
        return (game, new BandDrawings(session, game));
    }

    private (JsonObject Line, SKBitmap[] Images) Ask(string drawing) => Ask(drawing, Open().Drawings);

    /// <summary>Stands for the band: joins the messages and takes the images apart.</summary>
    private static (JsonObject Line, SKBitmap[] Images) Ask(string drawing, BandDrawings drawings)
    {
        const int longestMessage = 1024;
        var bytes = new List<byte>();
        for (var total = 1; bytes.Count < total;)
        {
            foreach (var reply in drawings.Handle(Request(drawing, bytes.Count)))
            {
                Assert.InRange(Encoding.UTF8.GetByteCount(reply), 1, longestMessage);
                total = (int)JsonNode.Parse(reply)!["t"]!;
                bytes.AddRange(Convert.FromBase64String((string)JsonNode.Parse(reply)!["d"]!));
            }
        }

        var end = bytes.IndexOf((byte)'\n');
        var line = JsonNode.Parse(Encoding.ASCII.GetString(bytes.ToArray(), 0, end))!.AsObject();
        var at = end + 1;
        var images = line["l"]!.AsArray().Select(x =>
        {
            at += (int)x!;
            return SKBitmap.Decode(bytes.ToArray()[(at - (int)x!)..at]);
        }).ToArray();
        Assert.Equal(bytes.Count, at);
        return (line, images);
    }

    /// <summary>Squares of six pixels, two away from the edges of each cell of ten.</summary>
    private void Paint(string name, int width, params (int X, SKColor Colour)[] cells)
    {
        using var bitmap = new SKBitmap(width, 10);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        foreach (var (x, colour) in cells)
        {
            using var paint = new SKPaint { Color = colour };
            canvas.DrawRect(x + 2, 2, 6, 6, paint);
        }

        using var file = File.Create(Path.Combine(Pack, name));
        bitmap.Encode(file, SKEncodedImageFormat.Png, 100);
    }
}
