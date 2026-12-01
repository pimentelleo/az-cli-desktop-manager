using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AzCliManager.App.Services;
using AzCliManager.Core.Models;

namespace AzCliManager.App.Views.Dialogs;

public partial class DeviceCodeDialog : Window, IDeviceCodeSession
{
    private readonly DesktopInteractionService? _desktop;
    private readonly Action? _onCancel;
    private DeviceCodeChallenge? _challenge;
    private bool _closedProgrammatically;

    public DeviceCodeDialog()
    {
        InitializeComponent();
    }

    public DeviceCodeDialog(DesktopInteractionService desktop, Action onCancel) : this()
    {
        _desktop = desktop;
        _onCancel = onCancel;
        Closing += (_, _) =>
        {
            if (!_closedProgrammatically)
                _onCancel?.Invoke();
        };
    }

    public void UpdateChallenge(DeviceCodeChallenge challenge)
    {
        _challenge = challenge;
        Dispatcher.UIThread.Post(() =>
        {
            CodeText.Text = challenge.UserCode;
            UrlText.Text = challenge.VerificationUrl;
            ChallengeCard.IsVisible = true;
            StatusText.Text = "Aguardando você concluir a autenticação no navegador...";
        });
    }

    public void UpdateStatus(string statusText)
    {
        Dispatcher.UIThread.Post(() => StatusText.Text = statusText);
    }

    public new void Close()
    {
        _closedProgrammatically = true;
        Dispatcher.UIThread.Post(() => base.Close());
    }

    private async void OnCopyCodeClick(object? sender, RoutedEventArgs e)
    {
        if (_challenge is null || _desktop is null)
            return;

        await _desktop.CopyToClipboardAsync(_challenge.UserCode);
        FeedbackText.Text = "Código copiado para a área de transferência!";
        FeedbackText.IsVisible = true;
    }

    private async void OnCopyAndOpenClick(object? sender, RoutedEventArgs e)
    {
        if (_challenge is null || _desktop is null)
            return;

        await _desktop.CopyToClipboardAsync(_challenge.UserCode);
        _desktop.OpenUrl(_challenge.VerificationUrl);
        FeedbackText.Text = "Código copiado e navegador aberto. Cole o código na página para autenticar.";
        FeedbackText.IsVisible = true;
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        _onCancel?.Invoke();
        Close();
    }

    public void Dispose() => Close();
}
