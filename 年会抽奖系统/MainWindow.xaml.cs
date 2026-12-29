using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using AnnualLottery.Services;
using AnnualLottery.ViewModels;
using AnnualLottery.Views;

namespace AnnualLottery
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _vm;
        private readonly LotteryAppContext _app;
        private SettingsWindow _settingsWindow;

        public MainWindow()
        {
            InitializeComponent();
            _app = App.Context;
            _vm = new MainViewModel(_app);
            DataContext = _vm;
            SyncBackground();
            Loaded += (s, e) =>
            {
                // 先按当前屏幕工作区等比设定还原态尺寸，再启动即进入全屏（始终无 ControlBox）
                UiScaleHelper.FitWindow(this, UiScaleHelper.StageWidth, UiScaleHelper.StageHeight, 0.94, 2.5);
                WindowStyle = WindowStyle.None;
                WindowState = WindowState.Maximized;
                ResizeMode = ResizeMode.NoResize;
                if (_app.Settings.MusicEnabled && _app.Music.Playlist.Count > 0)
                    Dispatcher.BeginInvoke(new Action(() => _app.Music.Play()));
                // 启动后台静默检查 GitHub Release（不弹窗、不抢焦点、不干扰现场）
                AutoCheckUpdateAsync();
            };
            PreviewKeyDown += OnPreviewKeyDown;
            Closed += (s, e) => _app.Db.AddLog("关闭程序", "正常退出");
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // F1~F6 按奖项配置切换当前奖项（特等奖~五等奖）
            if (e.Key >= Key.F1 && e.Key <= Key.F6)
            {
                _vm.DrawVm.SelectByFunctionKey((int)e.Key - (int)Key.F1);
                e.Handled = true;
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                // 抽奖进行中或中奖展示期间禁止打开设置，防止误触与修改候选池
                if (!_vm.DrawVm.IsDrawing && !_vm.DrawVm.ShowWinnerOverlay) OpenSettings();
                e.Handled = true;
            }
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                // Ctrl+Z 重置全部抽奖结果：弹框二次确认；抽奖进行中或中奖展示期间禁止
                if (!_vm.DrawVm.IsDrawing && !_vm.DrawVm.ShowWinnerOverlay &&
                    _vm.RecordVm.ResetAllWithConfirm())
                {
                    _vm.DrawVm.Refresh();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.F11)
            {
                // 仅切换最大化/还原，始终保持无 ControlBox；还原态同样按屏幕等比适配
                UiScaleHelper.FitWindow(this, UiScaleHelper.StageWidth, UiScaleHelper.StageHeight, 0.94, 2.5);
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                // ↑ 调快当前生效的滚动速度（慢速待机调慢速、抽奖中调快速，实时生效）
                _vm.DrawVm.SpeedUp();
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                // ↓ 调慢当前生效的滚动速度（慢速待机调慢速、抽奖中调快速，实时生效）
                _vm.DrawVm.SpeedDown();
                e.Handled = true;
            }
            else if (e.Key >= Key.D1 && e.Key <= Key.D9 &&
                     Keyboard.Modifiers == ModifierKeys.Alt)
            {
                // Alt+1~9 直接切换照片墙滚动模式（立即生效，无需重启）
                _vm.DrawVm.SetScrollMode((int)e.Key - (int)Key.D1);
                e.Handled = true;
            }
            else if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                // 空格 / 回车：开始滚动、停止开奖、编号模式固定一位、跳过中奖展示。
                // 必须在窗口级处理：大屏上的照片墙与编号滚轮均不可聚焦，
                // 键盘焦点停留在窗口层，事件不会路由到 DrawView 内部。
                if (e.OriginalSource is System.Windows.Controls.TextBox ||
                    e.OriginalSource is System.Windows.Controls.ComboBox) return;
                // 开始抽奖/跳过展示后收起新版本轻量提示，保证大屏聚焦抽奖
                _vm.DrawVm.UpdateNoticeText = "";
                if (_vm.DrawVm.ShowWinnerOverlay)
                {
                    _vm.DrawVm.DismissOverlayCommand.Execute(null);
                }
                else
                {
                    _vm.DrawVm.StartOrStop();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _vm.DrawVm.ShowWinnerOverlay)
            {
                // 中奖展示期间按 Esc 直接跳过展示
                _vm.DrawVm.DismissOverlayCommand.Execute(null);
                e.Handled = true;
            }
        }

        /// <summary>设置中心关闭后同步喜庆动画背景与自定义主题背景</summary>
        public void SyncBackground()
        {
            _app.RefreshThemeBackground();
            FestiveBg.AnimationEnabled = _app.Settings.AnimationEnabled;
            FestiveBg.ParticleCount = _app.Settings.ParticleCount;
            FestiveBg.BackgroundImage = _app.ThemeBackgroundImage;
            FestiveBg.CustomDim = _app.Settings.ThemeOverlayOpacity;
            _vm.DrawVm.NotifyThemeChanged();
        }

        /// <summary>启动时后台静默检查 GitHub Release：每天最多一次，离线静默忽略，发现新版仅轻量提示</summary>
        private async void AutoCheckUpdateAsync()
        {
            try
            {
                await Task.Delay(2500).ConfigureAwait(true);
                if (!_app.Settings.AutoCheckUpdate) return;
                string last = _app.Settings.LastUpdateCheckUtc;
                if (!string.IsNullOrWhiteSpace(last) &&
                    DateTime.TryParse(last, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime lastUtc) &&
                    DateTime.UtcNow - lastUtc < TimeSpan.FromHours(20))
                    return;

                var result = await UpdateService.CheckAsync().ConfigureAwait(true);
                _app.Settings.LastUpdateCheckUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                if (!result.Success)
                {
                    _app.Db.AddLog("版本检查", "检查失败：" + result.Error);
                    return;
                }
                SettingsViewModel.LastKnownUpdate = result.Latest;
                _vm.SettingsVm.RefreshUpdateInfo();
                if (result.Latest.HasUpdate)
                {
                    _app.Db.AddLog("版本检查", "发现新版本 v" + result.Latest.Version);
                    _vm.DrawVm.UpdateNoticeText = "发现新版本 v" + result.Latest.Version + " · Ctrl+S 进入系统设置升级";
                }
                else
                {
                    _app.Db.AddLog("版本检查", "已是最新版本 v" + result.Latest.Version);
                }
            }
            catch
            {
                // 离线、DNS 或网络受限时静默忽略，绝不弹窗打扰现场
            }
        }

        private void OpenSettings()
        {
            if (_settingsWindow == null || !_settingsWindow.IsLoaded)
            {
                _vm.EmployeeVm.Refresh();
                _vm.PrizeVm.Refresh();
                _vm.RecordVm.Refresh();
                _vm.SettingsVm.Load();
                _settingsWindow = new SettingsWindow(_vm) { Owner = this };
                _settingsWindow.Show();
            }
            else
            {
                _settingsWindow.Activate();
            }
        }
    }
}
