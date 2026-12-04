using Material.Icons;

namespace ark_app.ViewModels;

public sealed class PlaceholderViewModel
{
    public string Title { get; }
    public string Description { get; }
    public MaterialIconKind Icon { get; }

    public PlaceholderViewModel(string title, string description, MaterialIconKind icon)
    {
        Title = title;
        Description = description;
        Icon = icon;
    }
}
