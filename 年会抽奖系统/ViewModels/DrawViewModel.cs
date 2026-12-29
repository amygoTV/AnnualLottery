using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AnnualLottery.Models;
using AnnualLottery.Services;

namespace AnnualLottery.ViewModels
{
    /// <summary>抽奖大屏页视图模型：照片墙 / 编号滚动 / 名单滚动，空格键开始与停止</summary>
    public class DrawViewModel : ViewModelBase
    {
        /// <summary>名单滚动固定 2 行 × 5 列，共 10 个姓名槽位</summary>
        private const int ListRollSlots = 10;

        private readonly LotteryAppContext _app;
        private readonly DispatcherTimer _animTimer;
        private readonly DispatcherTimer _overlayTimer;

        private Prize _selectedPrize;
        private int _batchCount = 1;
        private bool _drawing;
        private bool _showOverlay;
        private int _countdown;
        private int _lockedCount;
        private int _idDigits;
        private bool _numberRolling;
        private string _numberTarget = "";
        private string _statusMessage = "按空格/回车开始抽奖 · F1~F6 切换奖项 · ↑↓ 调节慢速/抽奖速度 · Ctrl+S 打开设置";
        private DateTime _autoStopAt = DateTime.MaxValue;
        private double _wallSlowSpeed = 2.0;
        private double _wallFastSpeed = 16.0;
        private int _autoCountdown;
        private System.Collections.Generic.List<Employee> _snapshot = new System.Collections.Generic.List<Employee>();
        private DrawMode _drawMode = DrawMode.PhotoWall;
        private PhotoScrollMode _scrollMode = PhotoScrollMode.Horizontal;
        private ImageSource _prizeImage;
        private string _prizeImagePath;

        public ObservableCollection<Prize> Prizes { get; } = new ObservableCollection<Prize>();
        public ObservableCollection<Employee> WallEmployees { get; } = new ObservableCollection<Employee>();
        public ObservableCollection<string> RollingNames { get; } = new ObservableCollection<string>();
        public ObservableCollection<DrawRecord> LatestWinners { get; } = new ObservableCollection<DrawRecord>();

        public string CompanyName { get { return _app.Settings.CompanyName; } }
        public string EventTitle { get { return _app.Settings.EventTitle; } }
        public ImageSource ThemeBackgroundImage { get { return _app.ThemeBackgroundImage; } }
        public double ThemeOverlayOpacity { get { return _app.Settings.ThemeOverlayOpacity; } }
        /// <summary>中奖弹层喜庆动画开关（跟随系统设置）</summary>
        public bool OverlayAnimationEnabled { get { return _app.Settings.AnimationEnabled; } }
        /// <summary>中奖弹层粒子数量（跟随系统设置）</summary>
        public int OverlayParticleCount { get { return _app.Settings.ParticleCount; } }

        /// <summary>主题背景与动画设置变更后通知中奖弹层同步刷新</summary>
        public void NotifyThemeChanged()
        {
            OnPropertyChanged(nameof(ThemeBackgroundImage));
            OnPropertyChanged(nameof(ThemeOverlayOpacity));
            OnPropertyChanged(nameof(OverlayAnimationEnabled));
            OnPropertyChanged(nameof(OverlayParticleCount));
        }

        public Prize SelectedPrize
        {
            get { return _selectedPrize; }
            set
            {
                if (SetProperty(ref _selectedPrize, value))
                {
                    ApplyPrizeConfig();
                    // 切换奖项时同步刷新「已抽/剩余/候选/轮次」与候选池，避免沿用上一个奖项的统计
                    RefreshPrizeStats();
                    OnPropertyChanged(nameof(CompanyName));
                    OnPropertyChanged(nameof(EventTitle));
                    OnPropertyChanged(nameof(PrizeShowcaseTitle));
                }
            }
        }

