using System.Collections.ObjectModel;
using System.Linq;
using AnnualLottery.Models;
using AnnualLottery.Services;
using AnnualLottery.Views;

namespace AnnualLottery.ViewModels
{
    public class PrizeViewModel : ViewModelBase
    {
        private readonly LotteryAppContext _app;
        private Prize _selected;

        public ObservableCollection<Prize> Prizes { get; } = new ObservableCollection<Prize>();
        public ObservableCollection<string> WonSummary { get; } = new ObservableCollection<string>();

        public Prize SelectedPrize
        {
            get { return _selected; }
            set { SetProperty(ref _selected, value); Raise(); }
        }

        public RelayCommand AddCommand { get; }
        public RelayCommand EditCommand { get; }
        public RelayCommand DeleteCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand ToggleActiveCommand { get; }

        public PrizeViewModel(LotteryAppContext app)
        {
            _app = app;
            AddCommand = new RelayCommand(Add);
            EditCommand = new RelayCommand(Edit, () => SelectedPrize != null);
            DeleteCommand = new RelayCommand(Delete, () => SelectedPrize != null);
            MoveUpCommand = new RelayCommand(() => Move(true), () => SelectedPrize != null);
            MoveDownCommand = new RelayCommand(() => Move(false), () => SelectedPrize != null);
            ToggleActiveCommand = new RelayCommand(Toggle, () => SelectedPrize != null);
            Refresh();
        }

        public void Refresh()
        {
            Prizes.Clear();
            foreach (var p in _app.Db.GetPrizes()) Prizes.Add(p);
            WonSummary.Clear();
            var recs = _app.Db.GetDrawRecords().Where(r => r.Status == DrawStatus.Won).ToList();
            foreach (var p in Prizes)
            {
                int won = recs.Count(r => r.PrizeId == p.Id);
                WonSummary.Add(string.Format("{0}：{1}/{2}", p.Name, won, p.Count));
            }
            if (SelectedPrize != null)
                SelectedPrize = Prizes.FirstOrDefault(p => p.Id == SelectedPrize.Id);
            Raise();
        }

        private void Raise()
        {
            EditCommand.RaiseCanExecuteChanged();
            DeleteCommand.RaiseCanExecuteChanged();
            MoveUpCommand.RaiseCanExecuteChanged();
            MoveDownCommand.RaiseCanExecuteChanged();
            ToggleActiveCommand.RaiseCanExecuteChanged();
        }

        private void Add()
        {
            var p = new Prize
            {
                Level = Prizes.Count + 1,
                SortOrder = Prizes.Count,
                Count = 1,
                Rounds = 1,
                IsActive = true,
                AllowRepeatWin = false
            };
            var w = new PrizeEditWindow(p);
            if (w.ShowDialog() != true) return;
            p.Id = _app.Db.AddPrize(p);
            _app.Db.AddLog("新增奖项", p.Name + " 人数=" + p.Count + " 轮次=" + p.Rounds);
            Refresh();
            SelectedPrize = Prizes.FirstOrDefault(x => x.Id == p.Id);
        }

        private void Edit()
        {
            if (SelectedPrize == null) return;
            var copy = Clone(SelectedPrize);
            var w = new PrizeEditWindow(copy);
            if (w.ShowDialog() != true) return;
            _app.Db.UpdatePrize(copy);
            _app.Db.AddLog("编辑奖项", copy.Name + " 人数=" + copy.Count + " 轮次=" + copy.Rounds);
            Refresh();
        }

        private void Delete()
        {
            if (SelectedPrize == null) return;
            var p = SelectedPrize;
            if (!Confirm("确定删除奖项「" + p.Name + "」吗？\n该奖项的历史中奖记录仍会保留在记录页。"))
                return;
            _app.Db.DeletePrize(p.Id);
            _app.Db.AddLog("删除奖项", p.Name);
            Refresh();
        }

        private void Move(bool up)
        {
            if (SelectedPrize == null) return;
            _app.Db.MovePrize(SelectedPrize.Id, up);
            int id = SelectedPrize.Id;
            Refresh();
            SelectedPrize = Prizes.FirstOrDefault(p => p.Id == id);
        }

        private void Toggle()
        {
            if (SelectedPrize == null) return;
            var p = SelectedPrize;
            p.IsActive = !p.IsActive;
            _app.Db.UpdatePrize(p);
            _app.Db.AddLog(p.IsActive ? "启用奖项" : "禁用奖项", p.Name);
            Refresh();
        }

        private static Prize Clone(Prize p)
        {
            return new Prize
            {
                Id = p.Id, Name = p.Name, Count = p.Count, Level = p.Level,
                SortOrder = p.SortOrder, IsActive = p.IsActive, AllowRepeatWin = p.AllowRepeatWin,
                Rounds = p.Rounds, PrizeImagePath = p.PrizeImagePath,
                WhiteCutoutThreshold = p.WhiteCutoutThreshold,
                PrizeDescription = p.PrizeDescription, PhotoFolder = p.PhotoFolder,
                DrawMode = p.DrawMode, DrawModeFollowGlobal = p.DrawModeFollowGlobal,
                PhotoScrollMode = p.PhotoScrollMode, BatchCount = p.BatchCount,
                IdDigits = p.IdDigits, IdDigitsFollowGlobal = p.IdDigitsFollowGlobal
            };
        }
    }
}
