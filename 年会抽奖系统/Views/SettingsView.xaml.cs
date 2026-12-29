using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnnualLottery.Models;
using AnnualLottery.Services;
using AnnualLottery.ViewModels;

namespace AnnualLottery.Views
{
    public partial class SettingsView : UserControl
    {
        private SettingsViewModel _vm;
        private bool _syncing;

        public SettingsView()
        {
            InitializeComponent();
            DataContextChanged += (s, e) => Bind(e.NewValue as SettingsViewModel);
            PreviewKeyDown += OnPreviewKeyDown;
        }

        /// <summary>系统设置快捷键：Ctrl+Enter 保存（Ctrl+S 专用于呼出设置中心）、Ctrl+B 备份、Ctrl+Shift+B 恢复备份</summary>
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_vm == null) return;
            var mods = Keyboard.Modifiers;
            RelayCommand cmd = null;
            if (mods == ModifierKeys.Control && e.Key == Key.Enter)
            {
                SaveClick(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (mods == ModifierKeys.Control && e.Key == Key.B) cmd = _vm.BackupCommand;
            else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.B) cmd = _vm.RestoreCommand;
            if (cmd != null && cmd.CanExecute(null))
            {
                cmd.Execute(null);
                e.Handled = true;
            }
            else if (mods == ModifierKeys.Control && e.Key == Key.U)
            {
                // Ctrl+U 检查 GitHub Release 更新（仅设置中心内生效，不与大屏快捷键冲突）
                _vm.OpenUpdateWindow();
                e.Handled = true;
            }
        }

        private void OpenReleasesPage(object sender, RoutedEventArgs e)
        {
            UpdateService.OpenReleasePage();
        }

        private void Bind(SettingsViewModel vm)
        {
            _vm = vm;
            if (vm == null) return;
            _syncing = true;
            CboDrawMode.SelectedIndex = (int)vm.DrawMode;
            CboScrollMode.SelectedIndex = (int)vm.PhotoScrollMode;
            CboPool.SelectedIndex = (int)vm.NumberPoolSource;
            TxtDigits.Text = vm.IdDigits.ToString();
            TxtShowSec.Text = vm.WinnerShowSeconds.ToString();
            TxtParticles.Text = vm.ParticleCount.ToString();
            TxtAutoDraw.Text = vm.AutoDrawSeconds.ToString();
            _syncing = false;
        }

        private void SyncNumbers()
        {
            if (_vm == null) return;
            int v;
            if (int.TryParse(TxtDigits.Text, out v)) _vm.IdDigits = v;
            if (int.TryParse(TxtShowSec.Text, out v)) _vm.WinnerShowSeconds = v;
            if (int.TryParse(TxtParticles.Text, out v)) _vm.ParticleCount = v;
            if (int.TryParse(TxtAutoDraw.Text, out v)) _vm.AutoDrawSeconds = v;
        }

        private void SaveClick(object sender, RoutedEventArgs e)
        {
            SyncNumbers();
            _vm?.SaveCommand.Execute(null);
        }

        private void DrawModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_vm == null || _syncing || CboDrawMode.SelectedIndex < 0) return;
            _vm.DrawMode = (DrawMode)CboDrawMode.SelectedIndex;
        }

        private void ScrollModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_vm == null || _syncing || CboScrollMode.SelectedIndex < 0) return;
            _vm.PhotoScrollMode = (PhotoScrollMode)CboScrollMode.SelectedIndex;
        }

        private void PoolChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_vm == null || _syncing || CboPool.SelectedIndex < 0) return;
            _vm.NumberPoolSource = (NumberPoolSource)CboPool.SelectedIndex;
        }
    }
}
