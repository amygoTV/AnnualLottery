using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AnnualLottery.Data;
using AnnualLottery.Models;

namespace AnnualLottery.Services
{
    /// <summary>
    /// 抽奖核心引擎：加密安全随机、候选池快照、即时落盘、防重复点击、弃奖/重抽与操作日志
    /// </summary>
    public class LotteryEngine
    {
        private readonly LotteryDb _db;
        private readonly AppSettingsService _settings;
        private readonly WinnerCsvService _csv;
        private readonly object _sync = new object();

        private bool _isDrawing;
        private List<Employee> _poolSnapshot;
        private Prize _drawPrize;
        private int _drawCount;
        private DrawMode _drawMode;
        private string _pendingNumber;
        private int _pendingEmployeeId;

        public bool IsDrawing { get { lock (_sync) return _isDrawing; } }

        public LotteryEngine(LotteryDb db, AppSettingsService settings, WinnerCsvService csv = null)
        {
            _db = db;
            _settings = settings;
            _csv = csv;
        }

        public static string GetPhotoFolder(LotteryDb db, Prize prize)
        {
            string baseDir = Path.GetDirectoryName(db.DatabasePath);
            string folder = string.IsNullOrWhiteSpace(prize.PhotoFolder)
                ? Path.Combine("中奖照片", SafeName(prize.Name))
                : prize.PhotoFolder;
            return Path.IsPathRooted(folder) ? folder : Path.Combine(baseDir, folder);
        }

        private static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }

        private static string MovePhoto(Employee e, Prize prize, LotteryDb db)
        {
            if (e == null || string.IsNullOrWhiteSpace(e.PhotoPath) || !File.Exists(e.PhotoPath))
                return "";
            try
            {
                string dir = GetPhotoFolder(db, prize);
                Directory.CreateDirectory(dir);
                string ext = Path.GetExtension(e.PhotoPath);
                string baseName = SafeName(e.EmployeeNo + "_" + e.Name);
                string target = Path.Combine(dir, baseName + ext);
                int n = 2;
                while (File.Exists(target)) target = Path.Combine(dir, baseName + "_" + n++ + ext);
                File.Move(e.PhotoPath, target);
                return target;
            }
            catch (Exception ex)
            {
                _ = ex;
                return "";
            }
        }

        /// <summary>构造候选池（只含启用员工；默认排除所有已中奖员工）</summary>
        public List<Employee> BuildCandidates(Prize prize, IEnumerable<int> extraExcludeIds = null)
        {
            var records = _db.GetDrawRecords();
            var wonIds = new HashSet<int>();
            var wonNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in records)
            {
                if (r.Status != DrawStatus.Won) continue;
                wonIds.Add(r.EmployeeId);
                if (!string.IsNullOrWhiteSpace(r.EmployeeNo))
                {
                    wonNos.Add(r.EmployeeNo.Trim());
                    wonNos.Add(LotteryDb.NormalizeEmployeeNo(r.EmployeeNo));
                }
            }
            bool allowRepeat = _settings.AllowRepeatWin || (prize != null && prize.AllowRepeatWin);
            var exclude = extraExcludeIds == null ? new HashSet<int>() : new HashSet<int>(extraExcludeIds);

