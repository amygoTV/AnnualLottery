using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AnnualLottery.Models;
using AnnualLottery.Services;
using AnnualLottery.Views;

namespace AnnualLottery.ViewModels
{
    public class EmployeeViewModel : ViewModelBase
    {
        private readonly LotteryAppContext _app;
        private Employee _selected;
        private string _status;

        public ObservableCollection<Employee> Employees { get; } = new ObservableCollection<Employee>();

        public Employee SelectedEmployee
        {
            get { return _selected; }
            set { SetProperty(ref _selected, value); RaiseCommands(); }
        }

        public string Status
        {
            get { return _status; }
            set { SetProperty(ref _status, value); }
        }

        /// <summary>当前勾选的员工人数</summary>
        public int SelectedCount { get { return Employees.Count(e => e.IsSelected); } }
        /// <summary>是否已勾选全部员工</summary>
        public bool AllSelected { get { return Employees.Count > 0 && Employees.All(e => e.IsSelected); } }
        /// <summary>批量删除按钮文案（带已选数量）</summary>
        public string BatchDeleteText
        {
            get { return SelectedCount > 0 ? string.Format("批量删除({0})", SelectedCount) : "批量删除"; }
        }

        public RelayCommand AddCommand { get; }
        public RelayCommand EditCommand { get; }
        public RelayCommand DeleteCommand { get; }
        public RelayCommand BatchDeleteCommand { get; }
        public RelayCommand SelectAllCommand { get; }
        public RelayCommand ToggleActiveCommand { get; }
        public RelayCommand ImportCommand { get; }
        public RelayCommand TemplateCommand { get; }
        public RelayCommand MatchPhotosCommand { get; }
        public RelayCommand DemoCommand { get; }

        public EmployeeViewModel(LotteryAppContext app)
        {
            _app = app;
            Employees.CollectionChanged += OnEmployeesChanged;
            AddCommand = new RelayCommand(Add);
            EditCommand = new RelayCommand(Edit, () => SelectedEmployee != null);
            DeleteCommand = new RelayCommand(Delete, () => SelectedEmployee != null);
            BatchDeleteCommand = new RelayCommand(BatchDelete, () => SelectedCount > 0);
            SelectAllCommand = new RelayCommand(SelectAll);
            ToggleActiveCommand = new RelayCommand(ToggleActive, () => SelectedEmployee != null);
            ImportCommand = new RelayCommand(Import);
            TemplateCommand = new RelayCommand(ExportTemplate);
            MatchPhotosCommand = new RelayCommand(MatchPhotos);
            DemoCommand = new RelayCommand(CreateDemo);
            Refresh();
        }

