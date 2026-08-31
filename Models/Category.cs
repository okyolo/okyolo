namespace DesktopIconManager.Models;

public class Category
{
    public string Name { get; set; } = "";
    public string StorageDir { get; set; } = "";
    public List<IconItem> Items { get; set; } = new();
}