            return _db.GetEmployees().Where(e =>
                e.IsActive &&
                !string.IsNullOrWhiteSpace(e.Name) &&
                !string.IsNullOrWhiteSpace(e.EmployeeNo) &&
                !exclude.Contains(e.Id) &&
                (allowRepeat || (!wonIds.Contains(e.Id) && !wonNos.Contains(LotteryDb.NormalizeEmployeeNo(e.EmployeeNo))))
            ).ToList();
        }

        public int GetWonCount(Prize prize)
        {
            return _db.GetDrawRecords().Count(r => r.PrizeId == prize.Id && r.Status == DrawStatus.Won);
        }

        public int GetRemainingCount(Prize prize)
        {
            return Math.Max(0, prize.Count - GetWonCount(prize));
        }

        public int GetNextRound(Prize prize)
        {
            var rounds = _db.GetDrawRecords().Where(r => r.PrizeId == prize.Id).Select(r => r.Round).ToList();
            return rounds.Count == 0 ? 1 : rounds.Max() + 1;
        }

        /// <summary>
        /// 开始抽奖：冻结候选池并设置防重入标志，界面期间禁止修改候选池
        /// </summary>
        public bool BeginDraw(Prize prize, int count, DrawMode mode, out string error)
        {
            lock (_sync)
            {
                error = "";
                if (_isDrawing) { error = "抽奖正在进行中，请勿重复点击。"; return false; }
                if (prize == null) { error = "请先选择有效奖项。"; return false; }
                if (!prize.IsActive) { error = "当前奖项已禁用，请在奖项设置中启用。"; return false; }
                if (count <= 0) { error = "抽取人数必须大于 0。"; return false; }
                int remaining = GetRemainingCount(prize);
                if (remaining <= 0) { error = "「" + prize.Name + "」名额已抽满，请切换奖项或重置。"; return false; }
                int actual = Math.Min(count, remaining);

                if (mode != DrawMode.NumberRoll || _settings.NumberPoolSource == NumberPoolSource.FromEmployees)
                {
                    var pool = BuildCandidates(prize);
                    if (mode == DrawMode.NumberRoll && _settings.NumberPoolSource == NumberPoolSource.FromEmployees)
                    {
                        // 编号滚动只能显示纯数字，候选工号必须与生效位数严格一致，避免截断后与真实工号不符
                        int digits = EffectiveDigits(prize);
                        pool = pool.Where(e => IsNumericEmployeeNo(e.EmployeeNo, digits)).ToList();
                        if (pool.Count == 0)
                        {
                            error = string.Format("「仅从员工名单抽取」需要 {0} 位数字工号，当前没有符合条件的员工；请调整工号位数，或改用「按位数自动生成」。", digits);
                            return false;
                        }
                    }
                    if (pool.Count < actual)
                    {
                        error = string.Format("符合条件且未中奖的员工仅剩 {0} 人，不足本次抽取 {1} 人。", pool.Count, actual);
                        return false;
                    }
                    _poolSnapshot = pool;
                }
                else
                {
                    _poolSnapshot = new List<Employee>();
                }

                _drawPrize = prize;
                _drawCount = actual;
                _drawMode = mode;
                _pendingNumber = null;
                _pendingEmployeeId = 0;
                _isDrawing = true;
                _db.AddLog("开始抽奖", string.Format("奖项={0}，计划抽取={1}人，模式={2}，轮次={3}",
                    prize.Name, actual, mode, GetNextRound(prize)));
                return true;
            }
        }

        /// <summary>编号模式实际生效的工号位数：默认跟随系统设置，仅当奖项显式取消跟随时使用奖项自定义值</summary>
        private int EffectiveDigits(Prize prize)
        {
            if (prize != null && !prize.IdDigitsFollowGlobal && prize.IdDigits > 0)
                return Math.Max(1, Math.Min(10, prize.IdDigits));
            return Math.Max(1, Math.Min(10, _settings.IdDigits));
        }

        /// <summary>判断工号是否为指定位数的纯数字（编号滚动的显示前提）</summary>
        private static bool IsNumericEmployeeNo(string text, int digits)
        {
            string s = LotteryDb.NormalizeEmployeeNo(text);
            if (s.Length != digits) return false;
            for (int i = 0; i < s.Length; i++)
                if (s[i] < '0' || s[i] > '9') return false;
            return true;
        }

        /// <summary>
        /// 编号模式首次 Enter：确定唯一目标编号并锁定对应员工，供逐位固定动画与落盘共用
        /// </summary>
        public string PrepareNumberTarget(out string error)
        {
            lock (_sync)
            {
                error = "";
                if (!_isDrawing || _drawMode != DrawMode.NumberRoll)
                { error = "请先开始编号抽奖。"; return null; }
                if (_pendingNumber != null) return _pendingNumber;

                if (_settings.NumberPoolSource == NumberPoolSource.FromEmployees)
                {
                    var pool = _poolSnapshot ?? new List<Employee>();
                    if (pool.Count == 0) { error = "没有符合位数的数字工号。"; return null; }
                    var chosen = SecureRandom.Pick(pool);
                    _pendingNumber = LotteryDb.NormalizeEmployeeNo(chosen.EmployeeNo);
                    _pendingEmployeeId = chosen.Id;
                    return _pendingNumber;
                }

                var wonNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in _db.GetDrawRecords()
                    .Where(r => r.Status == DrawStatus.Won && !string.IsNullOrWhiteSpace(r.EmployeeNo)))
                {
                    wonNos.Add(r.EmployeeNo.Trim());
                    wonNos.Add(LotteryDb.NormalizeEmployeeNo(r.EmployeeNo));
                }
                int d = EffectiveDigits(_drawPrize);
                for (int attempt = 0; attempt < 50000; attempt++)
                {
                    string num = SecureRandom.NextDigits(d);
                    if (!wonNos.Contains(num)) { _pendingNumber = num; _pendingEmployeeId = 0; return num; }
                }
                error = "无法生成未中奖编号，请检查工号位数设置。";
                return null;
            }
        }

        /// <summary>
        /// 停止动画并开奖：从冻结快照中用加密安全随机数抽取，结果立即逐条落盘
        /// </summary>
        public bool CommitDraw(out List<DrawRecord> records, out string error)
        {
            lock (_sync)
            {
                records = new List<DrawRecord>();
                error = "";
                if (!_isDrawing) { error = "当前没有进行中的抽奖。"; return false; }
                try
                {
                    int round = GetNextRound(_drawPrize);
                    string modeText = _drawMode == DrawMode.PhotoWall ? "照片墙"
                                    : (_drawMode == DrawMode.NumberRoll ? "编号滚动" : "名单滚动");

                    if (_drawMode == DrawMode.NumberRoll)
                    {
                        string target;
                        Employee emp = null;
                        var wonNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var r in _db.GetDrawRecords()
                            .Where(r => r.Status == DrawStatus.Won && !string.IsNullOrWhiteSpace(r.EmployeeNo)))
                        {
                            wonNos.Add(r.EmployeeNo.Trim());
                            wonNos.Add(LotteryDb.NormalizeEmployeeNo(r.EmployeeNo));
                        }

                        if (_settings.NumberPoolSource == NumberPoolSource.FromEmployees)
                        {
                            // 必须落盘大屏锁定的目标员工，禁止二次随机，否则编号与中奖记录必然不符
                            var pool = _poolSnapshot ?? new List<Employee>();
                            emp = _pendingEmployeeId > 0
                                ? pool.FirstOrDefault(e => e.Id == _pendingEmployeeId)
                                : null;
                            if (emp == null && !string.IsNullOrEmpty(_pendingNumber))
                                emp = pool.FirstOrDefault(e => string.Equals(LotteryDb.NormalizeEmployeeNo(e.EmployeeNo), _pendingNumber, StringComparison.OrdinalIgnoreCase));
                            if (emp == null)
                            {
                                error = "目标编号与候选员工不一致，已取消本次结果，请重新抽奖。";
                                _isDrawing = false;
                                _poolSnapshot = null;
                                _pendingNumber = null;
                                _pendingEmployeeId = 0;
                                return false;
                            }
                            target = LotteryDb.NormalizeEmployeeNo(emp.EmployeeNo);
                            if (wonNos.Contains(target))
                            {
                                error = "中奖编号重复，已取消本次结果，请重新抽奖。";
                                _isDrawing = false;
                                _poolSnapshot = null;
                                _pendingNumber = null;
                                _pendingEmployeeId = 0;
                                return false;
                            }
                        }
                        else
                        {
                            // 按位数随机生成幸运编号；若恰好对应名单中的员工则附带姓名/部门
                            target = _pendingNumber ?? SecureRandom.NextDigits(EffectiveDigits(_drawPrize));
                            if (wonNos.Contains(target))
                            {
                                error = "中奖编号重复，已取消本次结果，请重新抽奖。";
                                _isDrawing = false;
                                _poolSnapshot = null;
                                _pendingNumber = null;
                                _pendingEmployeeId = 0;
                                return false;
                            }
                            emp = _db.GetEmployees().FirstOrDefault(e =>
                                e.IsActive && string.Equals(LotteryDb.NormalizeEmployeeNo(e.EmployeeNo), target, StringComparison.OrdinalIgnoreCase));
                            if (emp != null && wonNos.Contains(LotteryDb.NormalizeEmployeeNo(emp.EmployeeNo))) emp = null;
                        }
                        var rec = new DrawRecord
                        {
                            PrizeId = _drawPrize.Id, PrizeName = _drawPrize.Name,
                            EmployeeId = emp != null ? emp.Id : 0,
                            EmployeeNo = target,
                            EmployeeName = emp != null ? emp.Name : "幸运编号",
                            Department = emp != null ? emp.Department : "",
                            DrawTime = LotteryDb.NowText(), Round = round,
                            Status = DrawStatus.Won, Mode = modeText,
                            PhotoPath = emp != null ? MovePhoto(emp, _drawPrize, _db) : ""
                        };
                        rec.Id = _db.AddDrawRecord(rec);
                        records.Add(rec);
                    }
                    else
                    {
                        var picked = SecureRandom.PickDistinct(_poolSnapshot, _drawCount);
                        foreach (var emp in picked)
                        {
                            var rec = new DrawRecord
                            {
                                PrizeId = _drawPrize.Id, PrizeName = _drawPrize.Name,
                                EmployeeId = emp.Id,
                                EmployeeNo = emp.EmployeeNo,
                                EmployeeName = emp.Name,
                                Department = emp.Department,
                                DrawTime = LotteryDb.NowText(), Round = round,
                                Status = DrawStatus.Won, Mode = modeText,
                                PhotoPath = _drawMode == DrawMode.PhotoWall ? MovePhoto(emp, _drawPrize, _db) : ""
                            };
                            rec.Id = _db.AddDrawRecord(rec);
                            records.Add(rec);
                        }
                    }

                    _db.AddLog("开奖结果", string.Format("奖项={0}，轮次={1}，中奖={2}",
                        _drawPrize.Name, round,
                        string.Join("、", records.Select(r => r.EmployeeNo + " " + r.EmployeeName))));
                    _csv?.Sync(); // 开奖即时落盘后同步刷新中奖结果 CSV
                    _isDrawing = false;
                    _poolSnapshot = null;
                    _pendingNumber = null;
                    _pendingEmployeeId = 0;
                    return true;
                }
                catch (Exception ex)
                {
                    _isDrawing = false;
                    _poolSnapshot = null;
                    _pendingNumber = null;
                    _pendingEmployeeId = 0;
                    error = "开奖失败：" + ex.Message;
                    _db.AddLog("开奖异常", error);
                    return false;
                }
            }
        }

        public void CancelDraw()
        {
            lock (_sync)
            {
                if (!_isDrawing) return;
                _isDrawing = false;
                _poolSnapshot = null;
                _pendingNumber = null;
                _pendingEmployeeId = 0;
                _db.AddLog("取消抽奖", "用户取消本次滚动，未产生中奖记录");
            }
        }

        /// <summary>弃奖：记录状态改为弃奖，该员工恢复候选资格并写入日志</summary>
        public bool Forfeit(int recordId, out string error)
        {
            error = "";
            var rec = _db.GetDrawRecords().FirstOrDefault(r => r.Id == recordId);
            if (rec == null) { error = "记录不存在。"; return false; }
            if (rec.Status != DrawStatus.Won) { error = "仅「中奖」状态可执行弃奖。"; return false; }
            _db.UpdateRecordStatus(recordId, DrawStatus.Forfeited, "现场弃奖");
            _db.AddLog("弃奖", string.Format("奖项={0}，工号={1}，姓名={2}", rec.PrizeName, rec.EmployeeNo, rec.EmployeeName));
            _csv?.Sync();
            return true;
        }

        /// <summary>重抽：将原记录标记为已重抽，并立即加密随机抽取 replacement 落盘</summary>
        public bool Redraw(int recordId, out List<DrawRecord> newRecords, out string error)
        {
            newRecords = new List<DrawRecord>();
            error = "";
            lock (_sync)
            {
                if (_isDrawing) { error = "抽奖进行中，请稍后重试。"; return false; }
                var old = _db.GetDrawRecords().FirstOrDefault(r => r.Id == recordId);
                if (old == null) { error = "记录不存在。"; return false; }
                if (old.Status != DrawStatus.Won && old.Status != DrawStatus.Forfeited)
                { error = "该记录已重抽，不能重复操作。"; return false; }
                var prize = _db.GetPrizes().FirstOrDefault(p => p.Id == old.PrizeId);
                if (prize == null) { error = "对应奖项不存在。"; return false; }

                var pool = BuildCandidates(prize, new[] { old.EmployeeId });
                if (pool.Count == 0) { error = "没有可用的替补人员。"; return false; }
                var emp = SecureRandom.Pick(pool);

                _db.UpdateRecordStatus(recordId, DrawStatus.Redrawn, "重抽替换：" + emp.EmployeeNo + " " + emp.Name);
                var rec = new DrawRecord
                {
                    PrizeId = prize.Id, PrizeName = prize.Name,
                    EmployeeId = emp.Id, EmployeeNo = emp.EmployeeNo,
                    EmployeeName = emp.Name, Department = emp.Department,
                    DrawTime = LotteryDb.NowText(), Round = old.Round,
                    Status = DrawStatus.Won, Mode = "重抽",
                    PhotoPath = MovePhoto(emp, prize, _db),
                    Note = "替换原记录 #" + recordId
                };
                rec.Id = _db.AddDrawRecord(rec);
                newRecords.Add(rec);
                _db.AddLog("重抽", string.Format("原记录#{0}({1}) 替换为 {2} {3}，奖项={4}",
                    recordId, old.EmployeeName, emp.EmployeeNo, emp.Name, prize.Name));
                _csv?.Sync();
                return true;
            }
        }

        public int ResetPrize(int prizeId, string prizeName)
        {
            int n = _db.ResetPrizeRecords(prizeId);
            _db.AddLog("重置奖项", string.Format("奖项={0}，删除记录 {1} 条", prizeName, n));
            _csv?.Sync();
            return n;
        }

        public int ResetAll()
        {
            int n = _db.ResetAllRecords();
            _db.AddLog("重置全部", string.Format("清空全部中奖记录 {0} 条", n));
            _csv?.Sync();
            return n;
        }
    }
}
