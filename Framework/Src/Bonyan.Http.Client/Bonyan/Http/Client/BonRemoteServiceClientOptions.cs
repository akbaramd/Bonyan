using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bonyan.Http.Client;

public sealed class BonRemoteServiceClientOptions
{
    public string ApiDescriptionPath { get; set; } =
        "/api/bonyan/application-services";

    /// <summary>
    /// Optional conventional service-name override. Contract matching is used
    /// when no explicit name is provided.
    /// </summary>
    public string? RemoteServiceName { get; set; }

    public JsonSerializerOptions JsonSerializerOptions { get; } = CreateDefaults();

    private static JsonSerializerOptions CreateDefaults()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
