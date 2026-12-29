using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AnnualLottery.Services
{
    /// <summary>GitHub Release 版本信息</summary>
    public class UpdateInfo
    {
        public string TagName { get; set; } = "";
        public string Version { get; set; } = "";
        public string Title { get; set; } = "";
        public string PublishedAt { get; set; } = "";
        public string ReleaseUrl { get; set; } = "";
        public string ReleaseNotes { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string AssetName { get; set; } = "";
        public long FileSizeBytes { get; set; }
        /// <summary>GitHub 资产 digest 中的 sha256 十六进制串（可能为空）</summary>
        public string Sha256 { get; set; } = "";
        public Version CurrentVersion { get; set; }
        public Version LatestVersion { get; set; }
        /// <summary>最新版本是否高于当前运行版本</summary>
        public bool HasUpdate { get; set; }
        /// <summary>是否附带可自动安装的 Setup 安装包</summary>
        public bool HasInstaller { get { return !string.IsNullOrWhiteSpace(DownloadUrl); } }
    }

    /// <summary>检查更新结果</summary>
    public class UpdateCheckResult
    {
        public bool Success { get; set; }
        public string Error { get; set; } = "";
        public UpdateInfo Latest { get; set; }
    }

    /// <summary>
    /// 自动更新服务：关联 GitHub 仓库 amygoTV/AnnualLottery 的 releases/latest，
    /// 仅使用 .NET 8 内置 API（System.Net.Http / System.Text.Json），不引入外部依赖。
    /// 下载完成后通过 Windows 自带 PowerShell 等待主程序退出 → 静默安装 → 自动重启。
    /// </summary>
    public static class UpdateService
    {
        public const string Owner = "amygoTV";
        public const string Repo = "AnnualLottery";
        public static readonly string LatestReleaseApi = "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest";
        public static readonly string ReleasesPage = "https://github.com/" + Owner + "/" + Repo + "/releases";

        private static readonly HttpClient ApiClient = CreateApiClient();
        private static readonly HttpClient DownloadClient = CreateDownloadClient();

        private static HttpClient CreateApiClient()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("AnnualLottery-Updater/" + CurrentVersionText);
            h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return h;
        }

        private static HttpClient CreateDownloadClient()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("AnnualLottery-Updater/" + CurrentVersionText);
            return h;
        }

        /// <summary>当前运行版本（来自程序集 Version）</summary>
        public static Version CurrentVersion
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0, 0); }
        }

        public static string CurrentVersionText { get { return ToDisplay(CurrentVersion); } }

        public static string ToDisplay(Version v)
        {
            if (v == null) return "";
            return string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}",
                Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));
        }

        /// <summary>统一补齐为 4 段版本号再比较，避免 Version(1,2) 小于 Version(1,2,0,0)</summary>
        public static Version Normalize(Version v)
        {
            if (v == null) return new Version(0, 0, 0, 0);
            return new Version(Math.Max(0, v.Major), Math.Max(0, v.Minor),
                Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        /// <summary>解析 tag_name（支持 v1.2.0 / 1.2.0 / v1.2.0-beta 等写法）</summary>
        public static Version ParseVersion(string tagOrVersion)
        {
            if (string.IsNullOrWhiteSpace(tagOrVersion)) return null;
            string s = tagOrVersion.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash >= 0) s = s.Substring(0, dash);
            if (Version.TryParse(s, out Version parsed)) return parsed;
            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 4) return null;
            int[] nums = new int[4];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out nums[i]))
                    return null;
            }
            return new Version(nums[0], nums[1], nums[2], nums[3]);
        }

        /// <summary>解析 GitHub releases/latest 的 JSON（独立出来便于离线验证）</summary>
        public static UpdateInfo ParseReleaseJson(string json, Version currentVersion = null)
        {
            Version current = Normalize(currentVersion ?? CurrentVersion);
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    throw new JsonException("Release 响应不是 JSON 对象");
                string tag = GetString(root, "tag_name");
                Version latest = ParseVersion(tag);
                if (latest == null)
                    throw new JsonException("无法解析 Release 版本号：" + tag);

                var info = new UpdateInfo
                {
                    TagName = tag,
                    Version = ToDisplay(latest),
                    Title = GetString(root, "name"),
                    PublishedAt = GetString(root, "published_at"),
                    ReleaseUrl = GetString(root, "html_url"),
                    ReleaseNotes = GetString(root, "body"),
                    CurrentVersion = currentVersion ?? CurrentVersion,
                    LatestVersion = latest,
                    HasUpdate = Normalize(latest) > current
                };

                if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    foreach (var asset in assets.EnumerateArray())
                    {
                        string name = GetString(asset, "name");
                        string url = GetString(asset, "browser_download_url");
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url)) continue;
                        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                        // 只认安装包，跳过便携版/符号/调试文件
                        if (name.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        info.AssetName = name;
                        info.DownloadUrl = url;
                        info.FileSizeBytes = asset.TryGetProperty("size", out var sz) && sz.TryGetInt64(out long sizeVal)
                            ? sizeVal : 0;
                        string digest = GetString(asset, "digest");
                        if (!string.IsNullOrWhiteSpace(digest) &&
                            digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                            info.Sha256 = digest.Substring(7).Trim();
                        break;
                    }
                }
                return info;
            }
        }

        /// <summary>查询 GitHub 最新正式版 Release</summary>
        public static async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
        {
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi))
                {
                    req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
                    using (var resp = await ApiClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        if (!resp.IsSuccessStatusCode)
                            return new UpdateCheckResult { Success = false, Error = "GitHub 接口返回 HTTP " + (int)resp.StatusCode };
                        string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                        return new UpdateCheckResult { Success = true, Latest = ParseReleaseJson(json) };
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return new UpdateCheckResult { Success = false, Error = "检查已取消" };
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult { Success = false, Error = ex.Message };
            }
        }

        /// <summary>临时更新目录（ASCII 路径，避免中文用户名导致的脚本编码问题）</summary>
        public static string GetUpdateDirectory()
        {
            string dir = Path.Combine(Path.GetTempPath(), "AnnualLotteryUpdate");
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>下载并校验安装包（大小、MZ 文件头、可选 SHA-256）</summary>
        public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<double> progress = null,
            CancellationToken ct = default)
        {
            if (info == null || string.IsNullOrWhiteSpace(info.DownloadUrl))
                throw new InvalidOperationException("该版本未附带可下载的安装包");

            string dir = GetUpdateDirectory();
            foreach (string old in Directory.GetFiles(dir, "AnnualLottery_Setup_*.exe"))
            {
                try { File.Delete(old); } catch { }
            }

            string fileName = string.IsNullOrWhiteSpace(info.AssetName)
                ? "AnnualLottery_Setup.exe" : Path.GetFileName(info.AssetName);
            string target = Path.Combine(dir, fileName);
            string tmp = target + ".part";
            if (File.Exists(tmp)) File.Delete(tmp);

            using (var resp = await DownloadClient.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? info.FileSizeBytes;
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                using (var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                {
                    byte[] buffer = new byte[81920];
                    long read = 0;
                    int n;
                    while ((n = await stream.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        fs.Write(buffer, 0, n);
                        read += n;
                        if (total > 0) progress?.Report(Math.Min(1.0, (double)read / total));
                    }
                    fs.Flush();
                }
            }

            var fi = new FileInfo(tmp);
            if (fi.Length < 1024 * 1024)
                throw new InvalidOperationException("下载文件过小，可能网络中断");
            using (var head = File.OpenRead(tmp))
            {
                byte[] mz = new byte[2];
                if (head.Read(mz, 0, 2) != 2 || mz[0] != (byte)'M' || mz[1] != (byte)'Z')
                    throw new InvalidOperationException("下载文件不是有效的 Windows 安装程序");
            }
            if (info.FileSizeBytes > 0 && fi.Length != info.FileSizeBytes)
                throw new InvalidOperationException("文件大小校验失败（期望 " + info.FileSizeBytes + "，实际 " + fi.Length + "）");
            if (!string.IsNullOrWhiteSpace(info.Sha256))
            {
                using (var sha = SHA256.Create())
                using (var f = File.OpenRead(tmp))
                {
                    string actual = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").Trim();
                    if (!string.Equals(actual, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("SHA-256 校验失败，安装包可能已损坏");
                }
            }

            if (File.Exists(target)) File.Delete(target);
            File.Move(tmp, target);
            progress?.Report(1.0);
            return target;
        }

        /// <summary>构造 PowerShell 静默更新启动参数（独立出来便于离线验证，不落地临时脚本）</summary>
        public static string BuildUpdateArguments(int pid, string installerPath, string exePath)
        {
            string script =
                "$ErrorActionPreference='Stop';" +
                "Wait-Process -Id " + pid.ToString(CultureInfo.InvariantCulture) + " -ErrorAction SilentlyContinue;" +
                "Start-Sleep -Milliseconds 900;" +
                "Start-Process -FilePath '" + EscapePs(installerPath) + "' -ArgumentList '/S' -Wait;" +
                "Start-Sleep -Milliseconds 900;" +
                "Start-Process -FilePath '" + EscapePs(exePath) + "';";
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            return "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded;
        }

        /// <summary>启动静默更新：等待主程序退出 → 安装 → 重启，然后由调用方立即关闭主程序</summary>
        public static void InstallAndRestart(string installerPath)
        {
            if (!File.Exists(installerPath)) throw new FileNotFoundException("找不到安装包", installerPath);
            string exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "年会抽奖系统.exe");
            string args = BuildUpdateArguments(Environment.ProcessId, installerPath, exePath);
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = args,
                UseShellExecute = true
            };
            Process.Start(psi);
        }

        public static void OpenReleasePage()
        {
            Process.Start(new ProcessStartInfo { FileName = ReleasesPage, UseShellExecute = true });
        }

        public static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        private static string EscapePs(string s)
        {
            return (s ?? "").Replace("'", "''");
        }

        private static string GetString(JsonElement obj, string property)
        {
            if (obj.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? "";
            return "";
        }
    }
}
