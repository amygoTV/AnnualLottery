using System.Windows.Controls;
using System.Windows.Input;
using AnnualLottery.ViewModels;

namespace AnnualLottery.Views
{
    public partial class RecordView : UserControl
    {
        public RecordView()
        {
            InitializeComponent();
            PreviewKeyDown += OnPreviewKeyDown;
        }

        /// <summary>中奖记录快捷键：Ctrl+D 导出 xlsx、Ctrl+Shift+D 导出 csv、Ctrl+Shift+A 导出全部记录</summary>
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var vm = DataContext as RecordViewModel;
            if (vm == null) return;
            var mods = Keyboard.Modifiers;
            RelayCommand cmd = null;
            if (mods == ModifierKeys.Control && e.Key == Key.D) cmd = vm.ExportWinnersXlsxCommand;
            else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.D) cmd = vm.ExportWinnersCsvCommand;
            else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.A) cmd = vm.ExportAllCommand;
            if (cmd != null && cmd.CanExecute(null))
            {
                cmd.Execute(null);
                e.Handled = true;
            }
        }
    }
}
