using System;
using System.Windows;
using System.Windows.Controls;
using AnnualLottery.Models;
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
        }

        /// <summary>快捷键 Ctrl+Enter 保存系统设置（先同步文本框数值）</summary>
        public void SyncAndSave()
        {
            SyncNumbers();
            _vm?.SaveCommand.Execute(null);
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
