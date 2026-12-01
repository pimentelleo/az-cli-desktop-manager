using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;

namespace AzCliManager.App.Views.Dialogs;

public partial class ProfileDialog : Window
{
    private static readonly string[] Swatches =
    [
        "#0078D4", "#059669", "#DC2626", "#D97706", "#7C3AED", "#0891B2", "#DB2777"
    ];

    public ProfileDialog()
    {
        InitializeComponent();
        BuildSwatches();
    }

    public ProfileDialog(ManagedProfile? existing) : this()
    {
        if (existing is not null)
        {
            Title = "Editar Perfil";
            HeaderText.Text = "Editar Perfil";
            SaveButton.Content = "Salvar Alterações";
            NameBox.Text = existing.Name;
            DescriptionBox.Text = existing.Description;
            ColorHexBox.Text = existing.ColorHex;
            CreateOptionsPanel.IsVisible = false;
        }
    }

    private void BuildSwatches()
    {
        foreach (var hex in Swatches)
        {
            var btn = new Button
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Color.Parse(hex))
            };
            var captured = hex;
            btn.Click += (_, _) => ColorHexBox.Text = captured;
            ColorSwatchesPanel.Children.Add(btn);
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ErrorText.Text = "Informe um nome para o perfil.";
            ErrorText.IsVisible = true;
            return;
        }

        var hex = ColorHexBox.Text?.Trim() ?? "#0078D4";
        if (!Color.TryParse(hex, out _))
            hex = "#0078D4";

        Close(new ProfileDialogResult(
            Name: name,
            Description: DescriptionBox.Text?.Trim() ?? string.Empty,
            ColorHex: hex,
            CloneCurrentLive: CloneLiveCheck.IsChecked == true,
            ActivateImmediately: ActivateNowCheck.IsChecked == true));
    }
}
