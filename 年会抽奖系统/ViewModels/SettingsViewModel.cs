using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnnualLottery.Models;
using AnnualLottery.Services;
using AnnualLottery.Views;
using DrawMode = AnnualLottery.Models.DrawMode;

namespace AnnualLottery.ViewModels
{
    public class SettingsViewModel : ViewModelBase
    {
        /// <summary>最近一次检查到的 GitHub Release 信息（由后台检查或更新窗口写入）</summary>
        public static UpdateInfo LastKnownUpdate { get; set; }

        private readonly LotteryAppContext _app;
        private string _status;
        private bool _autoCheckUpdate;

        public string CompanyName { get; set; }
        public string EventTitle { get; set; }
        public bool AllowRepeatWin { get; set; }
        public int AnimationDurationMs { get; set; }
        public int WinnerShowSeconds { get; set; }
        public DrawMode DrawMode { get; set; }
        public PhotoScrollMode PhotoScrollMode { get; set; }
        public int IdDigits { get; set; }
        public NumberPoolSource NumberPoolSource { get; set; }
        public bool AnimationEnabled { get; set; }
        public int ParticleCount { get; set; }
        public string ImportFormatHint { get; set; }
        public bool MusicEnabled { get; set; }
        public double MusicVolume { get; set; }
        public double ScrollSlowSpeed { get; set; }
        public double ScrollFastSpeed { get; set; }
        public int AutoDrawSeconds { get; set; }
        public string ThemeBackgroundPath { get; set; }
        private double _themeOverlayOpacity;
        public double ThemeOverlayOpacity
        {
            get { return _themeOverlayOpacity; }
            set
            {
                if (SetProperty(ref _themeOverlayOpacity, value))
                {
                    _app.Settings.ThemeOverlayOpacity = value;
                    OnPropertyChanged(nameof(ThemePreview));
                    SettingsSaved?.Invoke();
                }
            }
        }
        private ImageSource _themePreview;
        public ImageSource ThemePreview { get { return _themePreview; } private set { SetProperty(ref _themePreview, value); } }
        public string ThemeStatus
        {
            get
            {
                return _app.ThemeBackgroundImage == null
                    ? "当前使用内置「2027 丁未羊年」动态主题"
                    : "当前使用自定义主题背景（自动 Cover 铺满任意分辨率）";
            }
        }
        public ObservableCollection<string> MusicPlaylist { get; } = new ObservableCollection<string>();
        public string MusicStatus { get { return _app.Music.Status; } }        public string AutoLoadSummary { get { return _app.AutoLoadSummary; } }
        public string PeopleDirectory { get { return _app.PeopleDirectory; } }
        public string MusicDirectory { get { return _app.MusicDirectory; } }
        public string ThemeDirectory { get { return _app.ThemeDirectory; } }

        public ObservableCollection<string> DrawModeOptions { get; } = new ObservableCollection<string> { "照片墙抽奖", "编号滚动抽奖", "名单滚动抽奖" };
        public ObservableCollection<string> ScrollModeOptions { get; } = new ObservableCollection<string>
        { "横向滚动", "纵向滚动", "中央轮播", "随机漂浮", "球面环绕(3D)", "环形旋转", "隧道推进", "翻转矩阵", "弹幕飞入" };
        public ObservableCollection<string> PoolOptions { get; } = new ObservableCollection<string> { "按工号位数自动生成", "仅从导入员工名单抽取" };
        public ObservableCollection<OperationLog> Logs { get; } = new ObservableCollection<OperationLog>();

