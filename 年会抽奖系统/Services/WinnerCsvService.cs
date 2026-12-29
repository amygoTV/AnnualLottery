using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AnnualLottery.Data;
using AnnualLottery.Models;

namespace AnnualLottery.Services
{
    /// <summary>
    /// 中奖结果实时 CSV 输出：每次中奖记录变化后立即把当前有效中奖名单同步写入
    /// 「中奖结果/中奖结果.csv」。UTF-8 BOM 便于 Excel 直接打开中文；
    /// 先写临时文件再覆盖目标，避免现场读取时拿到半截内容。
    /// </summary>
    public sealed class WinnerCsvService
    {
        private readonly LotteryDb _db;
        private readonly object _sync = new object();

        public string DirectoryPath { get; }
        public string FilePath { get; }

        public WinnerCsvService(LotteryDb db, string directory)
        {
            _db = db;
            DirectoryPath = directory;
            FilePath = Path.Combine(directory, "中奖结果.csv");
            EnsureDirectory();
        }

        /// <summary>确保中奖结果目录存在（绿色版首启、安装包安装后再次兜底）</summary>
        public void EnsureDirectory()
        {
            Directory.CreateDirectory(DirectoryPath);
        }

        /// <summary>从数据库实时重建 CSV；返回写入的有效中奖人数，失败返回 -1</summary>
        public int Sync()
        {
            lock (_sync)
            {
                try
                {
                    EnsureDirectory();
                    var rows = _db.GetDrawRecords()
                        .Where(r => r.Status == DrawStatus.Won)
                        .OrderBy(r => r.Id)
                        .ToList();

                    var sb = new StringBuilder();
                    sb.AppendLine("序号,奖项,轮次,工号,姓名,部门,中奖时间,抽奖方式,备注");
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var r = rows[i];
                        sb.AppendLine(string.Join(",", new[]
                        {
                            (i + 1).ToString(),
                            Quote(r.PrizeName),
                            r.Round.ToString(),
                            Quote(r.EmployeeNo),
                            Quote(r.EmployeeName),
                            Quote(r.Department),
                            Quote(r.DrawTime),
                            Quote(r.Mode),
                            Quote(r.Note)
                        }));
                    }

                    string tmp = Path.Combine(DirectoryPath, "_中奖结果.csv.tmp");
                    File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(true));
                    File.Copy(tmp, FilePath, true);
                    try { File.Delete(tmp); } catch { }
                    return rows.Count;
                }
                catch (Exception ex)
                {
                    // CSV 写入失败（例如文件正被 Excel 打开）不得中断现场开奖
                    try { _db.AddLog("中奖结果CSV写入失败", ex.Message); } catch { }
                    return -1;
                }
            }
        }

        private static string Quote(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            return value;
        }
    }
}
