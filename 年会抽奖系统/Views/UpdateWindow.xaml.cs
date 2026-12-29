using System.Windows;
using System.Windows.Input;
using AnnualLottery.Services;
using AnnualLottery.ViewModels;

namespace AnnualLottery.Views
{
    /// <summary>检查更新窗口：设计画布 620×520，外层 Viewbox 等比缩放</summary>
    public partial class UpdateWindow : Window
    {
        private readonly UpdateViewModel _vm;

        public UpdateWindow(LotteryAppContext app, Window owner, UpdateCheckResult initial = null)
        {
            InitializeComponent();
            UiScaleHelper.FitWindow(this, 620, 520, 0.9, 1.4);
            Owner = owner;
            _vm = new UpdateViewModel(app, this, initial);
            _vm.UpdateStateChanged += info => SettingsViewModel.LastKnownUpdate = info;
            DataContext = _vm;
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Close();
                    e.Handled = true;
                }
            };
            Closing += (s, e) => _vm.Cancel();
        }

        private void CloseWindow(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
