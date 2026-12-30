using System.Text;
using System.Text.Json.Nodes;
using Spritefury.Arena.Game.Packs;
using Spritefury.Arena.Game.Tower;
using Spritefury.Band;

namespace Spritefury.Band.Tests;

public sealed class BandGameTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"spritefury-arena-band-{Guid.NewGuid():N}");

    public BandGameTests()
    {
        var weak = """ "stats": { "hp": 20, "attack": 1, "defense": 0, "speed": 2 }, "techniqueIds": [ "jab" ]""";
        var strong = """ "stats": { "hp": 100, "attack": 120, "defense": 50, "speed": 30 }, "techniqueIds": [ "jab" ]""";
        Directory.CreateDirectory(Pack);
        var crowd = string.Join(",", Enumerable.Range(1, 10).Select(i =>
            $$"""{ "id": "extra-{{i}}", "displayName": "Extra {{i}}", "affinityIds": [ "neutral" ], {{weak}} }"""));
        File.WriteAllText(Path.Combine(Pack, "pack.json"), $$"""
        {
          "id": "arena-band",
          "ruleset": {
            "id": "arena-band",
            "statSchema": {
              "health": "hp",
              "action": "speed",
              "offenseByCategory": { "default": "attack" },
              "defenseByCategory": { "default": "defense" }
            },
            "damageModel": { "kind": "powerPlusStatDelta", "criticalMultiplier": 1.5 },
            "affinities": [ { "id": "neutral" } ],
            "techniques": [
              { "id": "jab", "displayName": "Golpe \"ñ\"", "affinityId": "neutral", "categoryId": "physical", "power": 20, "accuracy": 100 }
            ],
            "combatants": [
              { "id": "a", "displayName": "Ana", "affinityIds": [ "neutral" ], {{strong}} },
              { "id": "b", "displayName": "Blas", "affinityIds": [ "neutral" ], {{strong}} },
              { "id": "c", "displayName": "Cleo", "affinityIds": [ "neutral" ], {{strong}} },
              { "id": "d", "displayName": "Dora", "affinityIds": [ "neutral" ], {{weak}} },
              { "id": "e", "displayName": "Eloy", "affinityIds": [ "neutral" ], {{weak}} },
              { "id": "f", "displayName": "Fina", "affinityIds": [ "neutral" ], {{weak}} },
              {{crowd}}
            ]
          },
          "presentation": {
            "animations": [
              { "id": "jab", "root": { "kind": "flash", "target": "target", "color": "#112233", "durationMs": 200 } }
            ]
          }
        }
        """);
    }

    private string Pack => Path.Combine(root, "pack");

    [Fact]
    public void Quick_battle_is_played_from_the_team_choice_to_the_rematch()
    {
        var band = new Band(Open());
        StartQuickBattle(band);

        Assert.Equal("a", (string?)band.Screen["p"]![0]);
        band.Fight();

        Assert.Equal("¡Has ganado!", (string?)band.Screen["t"]);
        band.Choose("Continuar");
        band.Choose("Revancha");
        Assert.Equal("a", (string?)band.Screen["p"]![0]);
        Assert.Equal(100, (int?)band.Screen["p"]![3]);
    }

    [Fact]
    public void Switching_sends_out_the_chosen_combatant()
    {
        var band = new Band(Open());
        StartQuickBattle(band);

        band.Choose("Equipo");
        band.Choose("Blas");

        Assert.Equal("b", (string?)band.Screen["p"]![0]);
        Assert.Contains(band.Events, x => (string?)x[0] == "s" && (int?)x[1] == 0 && (string?)x[2]![0] == "b");
    }

    [Fact]
    public void A_combatant_beyond_the_first_page_can_be_searched_and_picked()
    {
        var band = new Band(Open());
        band.Choose("Batalla rápida");
        band.Choose("3 vs 3 · mi equipo");

        band.Choose("Buscar");
        Assert.Equal("k", (string?)band.Screen["v"]);
        band.Choose("Extra 10");
        band.Choose("Ana");
        band.Choose("Blas");
        band.Choose("¡Empezar!");

        Assert.Equal("extra-10", (string?)band.Screen["p"]![0]);
    }

    [Fact]
    public void Leaving_the_search_returns_to_the_same_page()
    {
        var band = new Band(Open());
        band.Choose("Combatientes");
        band.Choose("Ver más");
        var page = band.Screen["l"]!.ToJsonString();

        band.Choose("Buscar");
        band.Send((int)band.Screen["r"]!, -1);

        Assert.Equal(page, band.Screen["l"]!.ToJsonString());
    }

    [Fact]
    public void A_turn_carries_the_choreography_its_pack_gives_to_the_technique()
    {
        var band = new Band(Open());
        StartQuickBattle(band);

        band.Choose("Golpe \"ñ\"");

        Assert.Contains(band.Events, x => (string?)x[0] == "c" && ((string)x[2]!).Contains("112233"));
    }

    [Fact]
    public void Tower_victory_is_paid_and_survives_reopening_the_game()
    {
        var band = new Band(Open());
        StartTowerRun(band);

        band.Choose("Combatir");
        band.Fight();
        band.Choose("Continuar");
        Assert.Equal("Victoria", (string?)band.Screen["t"]);

        var reopened = new Band(Open());
        reopened.Choose("Torre de Batalla");
        reopened.Choose("Partida 1");

        Assert.Contains("Combate 2/3", reopened.Detail("Combatir"));
        Assert.Equal("5 monedas", reopened.Detail("Tienda"));
    }

    [Fact]
    public void Leaving_a_tower_battle_counts_as_a_forfeit()
    {
        var band = new Band(Open());
        StartTowerRun(band);

        band.Choose("Combatir");
        band.Choose("Más");
        band.Choose("Abandonar");
        band.Choose("Sí, abandonar");

        Assert.Equal("Retirada", (string?)band.Screen["t"]);
    }

    [Fact]
    public void Deleting_a_run_needs_confirmation()
    {
        var band = new Band(Open());
        StartTowerRun(band);

        band.Choose("Borrar partida");
        band.Choose("Conservarla");
        Assert.Equal("Planta 1/20", (string?)band.Screen["t"]);
        band.Choose("Borrar partida");
        band.Choose("Sí, borrar");

        Assert.Equal("Sin partidas", (string?)band.Screen["s"]);
    }

    [Fact]
    public void Repeating_a_request_repeats_the_reply_without_playing_again()
    {
        var game = Open();
        var channel = new BandChannel(game);
        const string request = """{"id":"1000000001","r":1,"a":0}""";

        var first = channel.Handle(request);
        var second = channel.Handle(request);

        Assert.Equal(first, second);
        Assert.Equal(2, game.Revision);
    }

    [Fact]
    public void A_late_touch_gets_the_current_screen_instead_of_choosing_on_it()
    {
        var band = new Band(Open());
        band.Choose("Batalla rápida");
        var current = band.Screen;

        band.Send(revision: 1, position: 1);

        Assert.Equal(current.ToJsonString(), band.Screen.ToJsonString());
    }

    [Fact]
    public void Rejoining_a_battle_does_not_replay_its_last_turn()
    {
        var band = new Band(Open());
        StartQuickBattle(band);
        band.Choose("Golpe \"ñ\"");
        Assert.NotEmpty(band.Events);

        band.Send(revision: -1, position: -2);

        Assert.Equal("b", (string?)band.Screen["v"]);
        Assert.Empty(band.Events);
    }

    [Theory]
    [InlineData("""{"r":1,"a":0}""")]
    [InlineData("""{"id":"1000000009","n":1}""")]
    [InlineData("[]")]
    public void Requests_that_belong_to_no_screen_get_no_reply(string request) =>
        Assert.Null(new BandChannel(Open()).Handle(request));

    public void Dispose() => Directory.Delete(root, recursive: true);

    private BandGame Open() => new(new PackLoadService().Load(Pack), Pack, new TowerSaveStore(Path.Combine(root, "saves")), new Random(3));

    private static void StartQuickBattle(Band band)
    {
        band.Choose("Batalla rápida");
        band.Choose("3 vs 3 · mi equipo");
        PickTeam(band);
    }

    private static void StartTowerRun(Band band)
    {
        band.Choose("Torre de Batalla");
        band.Choose("Partida nueva");
        band.Choose("Normal");
        PickTeam(band);
    }

    private static void PickTeam(Band band)
    {
        band.Choose("Ana");
        band.Choose("Blas");
        band.Choose("Cleo");
        band.Choose("¡Empezar!");
    }

    /// <summary>Stands for the band: joins the parts of each reply and touches rows by their text.</summary>
    private sealed class Band
    {
        private const int LongestBandMessage = 512;
        private readonly BandChannel channel;
        private long id = 1_000_000_000;

        public Band(BandGame game)
        {
            channel = new BandChannel(game);
            Screen = Send(-1, -2);
        }

        public JsonObject Screen { get; private set; }

        public JsonArray[] Events => Screen["e"]!.AsArray().Cast<JsonArray>().ToArray();

        private string[] Labels => Screen["l"]!.AsArray().Select(x => (string)x![0]!).ToArray();

        public string Detail(string label) => (string)Screen["l"]![Array.IndexOf(Labels, label)]![(string?)Screen["v"] == "m" ? 1 : 2]!;

        public void Choose(string label)
        {
            Assert.Contains(label, Labels);
            Send((int)Screen["r"]!, Array.IndexOf(Labels, label));
        }

        public void Fight()
        {
            for (var turn = 0; turn < 50 && !Labels.Contains("Continuar"); turn++)
            {
                Send((int)Screen["r"]!, 0);
            }
        }

        public JsonObject Send(int revision, int position)
        {
            var request = (++id).ToString();
            var text = new StringBuilder();
            var parts = 1;
            for (var part = 0; part < parts; part++)
            {
                var reply = channel.Handle(part == 0
                    ? $$"""{"id":"{{request}}","r":{{revision}},"a":{{position}}}"""
                    : $$"""{"id":"{{request}}","n":{{part}}}""")!;
                Assert.InRange(Encoding.UTF8.GetByteCount(reply), 1, LongestBandMessage);
                var json = JsonNode.Parse(reply)!;
                parts = (int)json["k"]!;
                text.Append((string)json["d"]!);
            }

            return Screen = JsonNode.Parse(text.ToString())!.AsObject();
        }
    }
}
