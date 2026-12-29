using System.Windows;
using System.Windows.Forms;
using AnnualLottery.Models;
using AnnualLottery.Services;

namespace AnnualLottery.Views
{
    public partial class EmployeeEditWindow : Window
    {
        public Employee Employee { get; }

        public EmployeeEditWindow(Employee source)
        {
            InitializeComponent();
            UiScaleHelper.FitWindow(this, 480, 370, 0.7, 1.4);
            // 直接持有调用方传入的对象引用，确保「确定」写回的结果能被 ViewModel 持久化
            Employee = source ?? new Employee();
            TxtNo.Text = Employee.EmployeeNo;
            TxtName.Text = Employee.Name;
            TxtDept.Text = Employee.Department;
            TxtPhoto.Text = Employee.PhotoPath;
            ChkActive.IsChecked = Employee.IsActive;
        }

        private void BrowsePhoto(object sender, RoutedEventArgs e)
        {
            using (var d = new OpenFileDialog { Filter = "图片|*.jpg;*.jpeg;*.png;*.bmp;*.gif" })
                if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) TxtPhoto.Text = d.FileName;
        }

        private void OK(object sender, RoutedEventArgs e)
        {
            string no = TxtNo.Text.Trim(), name = TxtName.Text.Trim();
            if (string.IsNullOrEmpty(no)) { System.Windows.MessageBox.Show("工号不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (string.IsNullOrEmpty(name)) { System.Windows.MessageBox.Show("姓名不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            Employee.EmployeeNo = no;
            Employee.Name = name;
            Employee.Department = TxtDept.Text.Trim();
            Employee.PhotoPath = TxtPhoto.Text.Trim();
            Employee.IsActive = ChkActive.IsChecked == true;
            DialogResult = true;
            Close();
        }

        private void Cancel(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
