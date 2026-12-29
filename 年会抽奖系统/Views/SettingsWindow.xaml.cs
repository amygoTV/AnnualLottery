using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnnualLottery.Services;
using AnnualLottery.ViewModels;

namespace AnnualLottery.Views
{
    /// <summary>Ctrl+S 调出的设置中心：左侧导航 + 员工管理 / 奖项设置 / 中奖记录 / 系统设置</summary>
    public partial class SettingsWindow : Window
    {
        private readonly MainViewModel _vm;

        public SettingsWindow(MainViewModel vm)
        {
            InitializeComponent();
            UiScaleHelper.FitWindow(this, UiScaleHelper.SettingsWidth, UiScaleHelper.SettingsHeight, 0.92, 1.6);
            _vm = vm;
            DataContext = vm;
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Close();
                    e.Handled = true;
                }
                else if (Keyboard.Modifiers == ModifierKeys.Control &&
                         e.Key >= Key.D1 && e.Key <= Key.D4)
                {
                    // Ctrl+1~4 直接跳转到对应设置页
                    SelectSection((int)e.Key - (int)Key.D1);
                    e.Handled = true;
                }
            };
            Closing += (s, e) =>
            {
                // 关闭设置中心后同步大屏的公司名、奖项配置、候选池与背景动画
                _vm.DrawVm.Refresh();
                _vm.RefreshHeader();
                (Application.Current.MainWindow as MainWindow)?.SyncBackground();
            };
            // 保存设置后立即同步大屏（滚动方式、速度、倒计时实时生效，无需重启）
            _vm.SettingsVm.SettingsSaved += () =>
            {
                _vm.DrawVm.Refresh();
                _vm.RefreshHeader();
                (Application.Current.MainWindow as MainWindow)?.SyncBackground();
            };

            // 默认停留在「员工管理」
            NavEmployee.IsChecked = true;
            ShowSection(0);
        }

        /// <summary>左侧导航切换：显示对应设置页</summary>
        private void OnNavChecked(object sender, RoutedEventArgs e)
        {
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            int index;
            if (!int.TryParse(radio.Tag.ToString(), out index)) return;
            ShowSection(index);
        }

        /// <summary>按索引显示设置页（0 员工管理 / 1 奖项设置 / 2 中奖记录 / 3 系统设置）</summary>
        private void ShowSection(int index)
        {
            if (SectionEmployee == null) return;
            SectionEmployee.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            SectionPrize.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
            SectionRecord.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
            SectionSystem.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>切换到指定设置页（会同步左侧导航的选中状态）</summary>
        private void SelectSection(int index)
        {
            switch (index)
            {
                case 0: NavEmployee.IsChecked = true; break;
                case 1: NavPrize.IsChecked = true; break;
                case 2: NavRecord.IsChecked = true; break;
                case 3: NavSystem.IsChecked = true; break;
                default: return;
            }
            ShowSection(index);
        }

        private void CloseSettings(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void ExitApp(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show("确定退出年会抽奖系统吗？", "退出确认",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes) Application.Current.Shutdown();
        }
    }
}
