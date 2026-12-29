using System.Windows.Input;
using AnnualLottery.Services;

namespace AnnualLottery.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        public EmployeeViewModel EmployeeVm { get; }
        public PrizeViewModel PrizeVm { get; }
        public DrawViewModel DrawVm { get; }
        public RecordViewModel RecordVm { get; }
        public SettingsViewModel SettingsVm { get; }

        private object _current;
        public object Current
        {
            get { return _current; }
            private set { SetProperty(ref _current, value); }
        }

        public RelayCommand NavigateEmployeeCommand { get; }
        public RelayCommand NavigatePrizeCommand { get; }
        public RelayCommand NavigateDrawCommand { get; }
        public RelayCommand NavigateRecordCommand { get; }
        public RelayCommand NavigateSettingsCommand { get; }

        public string CompanyName { get { return SettingsVm.CompanyName; } }
        public string EventTitle { get { return SettingsVm.EventTitle; } }

        public MainViewModel(LotteryAppContext app)
        {
            EmployeeVm = new EmployeeViewModel(app);
            PrizeVm = new PrizeViewModel(app);
            DrawVm = new DrawViewModel(app);
            RecordVm = new RecordViewModel(app);
            SettingsVm = new SettingsViewModel(app);

            NavigateEmployeeCommand = new RelayCommand(() => { EmployeeVm.Refresh(); Current = EmployeeVm; });
            NavigatePrizeCommand = new RelayCommand(() => { PrizeVm.Refresh(); Current = PrizeVm; });
            NavigateDrawCommand = new RelayCommand(() => { DrawVm.Refresh(); Current = DrawVm; });
            NavigateRecordCommand = new RelayCommand(() => { RecordVm.Refresh(); Current = RecordVm; });
            NavigateSettingsCommand = new RelayCommand(() => { SettingsVm.Load(); Current = SettingsVm; });

            Current = DrawVm; // 默认进入抽奖大屏页
        }

        public void RefreshHeader()
        {
            OnPropertyChanged(nameof(CompanyName));
            OnPropertyChanged(nameof(EventTitle));
        }
    }
}