        /// <summary>从当前奖项配置同步抽奖方式、墙面、每次抽取人数与工号位数</summary>
        private void ApplyPrizeConfig()
        {
            if (_selectedPrize == null)
            {
                DrawMode = _app.Settings.DrawMode;
                ScrollMode = _app.Settings.PhotoScrollMode;
                BatchCount = 1;
                IdDigits = _app.Settings.IdDigits;
            }
            else
            {
                // 抽奖方式默认跟随系统「默认抽奖方式」，仅当奖项显式指定时不跟随
                DrawMode = _selectedPrize.DrawModeFollowGlobal
                    ? _app.Settings.DrawMode
                    : (DrawMode)Math.Max(0, Math.Min(2, _selectedPrize.DrawMode));
                // PhotoScrollMode = -1 表示跟随系统设置里的全局默认模式
                int mode = _selectedPrize.PhotoScrollMode;
                ScrollMode = mode < 0
                    ? _app.Settings.PhotoScrollMode
                    : (PhotoScrollMode)Math.Max(0, Math.Min(8, mode));
                BatchCount = Math.Max(1, Math.Min(20, _selectedPrize.BatchCount > 0 ? _selectedPrize.BatchCount : 1));
                // 工号位数默认跟随系统设置，仅当奖项显式取消「跟随系统设置」时才用奖项自定义值
                IdDigits = _selectedPrize.IdDigitsFollowGlobal
                    ? _app.Settings.IdDigits
                    : Math.Max(1, Math.Min(10, _selectedPrize.IdDigits > 0 ? _selectedPrize.IdDigits : _app.Settings.IdDigits));
            }
            OnPropertyChanged(nameof(TotalCount));
            SyncAnimTimer();
            RefreshIdleNames();
            LoadPrizeImage();
        }

        /// <summary>从右往左第 indexFromRight 位的中文位名（0=个位，1=十位，2=百位…）</summary>
        public static string DigitName(int indexFromRight)
        {
            string[] names = { "个位", "十位", "百位", "千位", "万位", "十万位", "百万位", "千万位", "亿位", "十亿位" };
            return indexFromRight >= 0 && indexFromRight < names.Length
                ? names[indexFromRight] : ("第 " + (indexFromRight + 1) + " 位");
        }

        /// <summary>名单滚动模式空闲时也持续慢速轮动候选姓名，避免大屏空白（固定 2 行 5 列）</summary>
        private void RefreshIdleNames()
        {
            if (DrawMode != DrawMode.ListRoll || IsDrawing) return;
            RollingNames.Clear();
            var pool = WallEmployees.ToList();
            for (int i = 0; i < ListRollSlots; i++)
                RollingNames.Add(pool.Count > 0 ? SecureRandom.Pick(pool).Name : (i == 0 ? "待导入名单" : ""));
        }

        /// <summary>
        /// 名单滚动空闲时保持定时刷新，其余模式仅在抽奖中启动定时器。
        /// 编号滚动与名单滚动的轮动节奏随「抽奖滚动速度 / 慢速滚动速度」实时变化；
        /// 照片墙由 PhotoWallControl 独立按速度渲染，这里保持 45ms 仅用于倒计时检查。
        /// </summary>
        private void SyncAnimTimer()
        {
            if (!IsDrawing && DrawMode != DrawMode.ListRoll)
            {
                _animTimer.Stop();
                return;
            }
            double interval = 45;
            if (IsDrawing && DrawMode != DrawMode.PhotoWall)
                interval = Math.Max(16, Math.Min(260, 640.0 / WallFastSpeed));
            else if (!IsDrawing && DrawMode == DrawMode.ListRoll)
                interval = Math.Max(100, Math.Min(900, 600.0 / WallSlowSpeed));
            _animTimer.Interval = TimeSpan.FromMilliseconds(interval);
            _animTimer.Start();
        }

        /// <summary>角落奖品图样卡标题：「奖项名 · 奖品说明」（未填写说明时仅显示奖项名）</summary>
        public string PrizeShowcaseTitle
        {
            get
            {
                var p = _selectedPrize;
                if (p == null) return "";
                string desc = (p.PrizeDescription ?? "").Trim();
                return string.IsNullOrEmpty(desc) ? p.Name : p.Name + " · " + desc;
            }
        }

