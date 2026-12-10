using System.Windows;

namespace CodegaVpn;

public partial class MainWindow
{
    private FeedbackDialog? feedbackDialog;

    private void OpenFeedback_Click(object sender, RoutedEventArgs e) => OpenFeedback();

    private void OpenFeedback()
    {
        if (closed || exiting)
            return;
        if (feedbackDialog is { } existing)
        {
            existing.Activate();
            return;
        }

        ShowFromTray();
        var dialog = new FeedbackDialog { Owner = this };
        feedbackDialog = dialog;
        dialog.Closed += (_, _) => feedbackDialog = null;
        dialog.Show();
    }
}