        public bool AutoCheckUpdate
        {
            get { return _autoCheckUpdate; }
            set { SetProperty(ref _autoCheckUpdate, value); }
        }
        public string CurrentVersionText { get { return UpdateService.CurrentVersionText; } }
        public string LatestUpdateVersionText
        {
            get
            {
                var info = LastKnownUpdate;
                return info == null ? "尚未检查" : ("v" + info.Version);
            }
        }
        public string LastUpdateCheckText
        {
            get
            {
                string raw = _app.Settings.LastUpdateCheckUtc;
                if (string.IsNullOrWhiteSpace(raw)) return "尚未自动检查";
                DateTime dt;
                if (DateTime.TryParse(raw, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
                    return dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                return raw;
            }
        }
        public bool HasNewVersion { get { return LastKnownUpdate != null && LastKnownUpdate.HasUpdate; } }
        public string UpdateHint
        {
            get
            {
                var info = LastKnownUpdate;
                if (info == null) return "点击「检查更新」连接 GitHub Release 获取最新版本；开启自动检查后，启动时会每天静默检查一次，发现新版本仅在大屏状态条提示，不弹窗打断现场。";
                if (!info.HasUpdate) return "当前已是最新版本 v" + info.Version + "。";
                return "发现新版本 v" + info.Version + "（" + UpdateService.FormatSize(info.FileSizeBytes)
                       + "），点击「检查更新」可下载并自动安装。";
            }
        }

        public string Status
        {
            get { return _status; }
            set { SetProperty(ref _status, value); }
        }

        public string DataDirectory { get { return _app.DataDirectory; } }
        public string DatabasePath { get { return _app.Db.DatabasePath; } }

        public RelayCommand SaveCommand { get; }
        public RelayCommand BackupCommand { get; }
        public RelayCommand RestoreCommand { get; }
        public RelayCommand OpenFolderCommand { get; }
        public RelayCommand OpenPeopleFolderCommand { get; }
        public RelayCommand OpenMusicFolderCommand { get; }
        public RelayCommand RefreshMusicCommand { get; }
        public RelayCommand MusicToggleCommand { get; }
        public RelayCommand RefreshLogsCommand { get; }
        public RelayCommand BrowseThemeCommand { get; }
        public RelayCommand ClearThemeCommand { get; }
        public RelayCommand UseThemeFolderCommand { get; }
        public RelayCommand OpenThemeFolderCommand { get; }
        public RelayCommand CheckUpdateCommand { get; }
        /// <summary>设置中心侧边栏第 5 页：检查更新（进入该页时触发检查与下载）</summary>
        public UpdateViewModel UpdateVm { get; }

        /// <summary>请求打开左侧导航栏「检查更新」页</summary>
        public event Action OpenUpdateSectionRequested;
        /// <summary>设置保存成功后触发，由设置中心同步到抽奖大屏（滚动方式/速度立即生效）</summary>
        public event Action SettingsSaved;

        public SettingsViewModel(LotteryAppContext app)
        {
            _app = app;
            UpdateVm = new UpdateViewModel(app, null, null, false) { SettingsVm = this };
            UpdateVm.UpdateStateChanged += info =>
            {
                if (info != null && info.HasUpdate)
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var main = System.Windows.Application.Current.MainWindow.DataContext as MainViewModel;
                        if (main != null)
                            main.DrawVm.UpdateNoticeText = "发现新版本 v" + info.Version + " · Ctrl+S 进入系统设置升级";
                    }));
            };
            SaveCommand = new RelayCommand(Save);
            BackupCommand = new RelayCommand(Backup);
            RestoreCommand = new RelayCommand(Restore);
            OpenFolderCommand = new RelayCommand(() => { if (Directory.Exists(DataDirectory)) Process.Start(DataDirectory); });
            OpenPeopleFolderCommand = new RelayCommand(() => { if (Directory.Exists(PeopleDirectory)) Process.Start(PeopleDirectory); });
            OpenMusicFolderCommand = new RelayCommand(() => { if (Directory.Exists(MusicDirectory)) Process.Start(MusicDirectory); });
            RefreshMusicCommand = new RelayCommand(() =>
            {
                _app.Music.RefreshPlaylist();
                LoadMusicPlaylist();
                Info("已重新扫描背景音乐文件夹，共 " + MusicPlaylist.Count + " 首。");
            });
            MusicToggleCommand = new RelayCommand(() =>
            {
                _app.Music.Toggle();
                MusicEnabled = _app.Music.Enabled;
                OnPropertyChanged(nameof(MusicEnabled));
                OnPropertyChanged(nameof(MusicStatus));
            });
            RefreshLogsCommand = new RelayCommand(LoadLogs);
            BrowseThemeCommand = new RelayCommand(BrowseTheme);
            ClearThemeCommand = new RelayCommand(ClearTheme);
            UseThemeFolderCommand = new RelayCommand(UseThemeFolder);
            OpenThemeFolderCommand = new RelayCommand(() =>
            {
                if (Directory.Exists(ThemeDirectory)) Process.Start(ThemeDirectory);
            });
            CheckUpdateCommand = new RelayCommand(RequestUpdateSection);
            Load();
        }

