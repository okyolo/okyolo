using System.Text.Json.Serialization;

namespace DesktopIconManager.Models;

public class IconPosition
{
    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }
}
