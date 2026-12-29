using System.Windows.Controls;
using System.Windows.Input;
using AnnualLottery.ViewModels;

namespace AnnualLottery.Views
{
    public partial class EmployeeView : UserControl
    {
        public EmployeeView()
        {
            InitializeComponent();
            PreviewKeyDown += OnPreviewKeyDown;
        }

        /// <summary>员工管理快捷键：Ctrl+N 添加、Ctrl+E 编辑、Ctrl+Delete 删除、Ctrl+I 导入、Ctrl+P 匹配照片</summary>
        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var vm = DataContext as EmployeeViewModel;
            if (vm == null || Keyboard.Modifiers != ModifierKeys.Control) return;
            RelayCommand cmd = null;
            if (e.Key == Key.N) cmd = vm.AddCommand;
            else if (e.Key == Key.E) cmd = vm.EditCommand;
            else if (e.Key == Key.Delete) cmd = vm.DeleteCommand;
            else if (e.Key == Key.I) cmd = vm.ImportCommand;
            else if (e.Key == Key.P) cmd = vm.MatchPhotosCommand;
            if (cmd != null && cmd.CanExecute(null))
            {
                cmd.Execute(null);
                e.Handled = true;
            }
        }
    }
}
