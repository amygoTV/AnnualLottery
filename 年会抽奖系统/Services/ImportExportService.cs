using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AnnualLottery.Data;
using AnnualLottery.Models;
using ClosedXML.Excel;
using CsvHelper;
using CsvHelper.Configuration;

namespace AnnualLottery.Services
{
    public class ExportRow
    {
        public int 序号 { get; set; }
        public string 奖项 { get; set; }
        public string 工号 { get; set; }
        public string 姓名 { get; set; }
        public string 部门 { get; set; }
        public string 抽奖时间 { get; set; }
        public int 轮次 { get; set; }
        public string 状态 { get; set; }
        public string 抽奖方式 { get; set; }
        public string 中奖照片路径 { get; set; }
        public string 备注 { get; set; }
    }

    /// <summary>员工导入与中奖记录导出（ClosedXML + CsvHelper）</summary>
    public static class ImportExportService
    {
        public static bool IsImage(string path)
        {
            return new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif" }
                .Contains(Path.GetExtension(path ?? "").ToLowerInvariant());
        }

        private static readonly CsvConfiguration CsvConf = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            DetectDelimiter = true,
            BadDataFound = null,
            MissingFieldFound = null
        };

        public static void ExportEmployeeTemplate(string path)
        {
            using (var wb = new XLWorkbook())
            {
                var ws = wb.AddWorksheet("员工名单");
                ws.Cell(1, 1).Value = "工号";
                ws.Cell(1, 2).Value = "姓名";
                ws.Cell(1, 3).Value = "部门";
                ws.Cell(1, 4).Value = "是否参与抽奖";
                ws.Cell(1, 5).Value = "照片路径";
                var header = ws.Range(1, 1, 1, 5).Style;
                header.Font.Bold = true;
                header.Font.FontColor = XLColor.White;
                header.Fill.BackgroundColor = XLColor.FromArgb(0xC0, 0x00, 0x00);
                ws.Cell(2, 1).Value = "10001";
                ws.Cell(2, 2).Value = "张三";
                ws.Cell(2, 3).Value = "研发中心";
                ws.Cell(2, 4).Value = "是";
                ws.Cell(2, 5).Value = "";
                ws.Columns().AdjustToContents();
                wb.SaveAs(path);
            }
        }

