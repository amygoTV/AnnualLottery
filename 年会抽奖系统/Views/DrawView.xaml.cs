using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnnualLottery.ViewModels;

namespace AnnualLottery.Views
{
    public partial class DrawView : UserControl
    {
        private DrawViewModel _vm;

        public DrawView()
        {
            InitializeComponent();
            DataContextChanged += (s, e) => BindViewModel(e.NewValue as DrawViewModel);
            PreviewKeyDown += OnPreviewKeyDown;
            Unloaded += (s, e) =>
            {
                if (_vm != null)
                {
                    _vm.WallEmployees.CollectionChanged -= OnWallChanged;
                    _vm.PropertyChanged -= OnVmPropertyChanged;
                }
            };
        }

        private void BindViewModel(DrawViewModel vm)
        {
            if (_vm != null)
            {
                _vm.WallEmployees.CollectionChanged -= OnWallChanged;
                _vm.PropertyChanged -= OnVmPropertyChanged;
            }
            _vm = vm;
            NumberRoll.ViewModel = vm;
            if (vm == null) return;
            vm.WallEmployees.CollectionChanged += OnWallChanged;
            vm.PropertyChanged += OnVmPropertyChanged;
            SyncWall();
        }

        private void OnWallChanged(object sender, NotifyCollectionChangedEventArgs e) { SyncWall(); }

        private void OnVmPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DrawViewModel.IsDrawing) ||
                e.PropertyName == nameof(DrawViewModel.ShowWinnerOverlay) ||
                e.PropertyName == nameof(DrawViewModel.ScrollMode) ||
                e.PropertyName == nameof(DrawViewModel.IsWallMode) ||
                e.PropertyName == nameof(DrawViewModel.SelectedPrize))
                SyncWall();
            if (e.PropertyName == nameof(DrawViewModel.ShowWinnerOverlay) && _vm.ShowWinnerOverlay)
                OverlayBg.Burst();
        }

        private void SyncWall()
        {
            if (_vm == null) return;
            Wall.Employees = _vm.WallEmployees.ToList();
            Wall.Mode = _vm.ScrollMode;
            Wall.Fast = _vm.IsDrawing && !_vm.IsNumberMode;
            Wall.Running = _vm.PhotoWallRunning && !_vm.ShowWinnerOverlay;
        }

        /// <summary>
        /// 键盘事件统一由 MainWindow 处理（窗口级 PreviewKeyDown）。
        /// 大屏上的照片墙、编号滚轮都是不可聚焦的自绘控件，键盘焦点停留在窗口层，
        /// 事件不会路由到 DrawView 内部，这里保留空实现以免误以为可以接收按键。
        /// </summary>
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
        }
    }
}
