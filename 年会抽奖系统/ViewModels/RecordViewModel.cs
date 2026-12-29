using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AnnualLottery.Models;
using AnnualLottery.Services;

namespace AnnualLottery.ViewModels
{
    public class RecordViewModel : ViewModelBase
    {
        private readonly LotteryAppContext _app;
        private DrawRecord _selectedRecord;
        private int _filterPrizeId = -1;
        private string _filterStatus = "全部";

        public ObservableCollection<DrawRecord> Records { get; } = new ObservableCollection<DrawRecord>();
        public ObservableCollection<Prize> Prizes { get; } = new ObservableCollection<Prize>();
        public ObservableCollection<string> StatusOptions { get; } = new ObservableCollection<string> { "全部", "中奖", "弃奖", "已重抽" };

        public DrawRecord SelectedRecord
        {
            get { return _selectedRecord; }
            set { SetProperty(ref _selectedRecord, value); Raise(); }
        }

        public int FilterPrizeId
        {
            get { return _filterPrizeId; }
            set { SetProperty(ref _filterPrizeId, value); ApplyFilter(); }
        }

        public string FilterStatus
        {
            get { return _filterStatus; }
            set { SetProperty(ref _filterStatus, value); ApplyFilter(); }
        }

        public string Summary { get { return string.Format("共 {0} 条记录（中奖 {1} / 弃奖 {2} / 已重抽 {3}）",
            Records.Count, Records.Count(r => r.Status == DrawStatus.Won),
            Records.Count(r => r.Status == DrawStatus.Forfeited),
            Records.Count(r => r.Status == DrawStatus.Redrawn)); } }

        public RelayCommand ExportWinnersXlsxCommand { get; }
        public RelayCommand ExportWinnersCsvCommand { get; }
        public RelayCommand ExportAllCommand { get; }
        public RelayCommand ForfeitCommand { get; }
        public RelayCommand RedrawCommand { get; }
        public RelayCommand ResetPrizeCommand { get; }
        public RelayCommand ResetAllCommand { get; }
        public RelayCommand RefreshCommand { get; }

        public RecordViewModel(LotteryAppContext app)
        {
            _app = app;
            ExportWinnersXlsxCommand = new RelayCommand(() => Export(true, true));
            ExportWinnersCsvCommand = new RelayCommand(() => Export(false, true));
            ExportAllCommand = new RelayCommand(() => Export(true, false));
            ForfeitCommand = new RelayCommand(Forfeit, () => SelectedRecord != null && SelectedRecord.Status == DrawStatus.Won);
            RedrawCommand = new RelayCommand(Redraw, () => SelectedRecord != null &&
                (SelectedRecord.Status == DrawStatus.Won || SelectedRecord.Status == DrawStatus.Forfeited));
            ResetPrizeCommand = new RelayCommand(ResetPrize, () => FilterPrizeId > 0);
            ResetAllCommand = new RelayCommand(() => ResetAllWithConfirm());
            RefreshCommand = new RelayCommand(Refresh);
            Refresh();
        }

        public void Refresh()
        {
            Prizes.Clear();
            Prizes.Add(new Prize { Id = -1, Name = "全部奖项" });
            foreach (var p in _app.Db.GetPrizes()) Prizes.Add(p);
            if (!Prizes.Any(p => p.Id == _filterPrizeId)) _filterPrizeId = -1;
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            Records.Clear();
            foreach (var r in _app.Db.GetDrawRecords())
            {
                if (_filterPrizeId > 0 && r.PrizeId != _filterPrizeId) continue;
                if (_filterStatus != "全部" && r.Status != _filterStatus) continue;
                Records.Add(r);
            }
            OnPropertyChanged(nameof(Summary));
            Raise();
        }

        private void Raise()
        {
            ForfeitCommand.RaiseCanExecuteChanged();
            RedrawCommand.RaiseCanExecuteChanged();
            ResetPrizeCommand.RaiseCanExecuteChanged();
        }

        private void Export(bool xlsx, bool onlyWon)
        {
            using (var d = new SaveFileDialog
            {
                Filter = xlsx ? "Excel 文件|*.xlsx" : "CSV 文件|*.csv",
                FileName = onlyWon ? (xlsx ? "中奖名单.xlsx" : "中奖名单.csv") : "全部抽奖记录.xlsx"
            })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                try
                {
                    int? pid = _filterPrizeId > 0 ? (int?)_filterPrizeId : null;
                    ImportExportService.ExportWinners(_app.Db, d.FileName, xlsx, pid, onlyWon);
                    _app.Db.AddLog("导出数据", Path.GetFileName(d.FileName) + (onlyWon ? "（中奖名单）" : "（全部记录）"));
                    Info("导出成功：" + d.FileName);
                }
                catch (Exception ex)
                {
                    Warn("导出失败：" + ex.Message);
                }
            }
        }

        private void Forfeit()
        {
            if (SelectedRecord == null) return;
            var r = SelectedRecord;
            if (!Confirm("确定将「" + r.EmployeeNo + " " + r.EmployeeName + "」标记为弃奖吗？\n弃奖后该员工可重新进入候选池。"))
                return;
            string err;
            if (!_app.Engine.Forfeit(r.Id, out err)) { Warn(err); return; }
            Info("已记录弃奖。");
            Refresh();
        }

        private void Redraw()
        {
            if (SelectedRecord == null) return;
            var r = SelectedRecord;
            if (!Confirm("确定为「" + r.PrizeName + "」重抽一位中奖者吗？\n原记录将标记为「已重抽」，新结果立即落盘。"))
                return;
            System.Collections.Generic.List<DrawRecord> records;
            string err;
            if (!_app.Engine.Redraw(r.Id, out records, out err)) { Warn(err); return; }
            Info("重抽完成：" + records[0].EmployeeNo + " " + records[0].EmployeeName);
            Refresh();
        }

        private void ResetPrize()
        {
            var p = Prizes.FirstOrDefault(x => x.Id == _filterPrizeId);
            if (p == null || p.Id <= 0) return;
            if (!Confirm("【二次确认】确定重置奖项「" + p.Name + "」的全部中奖记录吗？\n此操作不可撤销，将写入操作日志。"))
                return;
            if (!Confirm("再次确认：真的要清空「" + p.Name + "」的中奖记录吗？")) return;
            int n = _app.Engine.ResetPrize(p.Id, p.Name);
            Info("已重置「" + p.Name + "」，删除 " + n + " 条记录。");
            Refresh();
        }

        /// <summary>重置全部抽奖结果（弹框二次确认；中奖记录页按钮与大屏 Ctrl+Z 共用）</summary>
        /// <returns>是否实际执行了重置</returns>
        public bool ResetAllWithConfirm()
        {
            if (!Confirm("【二次确认】确定重置全部抽奖结果吗？\n所有奖项中奖记录将被清空，此操作不可撤销。"))
                return false;
            if (!Confirm("再次确认：真的要清空全部中奖记录吗？")) return false;
            int n = _app.Engine.ResetAll();
            Info("已重置全部抽奖结果，删除 " + n + " 条记录。");
            Refresh();
            return true;
        }
    }
}