        /// <summary>请求切换到左侧红色导航栏「检查更新」页</summary>
        public void RequestUpdateSection()
        {
            OpenUpdateSectionRequested?.Invoke();
        }

        /// <summary>通知设置页更新版本状态属性</summary>
        public void RefreshUpdateInfo()
        {
            OnPropertyChanged(nameof(AutoCheckUpdate));
            OnPropertyChanged(nameof(CurrentVersionText));
            OnPropertyChanged(nameof(LatestUpdateVersionText));
            OnPropertyChanged(nameof(LastUpdateCheckText));
            OnPropertyChanged(nameof(HasNewVersion));
            OnPropertyChanged(nameof(UpdateHint));
        }

        public void Load()
        {
            var s = _app.Settings;
            CompanyName = s.CompanyName;
            EventTitle = s.EventTitle;
            AllowRepeatWin = s.AllowRepeatWin;
            AnimationDurationMs = s.AnimationDurationMs;
            WinnerShowSeconds = s.WinnerShowSeconds;
            DrawMode = s.DrawMode;
            PhotoScrollMode = s.PhotoScrollMode;
            IdDigits = s.IdDigits;
            NumberPoolSource = s.NumberPoolSource;
            AnimationEnabled = s.AnimationEnabled;
            ParticleCount = s.ParticleCount;
            ImportFormatHint = s.ImportFormatHint;
            MusicEnabled = s.MusicEnabled;
            MusicVolume = s.MusicVolume;
            ScrollSlowSpeed = s.ScrollSlowSpeed;
            ScrollFastSpeed = s.ScrollFastSpeed;
            AutoDrawSeconds = s.AutoDrawSeconds;
            ThemeBackgroundPath = s.ThemeBackgroundPath == "builtin" ? "" : s.ThemeBackgroundPath;
            _themeOverlayOpacity = s.ThemeOverlayOpacity;
            AutoCheckUpdate = s.AutoCheckUpdate;
            RefreshUpdateInfo();
            LoadMusicPlaylist();
            LoadLogs();
            RefreshThemePreview();
            OnPropertyChanged("");
        }

        private void RefreshThemePreview()
        {
            ThemePreview = _app.ThemeBackgroundImage;
            OnPropertyChanged(nameof(ThemeStatus));
            OnPropertyChanged(nameof(ThemeOverlayOpacity));
        }

