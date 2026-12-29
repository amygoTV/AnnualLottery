using System;
using System.Collections.Generic;
using System.Globalization;
using AnnualLottery.Data;
using AnnualLottery.Models;

namespace AnnualLottery.Services
{
    /// <summary>系统设置读写（存储于 SQLite AppSettings 表）</summary>
    public class AppSettingsService
    {
        private readonly LotteryDb _db;
        private Dictionary<string, string> _cache;

        public AppSettingsService(LotteryDb db)
        {
            _db = db;
            Reload();
        }

        public void Reload() { _cache = _db.GetSettings(); }

        private string Get(string key, string def = "")
        {
            string v;
            return _cache.TryGetValue(key, out v) ? v : def;
        }

        private void Set(string key, string value)
        {
            _cache[key] = value ?? "";
            _db.SetSetting(key, value ?? "");
        }

        public string CompanyName { get { return Get("CompanyName", "某某科技有限公司"); } set { Set("CompanyName", value); } }
        public string EventTitle { get { return Get("EventTitle", "2027 羊年盛典 · 幸运抽奖"); } set { Set("EventTitle", value); } }
        public bool AllowRepeatWin { get { return Get("AllowRepeatWin", "false") == "true"; } set { Set("AllowRepeatWin", value ? "true" : "false"); } }
        public int AnimationDurationMs
        {
            get { int v; return int.TryParse(Get("AnimationDurationMs", "2600"), out v) ? Math.Max(300, Math.Min(10000, v)) : 2600; }
            set { Set("AnimationDurationMs", Math.Max(300, Math.Min(10000, value)).ToString()); }
        }
        public int WinnerShowSeconds
        {
            get { int v; return int.TryParse(Get("WinnerShowSeconds", "30"), out v) ? Math.Max(1, Math.Min(300, v)) : 30; }
            set { Set("WinnerShowSeconds", Math.Max(1, Math.Min(300, value)).ToString()); }
        }
        /// <summary>照片墙慢速滚动速度（像素/帧）</summary>
        public double ScrollSlowSpeed
        {
            get { double v; return double.TryParse(Get("ScrollSlowSpeed", "2.0"), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? Math.Max(0.2, Math.Min(20, v)) : 2.0; }
            set { Set("ScrollSlowSpeed", Math.Max(0.2, Math.Min(20, value)).ToString("0.0", CultureInfo.InvariantCulture)); }
        }
        /// <summary>抽奖时快速滚动速度（像素/帧）</summary>
        public double ScrollFastSpeed
        {
            get { double v; return double.TryParse(Get("ScrollFastSpeed", "16"), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? Math.Max(2, Math.Min(80, v)) : 16; }
            set { Set("ScrollFastSpeed", Math.Max(2, Math.Min(80, value)).ToString("0.0", CultureInfo.InvariantCulture)); }
        }
        /// <summary>开始抽奖后自动开奖的倒计时（秒，0 表示不自动开奖）</summary>
        public int AutoDrawSeconds
        {
            get { int v; return int.TryParse(Get("AutoDrawSeconds", "120"), out v) ? Math.Max(0, Math.Min(3600, v)) : 120; }
            set { Set("AutoDrawSeconds", Math.Max(0, Math.Min(3600, value)).ToString()); }
        }
        public DrawMode DrawMode
        {
            get { return Enum.TryParse(Get("DrawMode", "PhotoWall"), out DrawMode m) ? m : DrawMode.PhotoWall; }
            set { Set("DrawMode", value.ToString()); }
        }
        public PhotoScrollMode PhotoScrollMode
        {
            get { return Enum.TryParse(Get("PhotoScrollMode", "Horizontal"), out PhotoScrollMode m) ? m : PhotoScrollMode.Horizontal; }
            set { Set("PhotoScrollMode", value.ToString()); }
        }
        public int IdDigits
        {
            get { int v; return int.TryParse(Get("IdDigits", "4"), out v) ? Math.Max(1, Math.Min(10, v)) : 4; }
            set { Set("IdDigits", Math.Max(1, Math.Min(10, value)).ToString()); }
        }
        public NumberPoolSource NumberPoolSource
        {
            get { return Enum.TryParse(Get("NumberPoolSource", "Generated"), out NumberPoolSource m) ? m : NumberPoolSource.Generated; }
            set { Set("NumberPoolSource", value.ToString()); }
        }
        public bool AnimationEnabled { get { return Get("AnimationEnabled", "true") == "true"; } set { Set("AnimationEnabled", value ? "true" : "false"); } }
        public int ParticleCount
        {
            get { int v; return int.TryParse(Get("ParticleCount", "55"), out v) ? Math.Max(0, Math.Min(150, v)) : 55; }
            set { Set("ParticleCount", Math.Max(0, Math.Min(150, value)).ToString()); }
        }
        public bool MusicEnabled { get { return Get("MusicEnabled", "false") == "true"; } set { Set("MusicEnabled", value ? "true" : "false"); } }
        public double MusicVolume
        {
            get { double v; return double.TryParse(Get("MusicVolume", "0.5"), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? Math.Max(0, Math.Min(1, v)) : 0.5; }
            set { Set("MusicVolume", Math.Max(0, Math.Min(1, value)).ToString("0.00", CultureInfo.InvariantCulture)); }
        }
        public string ImportFormatHint
        {
            get { return Get("ImportFormatHint", "将员工名单与照片放入程序目录「人员信息」文件夹，启动时自动加载"); }
            set { Set("ImportFormatHint", value); }
        }
        /// <summary>自定义主题背景图片路径（留空使用内置 2027 羊年主题，或自动加载「主题背景」目录首张图）</summary>
        public string ThemeBackgroundPath { get { return Get("ThemeBackgroundPath", ""); } set { Set("ThemeBackgroundPath", value); } }
        /// <summary>自定义背景上的深红遮罩强度（0~0.85，保证金色文字清晰可读）</summary>
        public double ThemeOverlayOpacity
        {
            get
            {
                double v;
                return double.TryParse(Get("ThemeOverlayOpacity", "0.28"), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                    ? Math.Max(0, Math.Min(0.85, v)) : 0.28;
            }
            set { Set("ThemeOverlayOpacity", Math.Max(0, Math.Min(0.85, value)).ToString("0.00", CultureInfo.InvariantCulture)); }
        }
        /// <summary>启动时自动静默检查 GitHub Release 新版本（默认开启，仅状态条提示不弹窗）</summary>
        public bool AutoCheckUpdate { get { return Get("AutoCheckUpdate", "true") == "true"; } set { Set("AutoCheckUpdate", value ? "true" : "false"); } }
        /// <summary>上次自动检查更新的 UTC 时间（用于限频：每天最多一次）</summary>
        public string LastUpdateCheckUtc { get { return Get("LastUpdateCheckUtc", ""); } set { Set("LastUpdateCheckUtc", value ?? ""); } }

        /// <summary>批量保存并写日志</summary>
        public void SaveAll(string company, string title, bool allowRepeat, int animMs, int showSec,
                            DrawMode drawMode, PhotoScrollMode scrollMode, int idDigits,
                            NumberPoolSource poolSource, bool animEnabled, int particleCount, string formatHint,
                            bool musicEnabled, double musicVolume,
                            double slowSpeed, double fastSpeed, int autoDrawSeconds,
                            string themeBackgroundPath, double themeOverlayOpacity, bool autoCheckUpdate)
        {
            CompanyName = company;
            EventTitle = title;
            AllowRepeatWin = allowRepeat;
            AnimationDurationMs = animMs;
            WinnerShowSeconds = showSec;
            DrawMode = drawMode;
            PhotoScrollMode = scrollMode;
            IdDigits = idDigits;
            NumberPoolSource = poolSource;
            AnimationEnabled = animEnabled;
            ParticleCount = particleCount;
            ImportFormatHint = formatHint;
            MusicEnabled = musicEnabled;
            MusicVolume = musicVolume;
            ScrollSlowSpeed = slowSpeed;
            ScrollFastSpeed = fastSpeed;
            AutoDrawSeconds = autoDrawSeconds;
            ThemeBackgroundPath = themeBackgroundPath;
            ThemeOverlayOpacity = themeOverlayOpacity;
            AutoCheckUpdate = autoCheckUpdate;
        }
    }
}
