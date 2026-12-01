using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using AzCliManager.Core.Models;

namespace AzCliManager.App.Views.Dialogs;

public partial class EntityMetadataDialog : Window
{
    public EntityMetadataDialog()
    {
        InitializeComponent();
        BuildPresets();
    }

    public EntityMetadataDialog(string entityTitle, string entityId, EntityMetadata current) : this()
    {
        EntityTitleText.Text = entityTitle;
        EntityIdText.Text = entityId;
        FavoriteCheck.IsChecked = current.IsFavorite;
        AliasBox.Text = current.Alias ?? string.Empty;
        TagLabelBox.Text = current.TagLabel ?? string.Empty;
        TagColorBox.Text = current.TagColorHex ?? string.Empty;
        WarningHighlightCheck.IsChecked = current.IsWarningHighlight;
    }

    private void BuildPresets()
    {
        foreach (var preset in TagPreset.Defaults)
        {
            var btn = new Button
            {
                Content = preset.Label,
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(10, 4),
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.Parse(preset.ColorHex)),
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold
            };

            btn.Click += (_, _) =>
            {
                TagLabelBox.Text = preset.Label;
                TagColorBox.Text = preset.ColorHex;
                WarningHighlightCheck.IsChecked = preset.IsWarningHighlight;
            };

            PresetsPanel.Children.Add(btn);
        }
    }

    private void OnClearClick(object? sender, RoutedEventArgs e)
    {
        AliasBox.Text = string.Empty;
        TagLabelBox.Text = string.Empty;
        TagColorBox.Text = string.Empty;
        WarningHighlightCheck.IsChecked = false;
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        var color = TagColorBox.Text?.Trim();
        if (!string.IsNullOrWhiteSpace(color) && !Color.TryParse(color, out _))
            color = "#0078D4";

        Close(new EntityMetadata
        {
            IsFavorite = FavoriteCheck.IsChecked == true,
            Alias = string.IsNullOrWhiteSpace(AliasBox.Text) ? null : AliasBox.Text.Trim(),
            TagLabel = string.IsNullOrWhiteSpace(TagLabelBox.Text) ? null : TagLabelBox.Text.Trim(),
            TagColorHex = string.IsNullOrWhiteSpace(color) ? null : color,
            IsWarningHighlight = WarningHighlightCheck.IsChecked == true
        });
    }
}
