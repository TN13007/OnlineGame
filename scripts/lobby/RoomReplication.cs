using System.Text.Json;

public sealed class RoomReplication
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public string SerializeSnapshot(RoomSnapshot snapshot)
    {
        return JsonSerializer.Serialize(snapshot, JsonOptions);
    }

    public bool TryDeserializeSnapshot(string payload, out RoomSnapshot? snapshot)
    {
        try
        {
            snapshot = JsonSerializer.Deserialize<RoomSnapshot>(payload, JsonOptions);
            return snapshot is not null
                && snapshot.Configuration is not null
                && snapshot.Participants is not null;
        }
        catch (JsonException)
        {
            snapshot = null;
            return false;
        }
    }

    public string SerializeConfiguration(RoomConfigurationData configuration)
    {
        return JsonSerializer.Serialize(configuration, JsonOptions);
    }

    public bool TryDeserializeConfiguration(string payload, out RoomConfigurationData? configuration)
    {
        try
        {
            configuration = JsonSerializer.Deserialize<RoomConfigurationData>(payload, JsonOptions);
            return configuration is not null;
        }
        catch (JsonException)
        {
            configuration = null;
            return false;
        }
    }
}
