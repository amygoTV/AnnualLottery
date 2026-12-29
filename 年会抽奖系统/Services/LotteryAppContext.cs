using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnnualLottery.Data;
using AnnualLottery.Models;

namespace AnnualLottery.Services
{
    /// <summary>应用级服务容器（本地单例，不联网）</summary>
    public sealed class LotteryAppContext
    {
        public string ProgramDirectory { get; }
        public string DataDirectory { get; }
        /// <summary>人员信息文件夹：员工名单(CSV/Excel)与员工照片放这里，启动自动加载</summary>
        public string PeopleDirectory { get; }
        /// <summary>背景音乐文件夹：音频文件放这里，启动自动加载，可选启用</summary>
        public string MusicDirectory { get; }
        /// <summary>主题背景文件夹：图片放这里，启动自动作为大屏背景（也可在设置中指定任意路径）</summary>
        public string ThemeDirectory { get; }
        /// <summary>中奖结果文件夹：中奖结果.csv 实时写入，首次启动自动创建</summary>
        public string ResultDirectory { get; }
        /// <summary>当前生效的自定义主题背景图（null 表示使用内置 2027 羊年主题）</summary>
        public ImageSource ThemeBackgroundImage { get; private set; }
        public string AutoLoadSummary { get; private set; } = "";

        public LotteryDb Db { get; }
        public AppSettingsService Settings { get; }
        public WinnerCsvService WinnerCsv { get; }
        public LotteryEngine Engine { get; }
        public BackgroundMusicService Music { get; }

        public LotteryAppContext()
        {
            ProgramDirectory = AppDomain.CurrentDomain.BaseDirectory;
            PeopleDirectory = Path.Combine(ProgramDirectory, "人员信息");
            MusicDirectory = Path.Combine(ProgramDirectory, "背景音乐");
            ThemeDirectory = Path.Combine(ProgramDirectory, "主题背景");
            ResultDirectory = Path.Combine(ProgramDirectory, "中奖结果");
            DataDirectory = Path.Combine(ProgramDirectory, "Data");
            Directory.CreateDirectory(PeopleDirectory);
            Directory.CreateDirectory(MusicDirectory);
            Directory.CreateDirectory(ThemeDirectory);
            Directory.CreateDirectory(ResultDirectory);
            Directory.CreateDirectory(DataDirectory);

            Db = new LotteryDb(Path.Combine(DataDirectory, "lottery.db"));
            Settings = new AppSettingsService(Db);
            WinnerCsv = new WinnerCsvService(Db, ResultDirectory);
            Engine = new LotteryEngine(Db, Settings, WinnerCsv);
            Music = new BackgroundMusicService(this);
            RefreshThemeBackground();
            WinnerCsv.Sync(); // 启动时把已有中奖记录同步到 CSV，保证与数据库一致

            AutoLoadAssets();
        }

        /// <summary>
        /// 加载自定义主题背景：优先使用设置中指定的图片；未指定时自动取「主题背景」文件夹首张图。
        /// 采用 OnLoad 解码并 Freeze，保证不锁定文件、可跨线程安全绘制。
        /// </summary>
        public void RefreshThemeBackground()
        {
            string path = (Settings.ThemeBackgroundPath ?? "").Trim();
            if (path == "builtin") { ThemeBackgroundImage = null; return; }
            if (string.IsNullOrWhiteSpace(path) && Directory.Exists(ThemeDirectory))
            {
                var first = Directory.GetFiles(ThemeDirectory, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(ImportExportService.IsImage).OrderBy(f => f).FirstOrDefault();
                if (!string.IsNullOrEmpty(first)) path = first;
            }
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
                path = Path.Combine(ProgramDirectory, path ?? "");
            if (!File.Exists(path)) { ThemeBackgroundImage = null; return; }
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(path, UriKind.Absolute);
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.EndInit();
                bi.Freeze();
                ThemeBackgroundImage = bi;
            }
            catch { ThemeBackgroundImage = null; }
        }

        /// <summary>启动时自动加载「人员信息」文件夹中的名单与照片</summary>
        private void AutoLoadAssets()
        {
            int imported = 0, photos = 0, created = 0;
            try
            {
                if (Db.GetEmployees().Count == 0)
                {
                    var rosters = Directory.GetFiles(PeopleDirectory, "*.*", SearchOption.TopDirectoryOnly)
                        .Where(f => new[] { ".csv", ".xlsx", ".xlsm" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                        .OrderBy(f => f).ToList();
                    foreach (var file in rosters)
                    {
                        string err;
                        imported = ImportExportService.ImportEmployees(file, Db, out err);
                        if (imported > 0) break;
                    }
                }

                photos = ImportExportService.MatchPhotos(Db, PeopleDirectory);

                if (Db.GetEmployees().Count == 0)
                {
                    var imageFiles = Directory.GetFiles(PeopleDirectory, "*.*", SearchOption.AllDirectories)
                        .Where(ImportExportService.IsImage)
                        .OrderBy(f => f).ToList();
                    if (imageFiles.Count > 0)
                    {
                        var list = new List<Employee>();
                        int no = 900001;
                        foreach (var f in imageFiles)
                        {
                            string stem = Path.GetFileNameWithoutExtension(f).Trim();
                            string empNo = "", name = stem;
                            int sep = stem.IndexOfAny(new[] { '_', '-', ' ' });
                            if (sep > 0) { empNo = stem.Substring(0, sep).Trim(); name = stem.Substring(sep + 1).Trim(); }
                            if (string.IsNullOrWhiteSpace(empNo)) empNo = (no++).ToString();
                            if (string.IsNullOrWhiteSpace(name)) name = "员工" + empNo;
                            list.Add(new Employee { EmployeeNo = empNo, Name = name, Department = "", IsActive = true, PhotoPath = f });
                        }
                        var existing = new HashSet<string>(Db.GetEmployees().Select(e => e.EmployeeNo), StringComparer.OrdinalIgnoreCase);
                        var fresh = list.Where(e => existing.Add(e.EmployeeNo)).ToList();
                        if (fresh.Count > 0) Db.BulkInsertEmployees(fresh);
                        created = fresh.Count;
                        photos = ImportExportService.MatchPhotos(Db, PeopleDirectory);
                    }
                }

                AutoLoadSummary = string.Format("启动自动加载：名单导入 {0} 人，照片生成 {1} 人，照片匹配 {2} 人，背景音乐 {3} 首",
                    imported, created, photos, Music.Playlist.Count);
                Db.AddLog("启动自动加载", AutoLoadSummary);
            }
            catch (Exception ex)
            {
                AutoLoadSummary = "自动加载人员信息时出错：" + ex.Message;
                Db.AddLog("自动加载异常", ex.Message);
            }
        }
    }
}