        /// <summary>导入 CSV 或 Excel 员工名单；严格校验后一次性事务写入</summary>
        public static int ImportEmployees(string path, LotteryDb db, out string error)
        {
            error = "";
            try
            {
                if (!File.Exists(path)) { error = "文件不存在：" + path; return 0; }
                string ext = Path.GetExtension(path).ToLowerInvariant();
                List<string[]> rows;
                if (ext == ".csv")
                    rows = ReadCsv(path);
                else if (ext == ".xlsx" || ext == ".xlsm")
                    rows = ReadXlsx(path);
                else
                { error = "仅支持 .csv、.xlsx、.xlsm 文件。"; return 0; }

                if (rows.Count == 0) { error = "名单为空，未导入任何数据。"; return 0; }

                // 识别表头列索引
                int idxNo = -1, idxName = -1, idxDept = -1, idxActive = -1, idxPhoto = -1;
                string first = string.Join("|", rows[0]).ToLowerInvariant();
                bool hasHeader = first.Contains("工号") || first.Contains("姓名") ||
                                 first.Contains("employeeno") || first.Contains("name") ||
                                 first.Contains("员工") || first.Contains("编号");
                int start = 0;
                if (hasHeader)
                {
                    start = 1;
                    for (int c = 0; c < rows[0].Length; c++)
                    {
                        string h = (rows[0][c] ?? "").Trim().ToLowerInvariant();
                        if (idxNo < 0 && (h.Contains("工号") || h.Contains("编号") || h.Contains("employeeno") || h == "id")) idxNo = c;
                        else if (idxName < 0 && (h.Contains("姓名") || h.Contains("name"))) idxName = c;
                        else if (idxDept < 0 && (h.Contains("部门") || h.Contains("dept") || h.Contains("department"))) idxDept = c;
                        else if (idxActive < 0 && (h.Contains("参与") || h.Contains("启用") || h.Contains("active"))) idxActive = c;
                        else if (idxPhoto < 0 && (h.Contains("照片") || h.Contains("photo"))) idxPhoto = c;
                    }
                    if (idxNo < 0 || idxName < 0)
                    { error = "表头缺少「工号」或「姓名」列，请按照模板格式整理文件。"; return 0; }
                }
                else
                {
                    idxNo = 0; idxName = 1; idxDept = 2; idxActive = 3; idxPhoto = 4;
                }

                var existingNos = new HashSet<string>(db.GetEmployees().Select(e => e.EmployeeNo.Trim()),
                    StringComparer.OrdinalIgnoreCase);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var list = new List<Employee>();
                for (int i = start; i < rows.Count; i++)
                {
                    var r = rows[i];
                    int lineNo = i + 1;
                    string no = Get(r, idxNo).Trim();
                    string name = Get(r, idxName).Trim();
                    if (string.IsNullOrWhiteSpace(no) && string.IsNullOrWhiteSpace(name)) continue;
                    if (string.IsNullOrWhiteSpace(no)) { error = string.Format("第 {0} 行工号为空，请补全后重试。", lineNo); return 0; }
                    if (string.IsNullOrWhiteSpace(name)) { error = string.Format("第 {0} 行姓名为空（工号 {1}），请补全后重试。", lineNo, no); return 0; }
                    if (!seen.Add(no)) { error = string.Format("文件内存在重复工号：{0}（第 {1} 行），已取消导入。", no, lineNo); return 0; }
                    if (existingNos.Contains(no)) { error = string.Format("数据库中已存在工号：{0}（第 {1} 行），已取消导入。", no, lineNo); return 0; }
                    bool active = ParseActive(Get(r, idxActive));
                    list.Add(new Employee
                    {
                        EmployeeNo = no,
                        Name = name,
                        Department = Get(r, idxDept).Trim(),
                        IsActive = active,
                        PhotoPath = Get(r, idxPhoto).Trim()
                    });
                }
                if (list.Count == 0) { error = "名单为空（未解析到有效员工行）。"; return 0; }
                db.BulkInsertEmployees(list);
                db.AddLog("导入员工", string.Format("文件={0}，成功导入 {1} 人", Path.GetFileName(path), list.Count));
                return list.Count;
            }
            catch (InvalidOperationException ex) { error = ex.Message; return 0; }
            catch (Exception ex) { error = "导入失败：" + ex.Message; return 0; }
        }

        private static string Get(string[] row, int idx)
        {
            return idx >= 0 && idx < row.Length ? (row[idx] ?? "") : "";
        }

