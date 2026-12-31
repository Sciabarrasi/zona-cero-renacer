using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ZonaCero.Sim.Saving;

public static class SaveSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase), new PackedDoublesConverter() },
    };

    /// <summary>
    /// Conversions from an old format to the next one. Key = format it starts from. There is none from 1, the prototype:
    /// its small map, its materials and the size of its buildings no longer exist.
    /// </summary>
    private static readonly Dictionary<int, Action<JsonObject>> Migrations = new()
    {
        [2] = FromFormat2,
        // Everyone used to start with ten people. Their shelter and their generator stay where they are.
        [3] = root => root["difficulty"] = "easy",
        [4] = FromFormat4,
        // Before the tutorial and the alarm. The missions done stay done.
        [5] = root => (root["tutorial"], root["alarm"], root["alarmServed"]) = (false, "none", false),
        [6] = FromFormat6,
        [7] = FromFormat7,
        [8] = FromFormat8,
        // Those maps stay as they were, without rivers, swamps or buried drums. Their mines get their vein when they are restored.
        [9] = root => (root["water"], root["drums"]) = (Convert.ToBase64String(new byte[(int)root["width"]! * (int)root["height"]!]), new JsonArray()),
    };

    /// <summary>The oxygen pump used to be a mission. The bases that already stood without it do not go back to the tutorial.</summary>
    private static void FromFormat8(JsonObject root)
    {
        var done = root["completedObjectives"]!.AsArray();
        string[] essential = ["secure_power", "secure_water", "secure_food", "build_housing", "build_workshop", "build_pad"];
        var ids = done.Select(o => (string)o!).ToHashSet();
        if (essential.All(ids.Contains) && !ids.Contains("secure_oxygen")) done.Add("secure_oxygen");
    }

    /// <summary>
    /// Mines used to be part of the map, and had to be found. Those of these games stay open where they are, each with its
    /// post if it had one. Malnutrition used to take 45 minutes without meat: everyone who is well starts to count again.
    /// </summary>
    private static void FromFormat7(JsonObject root)
    {
        const double reach = 4;
        const int startX = 58, startY = 62, measured = 1;
        var buildings = root["buildings"]!.AsArray().OfType<JsonObject>().ToList();
        var mines = buildings.Where(b => (string)b["def"]! == "mine").ToList();
        var width = (int)root["width"]!;
        var flags = Convert.FromBase64String((string)root["flags"]!);
        foreach (var mine in mines)
        {
            var (x, y, side) = ((int)mine["x"]!, (int)mine["y"]!, (int)mine["width"]!);
            double dx = startX - x - 1, dy = startY - y - 1;
            mine["builtSeconds"] = 1e6;
            // They looked at the camp.
            mine["turn"] = Math.Abs(dx) > Math.Abs(dy) ? dx < 0 ? 1 : 3 : dy < 0 ? 2 : 0;
            for (var i = 0; i < side * side; i++) flags[(y + i / side) * width + x + i % side] |= measured;
        }
        root["flags"] = Convert.ToBase64String(flags);
        foreach (var post in buildings.Where(b => (string)b["def"]! == "miner_post"))
            post["mine"] = mines.Where(m => Gap(post, m) <= reach + 0.01).MinBy(m => Gap(post, m)) is { } mine ? (int)mine["id"]! : -1;
        foreach (var c in root["colonists"]!.AsArray().OfType<JsonObject>())
            if ((string)c["illness"]! != "malnutrition") c["protein"] = 1;

        static double Gap(JsonObject a, JsonObject b) => Colony.CableSystem.Gap(
            (int)a["x"]!, (int)a["y"]!, (int)a["width"]!, (int)a["height"]!, (int)b["x"]!, (int)b["y"]!, (int)b["width"]!, (int)b["height"]!);
    }

    /// <summary>
    /// Before the State and its points. What was already achieved is recognised as soon as the game goes on. Pads could be
    /// marked for supplies, but there were none: they all take them now.
    /// </summary>
    private static void FromFormat6(JsonObject root)
    {
        (root["statePoints"], root["completedMilestones"], root["blueprints"]) = (0, new JsonArray(), new JsonArray());
        (root["order"], root["orderSize"], root["supplyIn"], root["supplyCooldown"]) = (new JsonObject(), 0, -1, 0);
        (root["cargo"], root["cargoPrice"]) = (new JsonObject(), 0);
        root["stats"]!["supplyFlights"] = 0;
        foreach (var building in root["buildings"]!.AsArray().OfType<JsonObject>()) building["acceptsTrade"] = true;
    }

    /// <summary>
    /// Before the furniture: every building keeps the size it had and gets the basic pieces when the game is restored.
    /// The energy used to be counted in units worth 3 kWh.
    /// </summary>
    private static void FromFormat4(JsonObject root)
    {
        var sizes = new Dictionary<string, (int Width, int Height)>
        {
            ["shelter"] = (5, 5), ["generator"] = (2, 2), ["supply_crate"] = (2, 2), ["water_tank"] = (2, 2), ["canteen"] = (4, 4),
            ["housing"] = (4, 4), ["greenhouse"] = (5, 5), ["workshop"] = (4, 4), ["factory"] = (5, 4), ["infirmary"] = (4, 3),
            ["laboratory"] = (4, 4), ["security_center"] = (4, 4), ["landing_pad"] = (5, 5), ["scrapyard"] = (4, 4),
            ["corridor"] = (1, 1), ["pine"] = (1, 1), ["berm"] = (1, 1),
        };
        foreach (var building in root["buildings"]!.AsArray().OfType<JsonObject>())
        {
            var (width, height) = sizes.GetValueOrDefault((string)building["def"]!, (3, 3));
            (building["width"], building["height"], building["acceptsPeople"], building["acceptsTrade"]) = (width, height, true, false);
            building.Remove("recipe");
        }
        root["cables"] = new JsonArray();
        var resources = root["resources"]!.AsObject();
        resources["energy"] = (double)(resources["energy"] ?? 0) * 3;
    }

    /// <summary>
    /// Before the helicopter: the dose was in mSv, there were two ailments and people arrived on their own. Those games go on
    /// as they were, with a neutral stability and the first looters still far away.
    /// </summary>
    private static void FromFormat2(JsonObject root)
    {
        const double limit = 400;
        root.Remove("recruitment");
        root["request"] = new JsonObject { ["technician"] = 1, ["decontaminator"] = 1, ["botanist"] = 1, ["miner"] = 1 };
        root["raid"] = new JsonObject { ["nextIn"] = 900, ["size"] = 0, ["path"] = new JsonArray(), ["progress"] = 0, ["leaving"] = false };
        root["stability"] = 50;
        root["shock"] = 0;
        root["introPending"] = false;
        root["arrivalIn"] = -1;
        foreach (var building in root["buildings"]!.AsArray().OfType<JsonObject>()) building["opened"] = false;
        foreach (var c in root["colonists"]!.AsArray().OfType<JsonObject>())
        {
            c["radiation"] = Math.Min(0.95, (double)c["dose"]! / limit);
            c["oxygen"] = 1 - (double)c["shiftUsed"]!;
            c["outOfOxygen"] = (bool)c["shiftOver"]!;
            c["illness"] = (bool)c["injured"]! ? "fracture" : "none";
            c["protein"] = 1;
            (c["healing"], c["convalescence"]) = (0, 0);
            c["withdrawn"] = (bool)c["sick"]!;
            if ((string?)c["job"] == "train") c["job"] = "none";
            foreach (var old in new[] { "dose", "shiftUsed", "shiftOver", "sick", "injured", "trainingLeft" }) c.Remove(old);
        }
    }

    public static string Serialize(SaveData data) => JsonSerializer.Serialize(data, Options);

    public static SaveData Deserialize(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root || (int?)root["format"] is not { } format)
                throw new SaveException("It is not a saved game.");
            if (format > SaveData.CurrentFormat)
                throw new SaveException($"It was saved by a newer version of the game (format {format}).");
            for (; format < SaveData.CurrentFormat; format++)
            {
                if (!Migrations.TryGetValue(format, out var migrate))
                    throw new OutdatedSaveException();
                migrate(root);
                root["format"] = format + 1;
            }
            return root.Deserialize<SaveData>(Options) ?? throw new SaveException("It is empty.");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or NullReferenceException)
        {
            throw new SaveException("The file is damaged.", e);
        }
    }

    /// <summary>Writes long lists of numbers as base64: smaller, faster and without losing a single bit.</summary>
    private sealed class PackedDoublesConverter : JsonConverter<double[]>
    {
        public override double[] Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var bytes = reader.GetBytesFromBase64();
            if (bytes.Length % sizeof(double) != 0) throw new JsonException("Truncated list of numbers.");
            return MemoryMarshal.Cast<byte, double>(bytes).ToArray();
        }

        public override void Write(Utf8JsonWriter writer, double[] value, JsonSerializerOptions options) =>
            writer.WriteBase64StringValue(MemoryMarshal.AsBytes<double>(value));
    }
}