        private void OnEmployeesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null)
                foreach (Employee old in e.OldItems) old.PropertyChanged -= OnEmployeePropertyChanged;
            if (e.NewItems != null)
                foreach (Employee item in e.NewItems) item.PropertyChanged += OnEmployeePropertyChanged;
            NotifySelectionChanged();
        }

        private void OnEmployeePropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Employee.IsSelected)) NotifySelectionChanged();
        }

        private void NotifySelectionChanged()
        {
            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(AllSelected));
            OnPropertyChanged(nameof(BatchDeleteText));
            BatchDeleteCommand?.RaiseCanExecuteChanged();
        }

        public void Refresh()
        {
            Employees.Clear();
            foreach (var e in _app.Db.GetEmployees()) Employees.Add(e);
            Status = string.Format("共 {0} 名员工，其中 {1} 名参与抽奖",
                Employees.Count, Employees.Count(e => e.IsActive));
            RaiseCommands();
        }

        private void RaiseCommands()
        {
            EditCommand.RaiseCanExecuteChanged();
            DeleteCommand.RaiseCanExecuteChanged();
            ToggleActiveCommand.RaiseCanExecuteChanged();
        }

        private void Add()
        {
            var w = new EmployeeEditWindow(null);
            if (w.ShowDialog() != true) return;
            var e = w.Employee;
            if (!_app.Db.AddEmployee(e))
            { Warn("添加失败：工号「" + e.EmployeeNo + "」已存在。"); return; }
            _app.Db.AddLog("新增员工", e.EmployeeNo + " " + e.Name + " " + e.Department);
            Refresh();
            SelectedEmployee = Employees.FirstOrDefault(x => x.Id == e.Id);
        }

        private void Edit()
        {
            if (SelectedEmployee == null) return;
            var copy = new Employee
            {
                Id = SelectedEmployee.Id, EmployeeNo = SelectedEmployee.EmployeeNo,
                Name = SelectedEmployee.Name, Department = SelectedEmployee.Department,
                IsActive = SelectedEmployee.IsActive, PhotoPath = SelectedEmployee.PhotoPath
            };
            var w = new EmployeeEditWindow(copy);
            if (w.ShowDialog() != true) return;
            if (!_app.Db.UpdateEmployee(copy))
            { Warn("修改失败：工号「" + copy.EmployeeNo + "」已被其他员工使用。"); return; }
            _app.Db.AddLog("编辑员工", copy.EmployeeNo + " " + copy.Name);
            Refresh();
        }

        private void Delete()
        {
            if (SelectedEmployee == null) return;
            var e = SelectedEmployee;
            if (!Confirm("确定删除员工「" + e.EmployeeNo + " " + e.Name + "」吗？\n其历史中奖记录将保留，但不再参与后续抽奖。"))
                return;
            _app.Db.DeleteEmployee(e.Id);
            _app.Db.AddLog("删除员工", e.EmployeeNo + " " + e.Name);
            Refresh();
        }

        /// <summary>全选 / 取消全选当前列表中的员工</summary>
        private void SelectAll()
        {
            bool target = !AllSelected;
            foreach (var e in Employees) e.IsSelected = target;
            NotifySelectionChanged();
        }

        /// <summary>批量删除勾选员工：二次确认后在一个事务中删除，历史中奖记录保留</summary>
        private void BatchDelete()
        {
            var chosen = Employees.Where(e => e.IsSelected).ToList();
            if (chosen.Count == 0) return;
            string sample = string.Join("、", chosen.Take(5).Select(e => e.EmployeeNo + " " + e.Name));
            string more = chosen.Count > 5 ? " 等" : "";
            if (!Confirm(string.Format("确定批量删除选中的 {0} 名员工吗？\n（{1}{2}）\n其历史中奖记录将保留，但不再参与后续抽奖。",
                chosen.Count, sample, more)))
                return;
            int n = _app.Db.DeleteEmployees(chosen.Select(e => e.Id));
            _app.Db.AddLog("批量删除员工", string.Format("删除 {0} 人：{1}{2}", n, sample, more));
            Info("已批量删除 " + n + " 名员工，历史中奖记录已保留。");
            Refresh();
        }

        private void ToggleActive()
        {
            if (SelectedEmployee == null) return;
            var e = SelectedEmployee;
            _app.Db.SetEmployeeActive(e.Id, !e.IsActive);
            _app.Db.AddLog(e.IsActive ? "禁用员工参与" : "启用员工参与", e.EmployeeNo + " " + e.Name);
            Refresh();
        }

        private void Import()
        {
            using (var d = new OpenFileDialog { Filter = "名单文件|*.xlsx;*.xlsm;*.csv", Title = "选择员工名单" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                string err;
                int n = ImportExportService.ImportEmployees(d.FileName, _app.Db, out err);
                if (n > 0) { Info("成功导入 " + n + " 名员工。"); Refresh(); }
                else Warn(err);
            }
        }

        private void ExportTemplate()
        {
            using (var d = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "员工导入模板.xlsx" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                ImportExportService.ExportEmployeeTemplate(d.FileName);
                Info("模板已生成：" + d.FileName);
            }
        }

        private void MatchPhotos()
        {
            using (var d = new FolderBrowserDialog { Description = "选择员工照片文件夹（文件名用工号或姓名）" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                int n = ImportExportService.MatchPhotos(_app.Db, d.SelectedPath);
                Info("扫描完成，匹配到 " + n + " 位员工的照片。");
                Refresh();
            }
        }

        private void CreateDemo()
        {
            if (!Confirm("将批量生成 1000 名演示员工（工号 100001~101000），仅用于测试，是否继续？"))
                return;
            string[] surnames = { "张", "李", "王", "赵", "陈", "刘", "杨", "黄", "周", "吴", "徐", "孙", "胡", "朱", "高", "林", "何", "郭", "马", "罗" };
            string[] given = { "伟", "芳", "娜", "敏", "静", "丽", "强", "磊", "洋", "艳", "勇", "军", "杰", "娟", "涛", "明", "超", "霞", "平", "秀英" };
            string[] depts = { "研发中心", "产品部", "市场部", "运营部", "财务部", "人力资源部", "销售部", "客户成功部", "行政部" };
            var rnd = new Random(2026); // 仅用于生成演示名单，不用于抽奖
            var existing = new System.Collections.Generic.HashSet<string>(
                _app.Db.GetEmployees().Select(e => e.EmployeeNo), StringComparer.OrdinalIgnoreCase);
            var list = new System.Collections.Generic.List<Employee>();
            for (int i = 100001; i <= 101000; i++)
            {
                string no = i.ToString();
                if (existing.Contains(no)) continue;
                list.Add(new Employee
                {
                    EmployeeNo = no,
                    Name = surnames[rnd.Next(surnames.Length)] + given[rnd.Next(given.Length)],
                    Department = depts[rnd.Next(depts.Length)],
                    IsActive = true
                });
            }
            if (list.Count > 0) _app.Db.BulkInsertEmployees(list);
            _app.Db.AddLog("生成演示员工", "新增 " + list.Count + " 人");
            Info("已生成 " + list.Count + " 名演示员工。");
            Refresh();
        }
    }
}
