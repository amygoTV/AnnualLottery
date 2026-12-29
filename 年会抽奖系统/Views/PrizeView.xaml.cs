using System.Windows.Controls;
using System.Windows.Input;
using AnnualLottery.ViewModels;

namespace AnnualLottery.Views
{
    public partial class PrizeView : UserControl
    {
        public PrizeView()
        {
            InitializeComponent();
            PreviewKeyDown += OnPreviewKeyDown;
        }

        /// <summary>奖项设置快捷键：Ctrl+N 添加、Ctrl+E 编辑、Ctrl+Delete 删除、Ctrl+↑/↓ 调整顺序</summary>
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var vm = DataContext as PrizeViewModel;
            if (vm == null || Keyboard.Modifiers != ModifierKeys.Control) return;
            RelayCommand cmd = null;
            if (e.Key == Key.N) cmd = vm.AddCommand;
            else if (e.Key == Key.E) cmd = vm.EditCommand;
            else if (e.Key == Key.Delete) cmd = vm.DeleteCommand;
            else if (e.Key == Key.Up) cmd = vm.MoveUpCommand;
            else if (e.Key == Key.Down) cmd = vm.MoveDownCommand;
            if (cmd != null && cmd.CanExecute(null))
            {
                cmd.Execute(null);
                e.Handled = true;
            }
        }
    }
}