        private void BrowseTheme()
        {
            using (var d = new OpenFileDialog
            {
                Title = "选择主题背景图片",
                Filter = "图片|*.jpg;*.jpeg;*.png;*.bmp;*.gif"
            })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                try
                {
                    _app.Settings.ThemeBackgroundPath = d.FileName;
                    _app.RefreshThemeBackground();
                    ThemeBackgroundPath = d.FileName;
                    RefreshThemePreview();
                    Status = "主题背景已应用：" + d.FileName;
                    SettingsSaved?.Invoke();
                }
                catch (Exception ex) { Warn("加载主题背景失败：" + ex.Message); }
            }
        }

        private void ClearTheme()
        {
            _app.Settings.ThemeBackgroundPath = "builtin";
            _app.RefreshThemeBackground();
            ThemeBackgroundPath = "";
            RefreshThemePreview();
            Status = "已恢复内置「2027 丁未羊年」主题";
            SettingsSaved?.Invoke();
        }

        private void UseThemeFolder()
        {
            _app.Settings.ThemeBackgroundPath = "";
            _app.RefreshThemeBackground();
            ThemeBackgroundPath = "";
            RefreshThemePreview();
            Status = _app.ThemeBackgroundImage == null
                ? "「主题背景」文件夹暂无图片，当前仍使用内置羊年主题"
                : "已自动加载「主题背景」文件夹首图";
            SettingsSaved?.Invoke();
        }

        private void LoadMusicPlaylist()
        {
            MusicPlaylist.Clear();
            foreach (var f in _app.Music.Playlist) MusicPlaylist.Add(Path.GetFileName(f));
            OnPropertyChanged(nameof(MusicStatus));
            OnPropertyChanged(nameof(AutoLoadSummary));
        }

        private void LoadLogs()
        {
            Logs.Clear();
            foreach (var l in _app.Db.GetLogs(200)) Logs.Add(l);
        }

        private void Save()
        {
            try
            {
                string themePath = string.IsNullOrWhiteSpace(ThemeBackgroundPath)
                    ? (_app.Settings.ThemeBackgroundPath == "builtin" ? "builtin" : "")
                    : ThemeBackgroundPath.Trim();
                _app.Settings.SaveAll(CompanyName, EventTitle, AllowRepeatWin, AnimationDurationMs,
                    WinnerShowSeconds, DrawMode, PhotoScrollMode, IdDigits, NumberPoolSource,
                    AnimationEnabled, ParticleCount, ImportFormatHint, MusicEnabled, MusicVolume,
                    ScrollSlowSpeed, ScrollFastSpeed, AutoDrawSeconds, themePath, ThemeOverlayOpacity,
                    AutoCheckUpdate);
                _app.Music.ApplySettings(MusicEnabled, MusicVolume);
                _app.RefreshThemeBackground();
                RefreshThemePreview();
                _app.Db.AddLog("修改设置", string.Format("公司={0}，允许重复中奖={1}，动画={2}ms，展示={3}s，音乐={4}，慢速={5}，快速={6}，自动开奖={7}s",
                    CompanyName, AllowRepeatWin, AnimationDurationMs, WinnerShowSeconds, MusicEnabled,
                    ScrollSlowSpeed, ScrollFastSpeed, AutoDrawSeconds));
                Status = "设置已保存";
                Info("设置已保存并生效。");
                LoadMusicPlaylist();
                LoadLogs();
                SettingsSaved?.Invoke();
            }
            catch (Exception ex) { Warn("保存设置失败：" + ex.Message); }
        }

        private void Backup()
        {
            using (var d = new SaveFileDialog
            {
                Filter = "SQLite 数据库备份|*.db",
                FileName = "年会抽奖数据备份_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".db"
            })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                try
                {
                    _app.Db.Backup(d.FileName);
                    _app.Db.AddLog("数据备份", d.FileName);
                    Status = "备份成功：" + d.FileName;
                    Info("备份成功：" + d.FileName);
                    LoadLogs();
                }
                catch (Exception ex) { Warn("备份失败：" + ex.Message); }
            }
        }

        private void Restore()
        {
            using (var d = new OpenFileDialog { Filter = "SQLite 数据库备份|*.db", Title = "选择备份文件" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                if (!Confirm("【二次确认】恢复备份将覆盖当前全部数据（员工、奖项、中奖记录、设置）。\n建议先做一次备份。确定继续吗？"))
                    return;
                try
                {
                    _app.Db.Restore(d.FileName);
                    _app.Settings.Reload();
                    _app.WinnerCsv.Sync(); // 恢复备份后同步中奖结果 CSV
                    _app.Db.AddLog("数据恢复", d.FileName);
                    Load();
                    Status = "恢复成功，请重新进入各页面刷新数据";
                    Info("数据恢复成功，程序数据已重新加载。");
                }
                catch (Exception ex) { Warn("恢复失败：" + ex.Message); }
            }
        }
    }
}
