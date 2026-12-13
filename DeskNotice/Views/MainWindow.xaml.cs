using System.ComponentModel;
using System.Windows;
using DeskNotice.Services;
using DeskNotice.ViewModels;
using Wpf.Ui.Controls;

namespace DeskNotice.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;

    public bool AllowClose { get; set; }

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        UpdateTitle();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    public void UpdateTitle()
    {
        var appTitle = LocalizationManager.Instance.Format("AppTitleFormat", UpdateService.GetCurrentVersionString());
        Title = appTitle;
        AppTitleBar.Title = appTitle;
    }

    private void NavItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is NavigationViewItem item && item.Tag is string pageTag)
        {
            _viewModel.SelectNavPageCommand.Execute(pageTag);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            // Commit current notice to list, flush settings, and hide to tray instead of exiting.
            e.Cancel = true;
            _viewModel.CommitBeforeHide();
            Hide();
            return;
        }

        base.OnClosing(e);
    }
}
