using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using AnnualLottery.Services;

namespace AnnualLottery.ViewModels
{
    /// <summary>检查更新窗口视图模型：查询 GitHub Release、下载校验、静默安装并重启</summary>
    public class UpdateViewModel : ViewModelBase
    {
        private readonly LotteryAppContext _app;
        private CancellationTokenSource _cts;
        private DateTime _lastCheckLocal = DateTime.MinValue;
        private UpdateInfo _info;
        private bool _isChecking;
        private bool _isDownloading;
        private double _downloadProgress;
        private string _statusText = "正在连接 GitHub 检查最新版本…";

        public string CurrentVersionText { get { return UpdateService.CurrentVersionText; } }
        public string LatestVersionText { get { return _info == null ? "—" : _info.Version; } }
        public string PublishedAtText
        {
            get
            {
                if (_info == null || string.IsNullOrWhiteSpace(_info.PublishedAt)) return "—";
                DateTime dt;
                if (DateTime.TryParse(_info.PublishedAt, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
                    return dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                return _info.PublishedAt;
            }
        }
        public string SizeText { get { return _info == null ? "" : UpdateService.FormatSize(_info.FileSizeBytes); } }
        public string ReleaseNotes { get { return _info == null ? "" : (_info.ReleaseNotes ?? "").Trim(); } }
        public string ReleaseTitle { get { return _info == null ? "" : _info.Title; } }
        public bool HasUpdate { get { return _info != null && _info.HasUpdate; } }
        public bool HasInstaller { get { return _info != null && !string.IsNullOrWhiteSpace(_info.DownloadUrl); } }
        public bool IsUpToDate { get { return _info != null && !_info.HasUpdate; } }

        /// <summary>确认弹框的归属窗口（侧边栏页由设置中心注入，独立窗口由自身注入）</summary>
        public Window Owner { get; set; }
        public bool AutoCheckUpdate
        {
            get { return _app == null || _app.Settings.AutoCheckUpdate; }
            set
            {
                if (_app != null)
                {
                    _app.Settings.AutoCheckUpdate = value;
                    OnPropertyChanged(nameof(AutoCheckUpdate));
                    SettingsVm?.RefreshUpdateInfo();
                }
            }
        }
        public string LastUpdateCheckText
        {
            get
            {
                string raw = _app == null ? "" : _app.Settings.LastUpdateCheckUtc;
                if (string.IsNullOrWhiteSpace(raw)) return "尚未自动检查";
                DateTime dt;
                if (DateTime.TryParse(raw, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
                    return dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                return raw;
            }
        }
        /// <summary>设置中心视图模型（用于同步自动更新状态提示）</summary>
        public SettingsViewModel SettingsVm { get; set; }

        public bool IsChecking
        {
            get { return _isChecking; }
            private set { SetProperty(ref _isChecking, value); RaiseButtons(); }
        }
        public bool IsDownloading
        {
            get { return _isDownloading; }
            private set { SetProperty(ref _isDownloading, value); RaiseButtons(); }
        }
        public double DownloadProgress
        {
            get { return _downloadProgress; }
            private set { SetProperty(ref _downloadProgress, value); }
        }
        public string StatusText
        {
            get { return _statusText; }
            private set { SetProperty(ref _statusText, value); }
        }
        public bool CanDownload
        {
            get { return HasUpdate && HasInstaller && !IsChecking && !IsDownloading; }
        }
        public bool CanRefresh { get { return !IsChecking && !IsDownloading; } }

        public RelayCommand DownloadCommand { get; }
        public RelayCommand OpenReleasePageCommand { get; }
        public RelayCommand RefreshCommand { get; }

        /// <summary>获取到新版本信息时通知设置中心刷新提示</summary>
        public event Action<UpdateInfo> UpdateStateChanged;

        public UpdateViewModel(LotteryAppContext app, Window owner = null,
            UpdateCheckResult initial = null, bool autoCheck = true)
        {
            _app = app;
            Owner = owner;
            DownloadCommand = new RelayCommand(Download, () => CanDownload);
            OpenReleasePageCommand = new RelayCommand(() => UpdateService.OpenReleasePage());
            RefreshCommand = new RelayCommand(() => Check(true));
            if (initial != null && initial.Success)
                Apply(initial.Latest);
            else if (autoCheck)
                Check(true);
            else
                StatusText = "点击「检查更新」连接 GitHub Release 获取最新版本；开启自动检查后，启动时会每天静默检查一次。";
        }

        /// <summary>检查更新；非强制模式下 30 秒内复用已有结果，避免频繁点击触发 GitHub 限流</summary>
        public async void Check(bool force = false)
        {
            if (!force && _info != null && (DateTime.Now - _lastCheckLocal) < TimeSpan.FromSeconds(30))
            {
                StatusText = _info.HasUpdate
                    ? "发现新版本 v" + _info.Version + "（" + UpdateService.FormatSize(_info.FileSizeBytes) + "），可点击「立即下载并安装」升级"
                    : "当前已是最新版本（v" + _info.Version + "）";
                return;
            }
            Cancel();
            _lastCheckLocal = DateTime.Now;
            _cts = new CancellationTokenSource();
            if (_app != null) _app.Settings.LastUpdateCheckUtc =
                DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            IsChecking = true;
            DownloadProgress = 0;
            StatusText = "正在连接 GitHub 检查最新版本…";
            var result = await UpdateService.CheckAsync(_cts.Token).ConfigureAwait(true);
            IsChecking = false;
            if (!result.Success)
            {
                StatusText = "检查更新失败：" + result.Error + "（离线不影响抽奖使用）";
                OnPropertyChanged(nameof(LastUpdateCheckText));
                UpdateStateChanged?.Invoke(null);
                return;
            }
            Apply(result.Latest);
        }

        private void Apply(UpdateInfo info)
        {
            _info = info;
            if (info == null)
                StatusText = "未获取到版本信息";
            else if (!info.HasUpdate)
                StatusText = "当前已是最新版本（v" + info.Version + "）";
            else if (string.IsNullOrWhiteSpace(info.DownloadUrl))
                StatusText = "发现新版本 v" + info.Version + "，未附带安装包，请前往 GitHub 发布页下载";
            else
                StatusText = "发现新版本 v" + info.Version + "（" + UpdateService.FormatSize(info.FileSizeBytes)
                             + "），可点击「立即下载并安装」升级";
            SettingsViewModel.LastKnownUpdate = info;
            OnPropertyChanged("");
            OnPropertyChanged(nameof(LastUpdateCheckText));
            SettingsVm?.RefreshUpdateInfo();
            UpdateStateChanged?.Invoke(info);
            RaiseButtons();
        }

        private async void Download()
        {
            if (_info == null || !_info.HasUpdate || !_info.HasInstaller || IsDownloading) return;
            Cancel();
            _cts = new CancellationTokenSource();
            IsDownloading = true;
            DownloadProgress = 0;
            StatusText = "正在下载 " + _info.AssetName + "…";
            var progress = new Progress<double>(p =>
            {
                double pct = Math.Round(p * 100, 1);
                DownloadProgress = pct;
                StatusText = "正在下载安装包… " + pct.ToString("0.0", CultureInfo.InvariantCulture) + "%";
            });
            try
            {
                string path = await UpdateService.DownloadAsync(_info, progress, _cts.Token).ConfigureAwait(true);
                StatusText = "下载与校验完成，等待确认安装…";
                string message =
                    "新版本 v" + _info.Version + " 安装包已下载并校验通过（"
                    + UpdateService.FormatSize(_info.FileSizeBytes) + "）。\n\n"
                    + "点击「确定」将退出当前程序，自动静默安装并重新启动。\n"
                    + "安装期间如弹出 Windows 用户账户控制（UAC）提示，请点击「是」。\n\n"
                    + "建议先确认中奖数据与人员名单已备份。现在开始更新吗？";
                if (MessageBox.Show(Owner, message, "确认安装更新",
                        MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                {
                    StatusText = "已保留安装包，暂未安装（可在设置中心继续更新）";
                    return;
                }
                try
                {
                    _app.Db.AddLog("自动更新", "从 v" + UpdateService.CurrentVersionText + " 更新至 v" + _info.Version);
                    UpdateService.InstallAndRestart(path);
                    Application.Current.Shutdown();
                }
                catch (Exception ex) { Warn("启动安装更新失败：" + ex.Message); }
            }
            catch (OperationCanceledException)
            {
                StatusText = "下载已取消";
            }
            catch (Exception ex)
            {
                StatusText = "下载失败：" + ex.Message;
                Warn("下载更新失败：" + ex.Message);
            }
            finally
            {
                IsDownloading = false;
                RaiseButtons();
            }
        }

        public void Cancel()
        {
            try
            {
                if (_cts != null && !_cts.IsCancellationRequested) _cts.Cancel();
            }
            catch { }
        }

        private void RaiseButtons()
        {
            OnPropertyChanged(nameof(CanDownload));
            OnPropertyChanged(nameof(CanRefresh));
            (DownloadCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }
}
