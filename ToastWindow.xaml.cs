using System.Windows;
using System.Windows.Threading;

namespace FanyiHelper;

public partial class ToastWindow : Window
{
    private readonly DispatcherTimer _timer;

    public ToastWindow(string message, double seconds = 2.4)
    {
        InitializeComponent();
        MessageText.Text = message;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Close();
        };
        Loaded += (_, _) =>
        {
            UpdateLayout();
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 10;
            Top = wa.Bottom - ActualHeight - 10;
            _timer.Start();
        };
    }
}