namespace DesktopIconManager.Models;

public class ThemeColors
{
    public string WindowBg { get; set; } = "#1a1a2e";
    public string HeaderBg { get; set; } = "#16213e";
    public string ContentBg { get; set; } = "#1a1a2e";
    public string Accent { get; set; } = "#0f3460";
    public string AccentSoft { get; set; } = "#22304d";
    public string Text { get; set; } = "#d8def3";
    public string MutedText { get; set; } = "#7f8aaa";
    public string ItemHover { get; set; } = "#222244";
    public string ItemBorder { get; set; } = "#2a2a4e";
    public string Danger { get; set; } = "#e74c3c";
    public string Success { get; set; } = "#205b44";
    public string Warning { get; set; } = "#f39c12";

    public static Dictionary<string, ThemeColors> BuiltInThemes { get; } = new()
    {
        ["midnight"] = new ThemeColors
        {
            WindowBg = "#1a1a2e", HeaderBg = "#16213e", ContentBg = "#1a1a2e",
            Accent = "#0f3460", AccentSoft = "#22304d", Text = "#d8def3",
            MutedText = "#7f8aaa", ItemHover = "#222244", ItemBorder = "#2a2a4e",
            Danger = "#e74c3c", Success = "#205b44", Warning = "#f39c12",
        },
        ["forest"] = new ThemeColors
        {
            WindowBg = "#18211c", HeaderBg = "#213229", ContentBg = "#18211c",
            Accent = "#2f6b47", AccentSoft = "#355441", Text = "#d8eadb",
            MutedText = "#89a08c", ItemHover = "#203126", ItemBorder = "#34463a",
            Danger = "#c65b4b", Success = "#2f6b47", Warning = "#e6a817",
        },
        ["sunset"] = new ThemeColors
        {
            WindowBg = "#2a1d1b", HeaderBg = "#3a2622", ContentBg = "#2a1d1b",
            Accent = "#b85c38", AccentSoft = "#5a3a34", Text = "#f0ddd4",
            MutedText = "#be9e92", ItemHover = "#352421", ItemBorder = "#573e39",
            Danger = "#d1495b", Success = "#4e7a4d", Warning = "#e6a817",
        },
        ["blaze"] = new ThemeColors
        {
            WindowBg = "#2e1414", HeaderBg = "#3d1c1c", ContentBg = "#2e1414",
            Accent = "#c0392b", AccentSoft = "#5c2828", Text = "#e8d0d0",
            MutedText = "#a88080", ItemHover = "#3a1e1e", ItemBorder = "#5a3030",
            Danger = "#e74c3c", Success = "#4e8a5a", Warning = "#d4a017",
        },
        ["sakura"] = new ThemeColors
        {
            WindowBg = "#2e1824", HeaderBg = "#3d2230", ContentBg = "#2e1824",
            Accent = "#c94a6a", AccentSoft = "#5c3048", Text = "#e8d0d8",
            MutedText = "#a88898", ItemHover = "#3a2230", ItemBorder = "#5a3a48",
            Danger = "#d1495b", Success = "#4e8a6a", Warning = "#d4a017",
        },
        ["violet"] = new ThemeColors
        {
            WindowBg = "#1c1630", HeaderBg = "#2a2240", ContentBg = "#1c1630",
            Accent = "#7c4ac9", AccentSoft = "#403468", Text = "#d8ccf0",
            MutedText = "#9080b8", ItemHover = "#262040", ItemBorder = "#403460",
            Danger = "#c0392b", Success = "#4e8a6a", Warning = "#c8a817",
        },
        ["concrete"] = new ThemeColors
        {
            WindowBg = "#1e1e22", HeaderBg = "#2c2c32", ContentBg = "#1e1e22",
            Accent = "#5a5a72", AccentSoft = "#3a3a4a", Text = "#d8d8e0",
            MutedText = "#888898", ItemHover = "#282838", ItemBorder = "#3a3a4e",
            Danger = "#c0392b", Success = "#4e8a5a", Warning = "#c8a817",
        },
        ["onyx"] = new ThemeColors
        {
            WindowBg = "#0e0e0e", HeaderBg = "#1a1a1a", ContentBg = "#0e0e0e",
            Accent = "#404068", AccentSoft = "#2a2a3a", Text = "#cccccc",
            MutedText = "#666676", ItemHover = "#1e1e2e", ItemBorder = "#2e2e3e",
            Danger = "#c0392b", Success = "#4e7a4e", Warning = "#b8960f",
        },
    };

    /// <summary>
    /// Returns fully-resolved theme (built-in base + custom overrides).
    /// </summary>
    public static ThemeColors GetEffective(string themeName, Dictionary<string, string>? customColors)
    {
        var baseTheme = BuiltInThemes.GetValueOrDefault(themeName, BuiltInThemes["midnight"]);
        if (customColors == null || customColors.Count == 0)
            return baseTheme;

        // shallow clone then apply overrides
        var clone = new ThemeColors
        {
            WindowBg = customColors.GetValueOrDefault("window_bg", baseTheme.WindowBg),
            HeaderBg = customColors.GetValueOrDefault("header_bg", baseTheme.HeaderBg),
            ContentBg = customColors.GetValueOrDefault("content_bg", baseTheme.ContentBg),
            Accent = customColors.GetValueOrDefault("accent", baseTheme.Accent),
            AccentSoft = customColors.GetValueOrDefault("accent_soft", baseTheme.AccentSoft),
            Text = customColors.GetValueOrDefault("text", baseTheme.Text),
            MutedText = customColors.GetValueOrDefault("muted_text", baseTheme.MutedText),
            ItemHover = customColors.GetValueOrDefault("item_hover", baseTheme.ItemHover),
            ItemBorder = customColors.GetValueOrDefault("item_border", baseTheme.ItemBorder),
            Danger = customColors.GetValueOrDefault("danger", baseTheme.Danger),
            Success = customColors.GetValueOrDefault("success", baseTheme.Success),
            Warning = customColors.GetValueOrDefault("warning", baseTheme.Warning),
        };
        return clone;
    }
}