        /// <summary>当前奖项的奖品图样（手动在奖项设置中指定路径，切换奖项或刷新设置后即时同步）</summary>
        public ImageSource PrizeImage
        {
            get { return _prizeImage; }
            private set { SetProperty(ref _prizeImage, value); }
        }

        private void LoadPrizeImage()
        {
            string path = (_selectedPrize?.PrizeImagePath ?? "").Trim();
            int threshold = _selectedPrize != null ? _selectedPrize.WhiteCutoutThreshold : -1;
            string cacheKey = path + "|" + threshold;
            if (cacheKey == _prizeImagePath) return;
            _prizeImagePath = cacheKey;
            if (string.IsNullOrWhiteSpace(path)) { PrizeImage = null; return; }
            if (!Path.IsPathRooted(path)) path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);
            if (!File.Exists(path)) { PrizeImage = null; return; }
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(path, UriKind.Absolute);
                bi.CacheOption = BitmapCacheOption.OnLoad; // 立即解码，避免锁定文件
                bi.EndInit();
                bi.Freeze();
                // 奖品图样按白底图设计：自动抠除与边缘连通的白底并羽化边缘，融入红色大屏
                PrizeImage = WhiteBackgroundRemover.Remove(bi, threshold);
            }
            catch { PrizeImage = null; }
        }

        /// <summary>照片墙慢速滚动速度（像素/帧）</summary>
        public double WallSlowSpeed
        {
            get { return _wallSlowSpeed; }
            private set { SetProperty(ref _wallSlowSpeed, Math.Max(0.2, Math.Min(20, value))); }
        }

        /// <summary>抽奖时快速滚动速度（像素/帧），抽奖过程中可实时调整</summary>
        public double WallFastSpeed
        {
            get { return _wallFastSpeed; }
            private set { SetProperty(ref _wallFastSpeed, Math.Max(2, Math.Min(80, value))); }
        }

        /// <summary>自动开奖倒计时剩余秒数（0 表示未开始倒计时）</summary>
        public int AutoCountdown
        {
            get { return _autoCountdown; }
            private set { SetProperty(ref _autoCountdown, value); }
        }

        /// <summary>切换照片墙滚动模式（0~8），立即生效并保存为全局默认</summary>
        public void SetScrollMode(int index)
        {
            if (index < 0 || index > 8) return;
            ScrollMode = (PhotoScrollMode)index;
            _app.Settings.PhotoScrollMode = ScrollMode;
            StatusMessage = string.Format("照片墙滚动模式：{0} · 按空格/回车开始抽奖 · ↑↓ 调速",
                ScrollModeName(ScrollMode));
        }

        /// <summary>滚动模式中文名</summary>
        public static string ScrollModeName(PhotoScrollMode mode)
        {
            switch (mode)
            {
                case PhotoScrollMode.Vertical: return "纵向滚动";
                case PhotoScrollMode.Wave: return "中央轮播";
                case PhotoScrollMode.Floating: return "随机漂浮";
                case PhotoScrollMode.Sphere: return "球面环绕(3D)";
                case PhotoScrollMode.Ring: return "环形旋转";
                case PhotoScrollMode.Tunnel: return "隧道推进";
                case PhotoScrollMode.Flip: return "翻转矩阵";
                case PhotoScrollMode.Danmaku: return "弹幕飞入";
                default: return "横向滚动";
            }
        }

        /// <summary>调快当前滚动速度（慢速待机 +0.4，抽奖中 +2），立即生效并写入设置</summary>
        public void SpeedUp()
        {
            AdjustSpeed(1);
        }

        /// <summary>调慢当前滚动速度（慢速待机 -0.4，抽奖中 -2），立即生效并写入设置</summary>
        public void SpeedDown()
        {
            AdjustSpeed(-1);
        }

        /// <summary>
        /// 按当前状态调节正在生效的速度：待机慢速滚动调 WallSlowSpeed，抽奖快速滚动调 WallFastSpeed。
        /// 两套速度独立且实时写回设置，避免慢速状态下 ↑↓ 无效。
        /// </summary>
        private void AdjustSpeed(int direction)
        {
            if (IsDrawing)
            {
                WallFastSpeed = WallFastSpeed + direction * 2;
                _app.Settings.ScrollFastSpeed = WallFastSpeed;
                SyncAnimTimer();
                UpdateRollingStatus();
            }
            else
            {
                WallSlowSpeed = Math.Round(WallSlowSpeed + direction * 0.4, 1);
                _app.Settings.ScrollSlowSpeed = WallSlowSpeed;
                SyncAnimTimer();
                StatusMessage = string.Format("慢速滚动：{0:0.0} px/帧 · ↑↓ 调节慢速 · 空格/回车开始抽奖 · F1~F6 切换奖项",
                    WallSlowSpeed);
            }
        }

        public int BatchCount
        {
            get { return _batchCount; }
            private set { SetProperty(ref _batchCount, value); }
        }

        public DrawMode DrawMode
        {
            get { return _drawMode; }
            private set { SetProperty(ref _drawMode, value); OnPropertyChanged(nameof(IsNumberMode)); OnPropertyChanged(nameof(IsWallMode)); }
        }

        public PhotoScrollMode ScrollMode
        {
            get { return _scrollMode; }
            private set { SetProperty(ref _scrollMode, value); }
        }

        public bool IsNumberMode { get { return DrawMode == DrawMode.NumberRoll; } }
        public bool IsWallMode { get { return DrawMode == DrawMode.PhotoWall; } }
        public int IdDigits { get { return _idDigits; } private set { SetProperty(ref _idDigits, value); } }
        public int LockedCount { get { return _lockedCount; } private set { SetProperty(ref _lockedCount, value); } }
        public bool NumberRolling { get { return _numberRolling; } private set { SetProperty(ref _numberRolling, value); } }
        public string[] DigitDisplay { get; } = new string[10];

        public bool IsDrawing
        {
            get { return _drawing; }
            private set { SetProperty(ref _drawing, value); StartCommand.RaiseCanExecuteChanged(); }
        }

        public bool ShowWinnerOverlay
        {
            get { return _showOverlay; }
            private set { SetProperty(ref _showOverlay, value); }
        }

        public int CountdownSeconds
        {
            get { return _countdown; }
            private set { SetProperty(ref _countdown, value); }
        }

        public bool PhotoWallFast { get; private set; }
        public bool PhotoWallRunning { get; private set; } = true;

        public int RemainingCount { get; private set; }
        public int WonCount { get; private set; }
        public int CandidateCount { get; private set; }
        public int CurrentRound { get; private set; }
        public int TotalCount { get { return _selectedPrize != null ? _selectedPrize.Count : 0; } }

        public string StatusMessage
        {
            get { return _statusMessage; }
            private set { SetProperty(ref _statusMessage, value); }
        }

        private string _updateNoticeText = "";
        /// <summary>后台自动检查到 GitHub 新版本时的轻量提示（纯展示，无按钮、不弹窗、不打断现场）</summary>
        public string UpdateNoticeText
        {
            get { return _updateNoticeText; }
            set
            {
                if (SetProperty(ref _updateNoticeText, value ?? ""))
                    OnPropertyChanged(nameof(HasUpdateNotice));
            }
        }
        public bool HasUpdateNotice { get { return !string.IsNullOrWhiteSpace(_updateNoticeText); } }

        public RelayCommand StartCommand { get; }
        public RelayCommand DismissOverlayCommand { get; }
        public RelayCommand RefreshCommand { get; }

        /// <summary>F1~F6 对应的标准奖项名称；名称不匹配时按启用奖项的 SortOrder 顺序对应</summary>
        private static readonly string[] FunctionKeyPrizes =
            { "特等奖", "一等奖", "二等奖", "三等奖", "四等奖", "五等奖" };

        public DrawViewModel(LotteryAppContext app)
        {
            _app = app;
            for (int i = 0; i < DigitDisplay.Length; i++) DigitDisplay[i] = "0";
            WallSlowSpeed = app.Settings.ScrollSlowSpeed;
            WallFastSpeed = app.Settings.ScrollFastSpeed;

            StartCommand = new RelayCommand(StartOrStop, () => !_drawing);
            DismissOverlayCommand = new RelayCommand(DismissOverlay);
            RefreshCommand = new RelayCommand(Refresh);

            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            _animTimer.Tick += AnimTick;
            _overlayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _overlayTimer.Tick += OverlayTick;
            Refresh();
        }

        /// <summary>F1~F6 切换当前奖项（抽奖进行中或中奖展示期间禁止切换）</summary>
        public void SelectByFunctionKey(int index)
        {
            if (index < 0 || index >= FunctionKeyPrizes.Length) return;
            if (IsDrawing || ShowWinnerOverlay) return;
            Refresh();
            string std = FunctionKeyPrizes[index];
            var target = Prizes.FirstOrDefault(p => p.Name.Trim() == std && p.IsActive)
                      ?? Prizes.FirstOrDefault(p => p.Name.Trim() == std);
            if (target == null)
            {
                var active = Prizes.Where(p => p.IsActive).ToList();
                if (index < active.Count) target = active[index];
            }
            if (target != null) SelectedPrize = target;
        }

        public void Refresh()
        {
            // 速度与滚动方式跟随设置（↑↓ 调速会写回设置，因此这里同步不会覆盖用户调整）
            WallSlowSpeed = _app.Settings.ScrollSlowSpeed;
            WallFastSpeed = _app.Settings.ScrollFastSpeed;
            int? keepId = _selectedPrize != null ? (int?)_selectedPrize.Id : null;
            Prizes.Clear();
            foreach (var p in _app.Db.GetPrizes()) Prizes.Add(p);
            var chosen = (keepId.HasValue ? Prizes.FirstOrDefault(p => p.Id == keepId.Value) : null)
                      ?? Prizes.FirstOrDefault(p => p.IsActive) ?? Prizes.FirstOrDefault();
            SelectedPrize = chosen;
            ApplyPrizeConfig();

            RefreshPrizeStats();
            OnPropertyChanged(nameof(CompanyName));
            OnPropertyChanged(nameof(EventTitle));
        }

        /// <summary>按当前奖项实时重算已抽/剩余/候选/轮次并重建候选池（统计口径统一为 Status=中奖）</summary>
        private void RefreshPrizeStats()
        {
            var prize = _selectedPrize;
            if (prize != null)
            {
                WonCount = _app.Engine.GetWonCount(prize);
                RemainingCount = _app.Engine.GetRemainingCount(prize);
                CurrentRound = _app.Engine.GetNextRound(prize);
                var candidates = _app.Engine.BuildCandidates(prize);
                CandidateCount = candidates.Count;
                WallEmployees.Clear();
                foreach (var e in candidates) WallEmployees.Add(e);
            }
            else
            {
                WonCount = RemainingCount = CandidateCount = CurrentRound = 0;
                WallEmployees.Clear();
            }
            OnPropertyChanged(nameof(WonCount));
            OnPropertyChanged(nameof(RemainingCount));
            OnPropertyChanged(nameof(CandidateCount));
            OnPropertyChanged(nameof(CurrentRound));
            RefreshIdleNames();
        }

        /// <summary>空格/按钮统一入口：空闲时开始，滚动时停止或固定一位</summary>
        public void StartOrStop()
        {
            if (ShowWinnerOverlay) return; // 展示期间忽略空格，避免误操作
            try
            {
                if (!IsDrawing)
                {
                    Begin();
                }
                else
                {
                    if (DrawMode == DrawMode.NumberRoll) AdvanceNumber();
                    else Commit();
                }
            }
            catch (Exception ex)
            {
                _app.Db.AddLog("界面异常", ex.Message);
                IsDrawing = false;
                _animTimer.Stop();
                StatusMessage = "操作异常：" + ex.Message;
                Warn("操作失败：" + ex.Message);
            }
        }

        private void Begin()
        {
            var prize = SelectedPrize;
            if (prize == null) { Warn("请先在「奖项设置」中配置奖项。"); return; }
            int count = DrawMode == DrawMode.NumberRoll ? 1 : BatchCount;
            string error;
            if (!_app.Engine.BeginDraw(prize, count, DrawMode, out error))
            {
                StatusMessage = error;
                // 名额已满属于现场正常状态，仅更新底部提示条，不弹框打断流程
                if (!error.Contains("名额已抽满")) Warn(error);
                return;
            }

            IsDrawing = true;
            PhotoWallRunning = true;
            PhotoWallFast = DrawMode != DrawMode.NumberRoll;
            OnPropertyChanged(nameof(PhotoWallFast));
            OnPropertyChanged(nameof(PhotoWallRunning));

            // 自动开奖倒计时：默认 2 分钟后自动开奖（可在系统设置调整，0 表示必须手动开奖）
            int auto = _app.Settings.AutoDrawSeconds;
            _autoStopAt = auto > 0 ? DateTime.Now.AddSeconds(auto) : DateTime.MaxValue;
            AutoCountdown = auto;

            if (DrawMode == DrawMode.NumberRoll)
            {
                string target = _app.Engine.PrepareNumberTarget(out error);
                if (target == null)
                {
                    _app.Engine.CancelDraw();
                    IsDrawing = false;
                    Warn(error);
                    StatusMessage = error;
                    return;
                }
                _numberTarget = target;
                LockedCount = 0;
                NumberRolling = true;
                for (int i = 0; i < DigitDisplay.Length; i++) DigitDisplay[i] = "0";
                UpdateRollingStatus();
            }
            else
            {
                _snapshot = _app.Engine.BuildCandidates(prize);
                RollingNames.Clear();
                for (int i = 0; i < ListRollSlots; i++)
                    RollingNames.Add(_snapshot.Count > 0 ? SecureRandom.Pick(_snapshot).Name : "...");
                UpdateRollingStatus();
            }
            SyncAnimTimer();
        }

        /// <summary>刷新滚动状态提示（含自动开奖倒计时与当前速度）</summary>
        private void UpdateRollingStatus()
        {
            if (DrawMode == DrawMode.NumberRoll)
            {
                // 已固定右侧 LockedCount 位，下一个待固定位从右往左的索引恰为 LockedCount（0=个位）
                string nextDigit = DigitName(LockedCount);
                StatusMessage = AutoCountdown > 0
                    ? string.Format("编号滚动中… {0} 秒后自动开奖 · 空格/回车固定{1} · 速度 {2:0}",
                        AutoCountdown, nextDigit, WallFastSpeed)
                    : string.Format("编号滚动中… 空格/回车固定{0} · 速度 {1:0}",
                        nextDigit, WallFastSpeed);
            }
            else
            {
                StatusMessage = AutoCountdown > 0
                    ? string.Format("滚动中… {0} 秒后自动开奖 · 空格/回车立即开奖 · ↑↓ 调速（当前 {1:0}）",
                        AutoCountdown, WallFastSpeed)
                    : string.Format("滚动中… 空格/回车立即开奖 · ↑↓ 调速（当前 {0:0}）", WallFastSpeed);
            }
        }

        private void AnimTick(object sender, EventArgs e)
        {
            if (!IsDrawing)
            {
                // 名单滚动待机轮动间隔已由 SyncAnimTimer 按慢速滚动速度映射
                if (DrawMode == DrawMode.ListRoll && WallEmployees.Count > 0) RefreshIdleNames();
                return;
            }
            if (DrawMode == DrawMode.NumberRoll)
            {
                // 从个位（右端）开始逐位固定，未锁定的高位继续滚动
                for (int i = 0; i < IdDigits - LockedCount; i++)
                    DigitDisplay[i] = SecureRandom.NextInt(10).ToString();
                for (int i = IdDigits; i < DigitDisplay.Length; i++) DigitDisplay[i] = "";
                OnPropertyChanged(nameof(DigitDisplay));
                CheckAutoDraw();
                return;
            }
            CheckAutoDraw();
            if (!IsDrawing) return;
            RollingNames.Clear();
            for (int i = 0; i < ListRollSlots; i++)
                RollingNames.Add(_snapshot.Count > 0 ? SecureRandom.Pick(_snapshot).Name : "...");
        }

        /// <summary>检查自动开奖倒计时：到点后自动开奖（编号模式自动锁定剩余位）</summary>
        private void CheckAutoDraw()
        {
            if (_autoStopAt == DateTime.MaxValue) return;
            int remain = (int)Math.Ceiling((_autoStopAt - DateTime.Now).TotalSeconds);
            if (remain < 0) remain = 0;
            if (remain != AutoCountdown)
            {
                AutoCountdown = remain;
                UpdateRollingStatus();
            }
            if (remain > 0) return;

            _autoStopAt = DateTime.MaxValue;
            if (DrawMode == DrawMode.NumberRoll)
            {
                // 自动锁定剩余数字位后开奖
                LockedCount = IdDigits;
                for (int i = 0; i < IdDigits; i++) DigitDisplay[i] = _numberTarget[i].ToString();
                OnPropertyChanged(nameof(DigitDisplay));
            }
            Commit();
        }

        /// <summary>从个位起依次固定一位；全部固定后开奖</summary>
        private void AdvanceNumber()
        {
            if (LockedCount < IdDigits - 1)
            {
                LockedCount++;
                int start = IdDigits - LockedCount;
                for (int i = start; i < IdDigits; i++) DigitDisplay[i] = _numberTarget[i].ToString();
                UpdateRollingStatus();
                return;
            }
            // 最高位固定 → 开奖
            LockedCount = IdDigits;
            for (int i = 0; i < IdDigits; i++) DigitDisplay[i] = _numberTarget[i].ToString();
            Commit();
        }

        private void Commit()
        {
            _animTimer.Stop();
            _autoStopAt = DateTime.MaxValue;
            AutoCountdown = 0;
            IsDrawing = false;
            NumberRolling = false;
            PhotoWallFast = false;
            PhotoWallRunning = false;
            OnPropertyChanged(nameof(PhotoWallFast));
            OnPropertyChanged(nameof(PhotoWallRunning));

            System.Collections.Generic.List<DrawRecord> records;
            string error;
            if (!_app.Engine.CommitDraw(out records, out error))
            {
                Warn(error);
                StatusMessage = error;
                PhotoWallRunning = true;
                OnPropertyChanged(nameof(PhotoWallRunning));
                SyncAnimTimer();
                RefreshIdleNames();
                return;
            }
            LatestWinners.Clear();
            foreach (var r in records) LatestWinners.Add(r);
            ShowWinnerOverlay = true;
            // 所有抽奖模式（照片墙 / 编号滚动 / 名单滚动）统一按系统设置的中奖展示时长倒计时
            CountdownSeconds = _app.Settings.WinnerShowSeconds;
            _overlayTimer.Start();
            StatusMessage = "恭喜 " + string.Join("、", records.Select(r => r.EmployeeNo + " " + r.EmployeeName)) +
                            " 获得「" + (SelectedPrize != null ? SelectedPrize.Name : "") + "」";
            Refresh();
        }

        private void OverlayTick(object sender, EventArgs e)
        {
            CountdownSeconds--;
            if (CountdownSeconds <= 0) DismissOverlay();
        }

        private void DismissOverlay()
        {
            _overlayTimer.Stop();
            ShowWinnerOverlay = false;
            LockedCount = 0;
            for (int i = 0; i < DigitDisplay.Length; i++) DigitDisplay[i] = "0";
            PhotoWallRunning = true;
            OnPropertyChanged(nameof(PhotoWallRunning));
            StatusMessage = string.Format("已恢复慢速滚动（{0:0.0} px/帧） · 按空格/回车开始下一轮 · ↑↓ 调节慢速",
                WallSlowSpeed);
            Refresh();
        }
    }
}
