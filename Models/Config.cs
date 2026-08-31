using System.Text.Json.Serialization;

namespace DesktopIconManager.Models;

public class Config
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("root_dir")]
    public string? RootDir { get; set; }

    [JsonPropertyName("window_x")]
    public int? WindowX { get; set; }

    [JsonPropertyName("window_y")]
    public int? WindowY { get; set; }

    [JsonPropertyName("window_width")]
    public int? WindowWidth { get; set; }

    [JsonPropertyName("window_height")]
    public int? WindowHeight { get; set; }

    [JsonPropertyName("window_opacity")]
    public double WindowOpacity { get; set; } = 0.85;

    [JsonPropertyName("window_corner_radius")]
    public double WindowCornerRadius { get; set; } = 12;

    [JsonPropertyName("category_font_size")]
    public double CategoryFontSize { get; set; } = 13;

    [JsonPropertyName("category_layout")]
    public string CategoryLayout { get; set; } = "top";

    [JsonPropertyName("lock_geometry")]
    public bool LockGeometry { get; set; }

    [JsonPropertyName("icon_size")]
    public int IconSize { get; set; } = 76;

    [JsonPropertyName("icon_column_gap")]
    public double IconColumnGap { get; set; } = 0;

    [JsonPropertyName("icon_row_gap")]
    public double IconRowGap { get; set; } = 0;

    [JsonPropertyName("icon_arrange_mode")]
    public string IconArrangeMode { get; set; } = "free";

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "midnight";

    [JsonPropertyName("custom_colors")]
    public Dictionary<string, string> CustomColors { get; set; } = new();

    [JsonPropertyName("category_order")]
    public List<string> CategoryOrder { get; set; } = new();

    [JsonPropertyName("icon_positions")]
    public Dictionary<string, IconPosition> IconPositions { get; set; } = new();

    [JsonIgnore]
    public List<Category> Categories { get; set; } = new();
}