        private static bool ParseActive(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "否" || v == "0" || v == "false" || v == "不参与" || v == "禁用" || v == "停用" || v == "n")
                return false;
            return true;
        }

        private static List<string[]> ReadCsv(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                bytes = bytes.Skip(3).ToArray();
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch { text = Encoding.GetEncoding("GB18030").GetString(bytes); }
            using (var reader = new StringReader(text))
            using (var csv = new CsvReader(reader, CsvConf))
            {
                var rows = new List<string[]>();
                while (csv.Read())
                {
                    var row = new List<string>();
                    for (int c = 0; c < csv.Parser.Count; c++) row.Add(csv.GetField(c) ?? "");
                    rows.Add(row.ToArray());
                }
                return rows;
            }
        }

        private static List<string[]> ReadXlsx(string path)
        {
            using (var wb = new XLWorkbook(path))
            {
                var ws = wb.Worksheets.First();
                var rows = new List<string[]>();
                int lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
                int lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
                for (int r = 1; r <= lastRow; r++)
                {
                    var row = new string[lastCol];
                    for (int c = 1; c <= lastCol; c++)
                        row[c - 1] = ws.Cell(r, c).GetString() ?? "";
                    rows.Add(row);
                }
                return rows;
            }
        }

        private static List<ExportRow> BuildRows(LotteryDb db, int? prizeId, bool onlyWon)
        {
            var prizes = db.GetPrizes().ToDictionary(p => p.Id, p => p.Name);
            var records = db.GetDrawRecords();
            if (prizeId.HasValue) records = records.Where(r => r.PrizeId == prizeId.Value).ToList();
            if (onlyWon) records = records.Where(r => r.Status == DrawStatus.Won).ToList();
            records = records.OrderByDescending(r => r.Id).ToList();
            var result = new List<ExportRow>();
            int i = 1;
            foreach (var r in records)
            {
                string pname = r.PrizeName;
                if (string.IsNullOrWhiteSpace(pname) && prizes.TryGetValue(r.PrizeId, out var pn)) pname = pn;
                result.Add(new ExportRow
                {
                    序号 = i++,
                    奖项 = pname,
                    工号 = r.EmployeeNo,
                    姓名 = r.EmployeeName,
                    部门 = r.Department,
                    抽奖时间 = r.DrawTime,
                    轮次 = r.Round,
                    状态 = r.Status,
                    抽奖方式 = r.Mode,
                    中奖照片路径 = r.PhotoPath,
                    备注 = r.Note
                });
            }
            return result;
        }

        public static void ExportWinners(LotteryDb db, string path, bool xlsx, int? prizeId = null, bool onlyWon = true)
        {
            var rows = BuildRows(db, prizeId, onlyWon);
            if (xlsx) ExportXlsx(db, path, rows);
            else ExportCsv(path, rows);
        }

        private static void ExportCsv(string path, List<ExportRow> rows)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(true)))
            using (var csv = new CsvWriter(writer, CsvConf))
                csv.WriteRecords(rows);
        }

        private static void ExportXlsx(LotteryDb db, string path, List<ExportRow> rows)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var wb = new XLWorkbook())
            {
                AddSheet(wb, "中奖总表", rows);
                foreach (var prize in db.GetPrizes())
                {
                    var subset = rows.Where(r => r.奖项 == prize.Name).ToList();
                    if (subset.Count > 0) AddSheet(wb, SafeSheet(prize.Name), subset);
                }
                wb.SaveAs(path);
            }
        }

        private static string SafeSheet(string name)
        {
            foreach (char c in new[] { ':', '\\', '/', '?', '*', '[', ']' }) name = name.Replace(c, '_');
            if (name.Length > 28) name = name.Substring(0, 28);
            return string.IsNullOrWhiteSpace(name) ? "奖项" : name;
        }

        private static void AddSheet(XLWorkbook wb, string name, List<ExportRow> rows)
        {
            var ws = wb.Worksheets.Add(name);
            var fields = typeof(ExportRow).GetProperties();
            for (int c = 0; c < fields.Length; c++)
                ws.Cell(1, c + 1).Value = fields[c].Name;
            var style = ws.Range(1, 1, 1, fields.Length).Style;
            style.Font.Bold = true;
            style.Font.FontColor = XLColor.White;
            style.Fill.BackgroundColor = XLColor.FromArgb(0xC0, 0x00, 0x00);
            style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            for (int r = 0; r < rows.Count; r++)
            {
                var item = rows[r];
                for (int c = 0; c < fields.Length; c++)
                    ws.Cell(r + 2, c + 1).Value = Convert.ToString(fields[c].GetValue(item)) ?? "";
            }
            ws.Range(1, 1, rows.Count + 1, fields.Length).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            ws.Columns().AdjustToContents();
            ws.SheetView.FreezeRows(1);
        }

        /// <summary>批量匹配员工照片：按工号或姓名匹配文件名</summary>
        public static int MatchPhotos(LotteryDb db, string folder)
        {
            if (!Directory.Exists(folder)) return 0;
            var photos = Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories)
                .Where(p => new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif" }.Contains(Path.GetExtension(p).ToLowerInvariant()))
                .ToList();
            var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in photos)
            {
                string stem = Path.GetFileNameWithoutExtension(p).Trim();
                if (!byName.ContainsKey(stem)) byName[stem] = p;
                int sep = stem.IndexOfAny(new[] { '_', '-', ' ' });
                if (sep > 0 && !byName.ContainsKey(stem.Substring(0, sep).Trim()))
                    byName[stem.Substring(0, sep).Trim()] = p;
            }
            int matched = 0;
            foreach (var e in db.GetEmployees())
            {
                string path;
                if (byName.TryGetValue(e.EmployeeNo.Trim(), out path) || byName.TryGetValue(e.Name.Trim(), out path))
                { e.PhotoPath = path; db.UpdateEmployee(e); matched++; }
            }
            db.AddLog("匹配照片", string.Format("目录={0}，扫描 {1} 张，匹配 {2} 人", folder, photos.Count, matched));
            return matched;
        }
    }
}
