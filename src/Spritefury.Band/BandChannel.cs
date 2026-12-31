using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Spritefury.Band;

/// <summary>
/// Speaks with the band through messages of a few hundred bytes. A request <c>{id,r,a}</c> chooses position <c>a</c> of screen
/// <c>r</c> and <c>{id,n}</c> asks for part <c>n</c> of its reply. Replies are <c>{id,n,k,d}</c>: text <c>d</c>, part <c>n</c>
/// of <c>k</c>. Repeating a request repeats its reply without playing it twice.
/// </summary>
public sealed class BandChannel(BandGame game, string drawings = "")
{
    private const int PartBytes = 420;
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private string lastId = "";
    private IReadOnlyList<string> parts = [];

    public string? Handle(string message)
    {
        if (JsonNode.Parse(message) is not JsonObject request || (string?)request["id"] is not { Length: >= 1 and <= 20 } id)
        {
            return null;
        }

        var part = 0;
        if (request["n"] is { } asked)
        {
            part = (int)asked;
            if (id != lastId)
            {
                return null;
            }
        }
        else if (id != lastId)
        {
            // The screen the band last drew. A band that has just been opened knows none.
            var known = (int?)request["r"] ?? -1;
            game.Choose(known, (int?)request["a"] ?? -2);
            var screen = game.Screen.ToJson();
            if (game.Revision != known + 1 && screen.ContainsKey("e"))
            {
                // Rejoining a battle: what already happened is not played again.
                screen["e"] = new JsonArray();
            }

            screen["r"] = game.Revision;
            // Which drawings the band has to use: it keeps those of each pack apart.
            screen["h"] = drawings;
            parts = Split(screen.ToJsonString(Json));
            lastId = id;
        }

        return part < 0 || part >= parts.Count
            ? null
            : new JsonObject { ["id"] = id, ["n"] = part, ["k"] = parts.Count, ["d"] = parts[part] }.ToJsonString(Json);
    }

    private static List<string> Split(string text)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var size = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            // Quotes and backslashes are escaped again inside the reply.
            var cost = rune.Value is '"' or '\\' ? 2 : rune.Utf8SequenceLength;
            if (size + cost > PartBytes)
            {
                result.Add(current.ToString());
                current.Clear();
                size = 0;
            }

            current.Append(rune.ToString());
            size += cost;
        }

        result.Add(current.ToString());
        return result;
    }
}
