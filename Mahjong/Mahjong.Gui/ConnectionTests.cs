using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Mahjong.Gui;

sealed partial class SeatSetup
{
    CancellationTokenSource? testing;
    bool closeWhenDone;
    IInputElement? previousFocus;

    async void TestAll(object sender, RoutedEventArgs e) => await TestSeats([0, 1, 2, 3]);

    async Task TestSeats(int[] seatsToCheck)
    {
        if (testPanel.Visibility == Visibility.Visible) return;
        if (CurrentRules() is not { } options)
        {
            tabs.SelectedIndex = 2;
            ((RadioButton)categories.Children[2]).IsChecked = true;
            error.Text = AwardError;
            customAward.Focus();
            return;
        }
        using var source = new CancellationTokenSource();
        testing = source;
        testRows.Children.Clear();
        previousFocus = System.Windows.Input.Keyboard.FocusedElement;
        main.IsEnabled = false;
        testPanel.Visibility = Visibility.Visible;
        testClose.Content = "中止";
        testClose.Focus();
        try
        {
            await Task.WhenAll(seatsToCheck.Select(CheckSeat));
        }
        finally
        {
            testing = null;
            testClose.IsEnabled = true;
            testClose.Content = "閉じる";
            testClose.Focus();
            if (closeWhenDone) Close();
        }

        async Task CheckSeat(int seat)
        {
            var title = new TextBlock { Text = readNames[seat](), Foreground = (Brush)FindResource("Cream"),
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 10, 0, 3) };
            var status = new TextBlock { Text = "確認中…", Foreground = (Brush)FindResource("Mint"),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            testRows.Children.Add(title);
            testRows.Children.Add(status);
            try
            {
                var player = readSeats[seat]();
                if (player.module == null)
                {
                    status.Text = "人間席（対象外）";
                    return;
                }
                var result = await Task.Run(() => ModuleTest.Run(player, options, original.response_timeout_ms, source.Token));
                status.Text = result.Code == "ok" ? $"{result.Message}　起動から {result.Milliseconds} ms" : result.Message;
                if (result.Code is not ("ok" or "cancelled")) status.Foreground = Brushes.LightSalmon;
                if (result.Diagnostic.Length > 0)
                    status.Text += Environment.NewLine + result.Diagnostic;
            }
            catch (Exception ex)
            {
                status.Text = $"確認失敗　{ex.Message}";
                status.Foreground = Brushes.LightSalmon;
            }
        }
    }

    void CloseTest(object sender, RoutedEventArgs e)
    {
        if (testing != null)
        {
            testClose.IsEnabled = false;
            testClose.Content = "中止中…";
            testing.Cancel();
            return;
        }
        testPanel.Visibility = Visibility.Collapsed;
        main.IsEnabled = true;
        if (previousFocus?.Focus() != true) testAll.Focus();
        previousFocus = null;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (testing != null)
        {
            e.Cancel = true;
            closeWhenDone = true;
            testing.Cancel();
        }
        base.OnClosing(e);
    }
}
