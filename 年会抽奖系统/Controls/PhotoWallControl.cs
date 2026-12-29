using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using AnnualLottery.Models;

namespace AnnualLottery.Controls
{
    /// <summary>
    /// WPF 照片墙：横向单排 / 纵向单列 / 中央轮播 / 漂浮 / 球面环绕(3D) / 环形旋转 / 隧道推进 / 翻转矩阵 / 弹幕飞入。
    /// 借鉴开源年会抽奖项目（moshang-xc、LOG1997/log-lottery、Kevinlidk/annual-lottery、LuckyYear）
    /// 的 3D 球体与卡片矩阵玩法，全部使用 DrawingContext 自绘，不依赖任何外部素材。
    /// </summary>
    public class PhotoWallControl : FrameworkElement
    {
        private readonly Dictionary<string, ImageSource> _cache = new Dictionary<string, ImageSource>();
        private readonly Pen _border = new Pen(new SolidColorBrush(Color.FromArgb(255, 208, 155, 70)), 1.6);
        private readonly Pen _hiBorder = new Pen(new SolidColorBrush(Color.FromArgb(255, 255, 215, 70)), 3.4);
        private readonly Brush _nameBrush = new SolidColorBrush(Color.FromArgb(255, 150, 20, 25));
        private readonly Brush _idBrush = new SolidColorBrush(Color.FromArgb(255, 120, 80, 50));
        private readonly Brush _shadow = new SolidColorBrush(Color.FromArgb(70, 40, 0, 0));
        private readonly Brush _sheen = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));
        private readonly Brush _placeholder = new LinearGradientBrush(
            Color.FromArgb(255, 205, 55, 55), Color.FromArgb(255, 140, 15, 25), new Point(0, 0), new Point(1, 1));
        /// <summary>照片完整显示时的红金底衬，避免竖版/异形照片留白突兀</summary>
        private readonly Brush _photoBack = new LinearGradientBrush(
            Color.FromArgb(255, 160, 28, 38), Color.FromArgb(255, 108, 8, 18), new Point(0, 0), new Point(1, 1));

        private double _offset, _phase;
        private DateTime _lastFrame = DateTime.MinValue;

        public List<Employee> Employees { get; set; } = new List<Employee>();
        public PhotoScrollMode Mode { get; set; } = PhotoScrollMode.Horizontal;
        public bool Fast { get; set; }
        public bool Running { get; set; } = true;
        public int CardWidth { get; set; } = 132;
        public int CardHeight { get; set; } = 162;

        /// <summary>慢速滚动速度（像素/帧），抽奖过程中可实时调整</summary>
        public static readonly DependencyProperty SlowSpeedProperty = DependencyProperty.Register(
            "SlowSpeed", typeof(double), typeof(PhotoWallControl),
            new FrameworkPropertyMetadata(2.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>快速滚动速度（像素/帧），抽奖过程中可实时调整</summary>
        public static readonly DependencyProperty FastSpeedProperty = DependencyProperty.Register(
            "FastSpeed", typeof(double), typeof(PhotoWallControl),
            new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double SlowSpeed
        {
            get { return (double)GetValue(SlowSpeedProperty); }
            set { SetValue(SlowSpeedProperty, value); }
        }

        public double FastSpeed
        {
            get { return (double)GetValue(FastSpeedProperty); }
            set { SetValue(FastSpeedProperty, value); }
        }

        public PhotoWallControl()
        {
            // 滚动卡片可能越过画布边界，裁剪在舞台内以免覆盖顶部奖项信息与底部状态条
            ClipToBounds = true;
            Loaded += (s, e) => CompositionTarget.Rendering += OnRendering;
            Unloaded += (s, e) => CompositionTarget.Rendering -= OnRendering;
        }

        public void ClearCache() { _cache.Clear(); }

        private ImageSource GetImage(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            ImageSource img;
            if (_cache.TryGetValue(path, out img)) return img;
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(path, UriKind.Absolute);
                bi.CacheOption = BitmapCacheOption.OnLoad; // 立即解码，避免锁定文件导致中奖照片无法移动
                bi.DecodePixelWidth = 220;
                bi.EndInit();
                bi.Freeze();
                _cache[path] = bi;
                return bi;
            }
            catch { return null; }
        }

        private void OnRendering(object sender, EventArgs e)
        {
            if (!Running || ActualWidth < 10) return;
            var now = DateTime.Now;
            if ((now - _lastFrame).TotalMilliseconds < 32) return;
            _lastFrame = now;
            // 速度每帧读取属性，因此调整后立即生效，无需重启
            double step = Fast ? FastSpeed : SlowSpeed;
            if (step < 0.05) step = 0.05;
            _offset += step;
            _phase += Fast ? 0.22 : 0.035;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            if (w < 10 || h < 10) return;
            var people = Employees;
            if (people == null || people.Count == 0)
            {
                var ft = MakeText("暂无可参与抽奖人员，请在「员工管理」导入名单与照片", 20, System.Windows.Media.Brushes.Gold, true);
                dc.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
                return;
            }
            try
            {
                switch (Mode)
                {
                    case PhotoScrollMode.Horizontal: DrawHorizontal(dc, w, h, people); break;
                    case PhotoScrollMode.Vertical: DrawVertical(dc, w, h, people); break;
                    case PhotoScrollMode.Wave: DrawCenterSpotlight(dc, w, h, people); break;
                    case PhotoScrollMode.Floating: DrawFloating(dc, w, h, people); break;
                    case PhotoScrollMode.Sphere: DrawSphere(dc, w, h, people); break;
                    case PhotoScrollMode.Ring: DrawRing(dc, w, h, people); break;
                    case PhotoScrollMode.Tunnel: DrawTunnel(dc, w, h, people); break;
                    case PhotoScrollMode.Flip: DrawFlip(dc, w, h, people); break;
                    default: DrawDanmaku(dc, w, h, people); break;
                }
            }
            catch (Exception ex)
            {
                // 单帧渲染异常不应让整个大屏变黑，记录日志后继续下一帧
                LogRenderError(ex);
            }
        }

        private static DateTime _lastErrorLog = DateTime.MinValue;

        /// <summary>渲染异常写日志（同一秒内只记一次，避免刷屏）</summary>
        private static void LogRenderError(Exception ex)
        {
            try
            {
                if ((DateTime.Now - _lastErrorLog).TotalSeconds < 3) return;
                _lastErrorLog = DateTime.Now;
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "render_errors.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + ex + Environment.NewLine);
            }
            catch { }
        }

        private int Pick(int index, int count)
        {
            index %= count;
            return index < 0 ? index + count : index;
        }

        /// <summary>限制卡片左上角位置，保证缩放后的整张卡片（含照片）完整落在舞台内不被裁切</summary>
        private static Point ClampCard(double w, double h, double cw, double ch, double scale,
                                       double rawX, double rawY)
        {
            double padX = Math.Max(0, cw * (scale - 1) / 2);
            double padY = Math.Max(0, ch * (scale - 1) / 2);
            double minX = 6 + padX, maxX = w - 6 - cw - padX;
            double minY = 6 + padY, maxY = h - 6 - ch - padY;
            double x = maxX >= minX ? Math.Max(minX, Math.Min(maxX, rawX)) : (w - cw * scale) / 2;
            double y = maxY >= minY ? Math.Max(minY, Math.Min(maxY, rawY)) : (h - ch * scale) / 2;
            return new Point(x, y);
        }

        /// <summary>横向单排：卡片沿舞台垂直中线排成单排，匀速循环滑过</summary>
        private void DrawHorizontal(DrawingContext dc, double w, double h, List<Employee> people)
        {
            double scale = 1.45;
            int cw = (int)(CardWidth * scale), ch = (int)(CardHeight * scale), gap = 26;
            int cellW = cw + gap;
            double sy = (h - ch) / 2;
            double shift = _offset % cellW;
            int baseIdx = (int)(_offset / cellW);
            int count = (int)Math.Ceiling(w / cellW) + 2;
            for (int c = -1; c <= count; c++)
            {
                double x = -shift + c * cellW;
                if (x + cw < -20 || x > w + 20) continue;
                DrawCard(dc, people[Pick(baseIdx + c, people.Count)], x, sy, cw, ch, 1, 0, 1, false, scale);
            }
        }

        /// <summary>纵向单列：卡片沿舞台水平中线排成单列，匀速循环滚过</summary>
        private void DrawVertical(DrawingContext dc, double w, double h, List<Employee> people)
        {
            double scale = 1.45;
            int cw = (int)(CardWidth * scale), ch = (int)(CardHeight * scale), gap = 26;
            int cellH = ch + gap;
            double sx = (w - cw) / 2;
            double shift = _offset % cellH;
            int baseIdx = (int)(_offset / cellH);
            int count = (int)Math.Ceiling(h / cellH) + 2;
            for (int r = -1; r <= count; r++)
            {
                double y = -shift + r * cellH;
                if (y + ch < -20 || y > h + 20) continue;
                DrawCard(dc, people[Pick(baseIdx + r, people.Count)], sx, y, cw, ch, 1, 0, 1, false, scale);
            }
        }

        /// <summary>中央轮播：屏幕正中单独一个窗口，逐位轮动展示人员照片与信息</summary>
        private void DrawCenterSpotlight(DrawingContext dc, double w, double h, List<Employee> people)
        {
            // 缩小主窗口并为上方独立铭牌留出空间，彻底避免「参选人员轮播」标签压住照片
            double ch = Math.Min(h * 0.68, 610);
            double cw = Math.Min(w * 0.42, ch * 0.76);
            if (cw < 160 || ch < 220)
            {
                cw = Math.Max(160, w * 0.5);
                ch = Math.Max(220, h * 0.62);
            }
            double cx = w / 2, cy = h / 2 + 18 * (h / 876.0);
            double x = cx - cw / 2, y = cy - ch / 2;
            double k = cw / 471.0; // 以 471×620 为基准等比缩放窗口内元素

            // 轮动节奏跟随 ↑↓ 速度实时变化：慢速约 2.5 秒/人，快速约 0.3 秒/人
            double slot = Fast ? Math.Max(24, FastSpeed * 8) : Math.Max(60, SlowSpeed * 70);
            int idx = (int)(_offset / slot);
            double t = (_offset % slot) / slot;
            var p = people[Pick(idx, people.Count)];
            double alpha = Math.Max(0.08, Math.Min(1, Math.Min(t / 0.16, (1 - t) / 0.12)));
            double pop = 0.94 + 0.06 * Math.Min(1, t / 0.18);

            // 顶部铭牌：上移至窗口之外，与照片完全分离，不随人员切换闪烁
            double plaqueH = 48 * k;
            double plaqueW = Math.Min(cw * 0.86, 430 * k);
            double plaqueY = Math.Max(8 * k, y - 18 - plaqueH - 10 * k);
            double plaqueX = cx - plaqueW / 2;
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(235, 150, 10, 24)), _hiBorder,
                RoundedRect(new Rect(plaqueX, plaqueY, plaqueW, plaqueH), 12));
            var title = MakeText("参 选 人 员 轮 播", 22 * k, System.Windows.Media.Brushes.Gold, true);
            dc.DrawText(title, new Point(cx - title.Width / 2,
                plaqueY + (plaqueH - title.Height) / 2));
            var counter = MakeText((idx % people.Count + 1) + " / " + people.Count, 14 * k,
                new SolidColorBrush(Color.FromArgb(255, 255, 225, 165)));
            dc.DrawText(counter, new Point(plaqueX + plaqueW - 14 * k - counter.Width,
                plaqueY + (plaqueH - counter.Height) / 2));

            // 外层柔光与金色装饰框（窗口本身保持稳定，不随人员切换闪烁）
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(42, 255, 205, 100)), null,
                RoundedRect(new Rect(x - 18, y - 18, cw + 36, ch + 36), 26));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(210, 105, 0, 14)), _hiBorder,
                RoundedRect(new Rect(x - 8, y - 8, cw + 16, ch + 16), 20));
            double d = 9;
            var gold = new SolidColorBrush(Color.FromArgb(255, 255, 215, 100));
            foreach (var corner in new[]
            {
                new Point(x - 8, y - 8), new Point(x + cw + 8, y - 8),
                new Point(x - 8, y + ch + 8), new Point(x + cw + 8, y + ch + 8)
            })
            {
                var diamond = new PathGeometry();
                var fig = new PathFigure { IsClosed = true, StartPoint = new Point(corner.X, corner.Y - d) };
                fig.Segments.Add(new LineSegment(new Point(corner.X + d, corner.Y), true));
                fig.Segments.Add(new LineSegment(new Point(corner.X, corner.Y + d), true));
                fig.Segments.Add(new LineSegment(new Point(corner.X - d, corner.Y), true));
                diamond.Figures.Add(fig);
                dc.DrawGeometry(gold, null, diamond);
            }

            // 人员信息窗口：切换时淡入并轻微放大
            dc.PushOpacity(alpha);
            dc.PushTransform(new TranslateTransform(cx, cy));
            dc.PushTransform(new ScaleTransform(pop, pop));
            double lx = -cw / 2, ly = -ch / 2;
            dc.DrawGeometry(_shadow, null, RoundedRect(new Rect(lx + 5, ly + 7, cw, ch), 18));
            var bg = new LinearGradientBrush(Colors.FromArgb(255, 255, 250, 238),
                Colors.FromArgb(255, 245, 222, 190), new Point(0, 0), new Point(0, 1));
            dc.DrawGeometry(bg, _border, RoundedRect(new Rect(lx, ly, cw, ch), 16));

            // 照片区从窗口内顶部开始，完整显示（Contain）不裁掉头像
            double photoTop = ly + 20 * k;
            double photoH = ch - 188 * k;
            var photoRect = new Rect(lx + 22 * k, photoTop, cw - 44 * k, photoH);
            var img = GetImage(p.PhotoPath);
            dc.DrawGeometry(img == null ? _placeholder : _photoBack, null, RoundedRect(photoRect, 10));
            if (img != null)
            {
                dc.PushClip(RoundedRect(photoRect, 10));
                double ratio = Math.Min(photoRect.Width / img.Width, photoRect.Height / img.Height);
                double dw = img.Width * ratio, dh = img.Height * ratio;
                dc.DrawImage(img, new Rect(photoRect.X + (photoRect.Width - dw) / 2,
                    photoRect.Y + (photoRect.Height - dh) / 2, dw, dh));
                dc.Pop(); // 解除 PushClip
            }
            else
            {
                dc.DrawGeometry(_placeholder, null, RoundedRect(photoRect, 10));
                string ch0 = !string.IsNullOrWhiteSpace(p.Name) ? p.Name.Substring(0, 1) : "★";
                var ft = MakeText(ch0, 96 * k, new SolidColorBrush(Color.FromArgb(230, 255, 220, 130)), true);
                dc.DrawText(ft, new Point(photoRect.X + (photoRect.Width - ft.Width) / 2,
                    photoRect.Y + (photoRect.Height - ft.Height) / 2));
            }

            var name = MakeText(p.Name ?? "员工", 38 * k, _nameBrush, true);
            dc.DrawText(name, new Point(lx + (cw - name.Width) / 2, photoRect.Bottom + 10 * k));
            var no = MakeText("工号：" + (p.EmployeeNo ?? ""), 19 * k, _idBrush);
            dc.DrawText(no, new Point(lx + (cw - no.Width) / 2, photoRect.Bottom + 54 * k));
            var dept = MakeText(p.Department ?? "", 16 * k, _idBrush);
            dc.DrawText(dept, new Point(lx + (cw - dept.Width) / 2, photoRect.Bottom + 80 * k));

            double barY = ly + ch - 24 * k;
            double barW = cw - 64 * k;
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(255, 232, 205, 165)), null,
                RoundedRect(new Rect(lx + 32 * k, barY, barW, 6 * k), 3));
            double progress = (idx + t + 1) / people.Count;
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(255, 208, 60, 40)), null,
                RoundedRect(new Rect(lx + 32 * k, barY, Math.Max(6 * k, barW * progress), 6 * k), 3));

            dc.Pop(); // 解除 scale
            dc.Pop(); // 解除 translate
            dc.Pop(); // 解除 opacity
        }

        private void DrawFloating(DrawingContext dc, double w, double h, List<Employee> people)
        {
            int cw = (int)(CardWidth * 0.9), ch = (int)(CardHeight * 0.9);
            int cols = Math.Max(2, (int)(w / (cw + 30)));
            int rows = Math.Max(2, (int)(h / (ch + 30)));
            int count = Math.Min(people.Count, cols * rows);
            int seed = (int)(_offset * 0.12);
            var used = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                int idx = Pick(seed + i * 3 + (i * 7) % 5, people.Count);
                if (!used.Add(idx)) idx = Pick(seed + i * 3 + 1, people.Count);
                double a = _phase * 0.75 + idx * 1.37;
                double amp = Fast ? 8 : 28;
                // 基础位置预留漂浮振幅，避免卡片晃动时越出舞台被裁掉照片
                double bx = 10 + amp + (idx * 137.5) % Math.Max(1, w - cw - 20 - 2 * amp);
                double by = 10 + amp + (idx * 271.3) % Math.Max(1, h - ch - 20 - 2 * amp);
                double sc = 0.92 + Math.Cos(a * 0.5) * 0.08;
                var pos = ClampCard(w, h, cw, ch, sc,
                    bx + Math.Sin(a) * amp, by + Math.Cos(a * 0.8) * amp);
                DrawCard(dc, people[idx], pos.X, pos.Y,
                    cw, ch, sc, Math.Sin(a * 0.6) * (Fast ? 4 : 9), 1, false);
            }
        }

        #region 3D 球面 / 环形 / 隧道 / 翻转 / 弹幕

        /// <summary>球面环绕：仿 CSS3D 球体，卡片贴着球面旋转（借鉴 3D 球体抽奖项目）</summary>
        private void DrawSphere(DrawingContext dc, double w, double h, List<Employee> people)
        {
            int count = Math.Min(people.Count, 72);
            double cx = w / 2, cy = h / 2;
            double R = Math.Min(w, h) * 0.46;
            double spin = _offset * 0.0045;
            double tilt = 0.30;
            int cw = (int)(CardWidth * 0.66), ch = (int)(CardHeight * 0.66);
            int drift = (int)(_offset / 2.5);
            var cards = new List<(double Depth, double X, double Y, double Scale, double Opacity,
                                  Employee Person, bool Highlight)>();
            for (int i = 0; i < count; i++)
            {
                double yy = 1 - (i / (double)Math.Max(1, count - 1)) * 2;   // -1 ~ 1
                double rr = Math.Sqrt(Math.Max(0, 1 - yy * yy));
                double theta = i * 2.399963;                                // 黄金角分布
                double x0 = Math.Cos(theta) * rr, z0 = Math.Sin(theta) * rr;

                double cosA = Math.Cos(spin), sinA = Math.Sin(spin);
                double x1 = x0 * cosA + z0 * sinA;
                double z1 = -x0 * sinA + z0 * cosA;
                double y2 = yy * Math.Cos(tilt) - z1 * Math.Sin(tilt);
                double z2 = yy * Math.Sin(tilt) + z1 * Math.Cos(tilt);
                if (z2 < -0.25) continue;                                    // 背面剔除

                double persp = 1 + z2 * 0.38;
                double scale = persp * (Fast ? 0.92 : 1.0);
                double sx = cx + x1 * R * persp;
                double sy = cy + y2 * R * persp * 0.88;
                double opacity = Math.Max(0.15, Math.Min(1, 0.38 + z2 * 0.75));
                cards.Add((z2, sx - cw / 2.0, sy - ch / 2.0, scale, opacity,
                           people[Pick(i + drift, people.Count)], z2 > 0.55));
            }
            // 画家算法：先画远处的卡片，近处照片完整覆盖在上方，不再被后排遮挡
            cards.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            foreach (var c in cards)
            {
                var pos = ClampCard(w, h, cw, ch, c.Scale, c.X, c.Y);
                DrawCard(dc, c.Person, pos.X, pos.Y, cw, ch, c.Scale, 0, c.Opacity, c.Highlight);
            }
        }

        /// <summary>环形旋转：卡片沿圆周排布并整体旋转</summary>
        private void DrawRing(DrawingContext dc, double w, double h, List<Employee> people)
        {
            int count = Math.Min(people.Count, 56);
            double cx = w / 2, cy = h / 2;
            double R = Math.Min(w, h) * 0.38;
            double rot = _offset * 0.0035;
            int cw = (int)(CardWidth * 0.66), ch = (int)(CardHeight * 0.66);
            int drift = (int)(_offset / 2);
            var cards = new List<(double Depth, double X, double Y, double Scale, double Opacity,
                                  Employee Person, bool Highlight)>();
            for (int i = 0; i < count; i++)
            {
                double ang = rot + i * (2 * Math.PI / count);
                double depth = Math.Cos(ang);                       // 1 = 最近
                double persp = 0.55 + (depth + 1) / 2 * 0.65;
                double sx = cx + Math.Cos(ang) * R;
                double sy = cy + Math.Sin(ang) * R * 0.62;
                double opacity = Math.Max(0.2, Math.Min(1, 0.45 + depth * 0.55));
                cards.Add((depth, sx - cw / 2.0, sy - ch / 2.0, persp, opacity,
                           people[Pick(i + drift, people.Count)], depth > 0.75));
            }
            cards.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            foreach (var c in cards)
            {
                var pos = ClampCard(w, h, cw, ch, c.Scale, c.X, c.Y);
                DrawCard(dc, c.Person, pos.X, pos.Y, cw, ch, c.Scale, 0, c.Opacity, c.Highlight);
            }
        }

        /// <summary>隧道推进：卡片沿纵深螺旋冲向屏幕</summary>
        private void DrawTunnel(DrawingContext dc, double w, double h, List<Employee> people)
        {
            int count = Math.Min(people.Count, 42);
            double cx = w / 2, cy = h / 2;
            double t = (_offset * (Fast ? 0.012 : 0.0025)) % 1.0;
            int cw = (int)(CardWidth * 0.7), ch = (int)(CardHeight * 0.7);
            int drift = (int)(_offset / 2);
            var cards = new List<(double Depth, double X, double Y, double Scale, double Opacity,
                                  Employee Person, bool Highlight)>();
            for (int i = 0; i < count; i++)
            {
                double z = (i / (double)count + t) % 1.0;           // 0 = 最远
                double depth = 1 - z;
                double persp = 0.3 + depth * 1.05;
                double ang = z * Math.PI * 3.2 + _offset * 0.006;
                double rad = Math.Min(w, h) * 0.34 * (1 - z * 0.55);
                double sx = cx + Math.Cos(ang) * rad;
                double sy = cy + Math.Sin(ang) * rad * 0.72;
                double opacity = Math.Max(0.18, Math.Min(1, 0.25 + depth * 0.8));
                cards.Add((depth, sx - cw / 2.0, sy - ch / 2.0, persp, opacity,
                           people[Pick(i + drift, people.Count)], depth > 0.8));
            }
            cards.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            foreach (var c in cards)
            {
                var pos = ClampCard(w, h, cw, ch, c.Scale, c.X, c.Y);
                DrawCard(dc, c.Person, pos.X, pos.Y, cw, ch, c.Scale, 0, c.Opacity, c.Highlight);
            }
        }

        /// <summary>翻转矩阵：卡片像老虎机一样逐张翻面</summary>
        private void DrawFlip(DrawingContext dc, double w, double h, List<Employee> people)
        {
            int cw = (int)(CardWidth * 0.82), ch = (int)(CardHeight * 0.82), gap = 12;
            int cellW = cw + gap, cellH = ch + gap;
            int cols = Math.Max(2, (int)((w + gap) / cellW));
            int rows = Math.Max(2, (int)((h + gap) / cellH));
            double sx = (w - (cols * cellW - gap)) / 2, sy = (h - (rows * cellH - gap)) / 2;
            int drift = (int)(_offset / 1.5);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int idx = r * cols + c;
                    double flip = Math.Sin(_phase * (Fast ? 2.2 : 0.9) + idx * 0.7);
                    double squash = Math.Abs(flip);                    // 横向压扁模拟翻面
                    if (squash < 0.06) continue;
                    double x = sx + c * cellW + (cw - cw * squash) / 2;
                    double y = sy + r * cellH;
                    DrawCard(dc, people[Pick(idx + drift, people.Count)], x, y, cw, ch,
                        squash, 0, Math.Max(0.35, Math.Min(1, 0.55 + squash * 0.45)), squash > 0.92);
                }
        }

        /// <summary>弹幕飞入：卡片从右侧依次飞入并循环</summary>
        private void DrawDanmaku(DrawingContext dc, double w, double h, List<Employee> people)
        {
            int count = Math.Min(people.Count, 48);
            int cw = (int)(CardWidth * 0.8), ch = (int)(CardHeight * 0.8);
            double travel = w + cw + 60;
            double speed = Fast ? 320 : 90;
            double basePos = (_offset * speed) % travel;
            int drift = (int)(_offset / 2);
            for (int i = 0; i < count; i++)
            {
                double lane = (i % 6) / 6.0;
                double y = h * (0.08 + lane * 0.84) - ch / 2;
                double x = w + cw - ((basePos + i * (travel / count)) % travel);
                if (x < -cw - 20 || x > w + 20) continue;
                DrawCard(dc, people[Pick(i + drift, people.Count)], x, y, cw, ch, 1, 0, 1, false);
            }
        }

        #endregion

        private void DrawCard(DrawingContext dc, Employee p, double x, double y, double cw, double ch,
                              double scale, double angle, double opacity, bool highlight, double textScale = 1.0)
        {
            // 变换栈严格对称：4 次 Push 对应 4 次 Pop。
            // 旋转角度为 0、缩放为 1 时是恒等变换，视觉与条件分支写法一致，
            // 但避免了「按条件 Push、按条件 Pop」导致的栈深度错位（Pop 溢出异常）。
            dc.PushTransform(new TranslateTransform(x + cw / 2, y + ch / 2));
            dc.PushTransform(new RotateTransform(angle));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-cw / 2, -ch / 2));
            if (opacity < 0.999) dc.PushOpacity(Math.Max(0, opacity));

            var rect = new Rect(0, 0, cw, ch);
            dc.DrawGeometry(_shadow, null, RoundedRect(new Rect(3, 5, cw, ch), 12));
            var cardBg = new LinearGradientBrush(Colors.FromArgb(255, 255, 250, 238),
                Colors.FromArgb(255, 246, 226, 198), new Point(0, 0), new Point(0, 1));
            dc.DrawGeometry(cardBg, highlight ? _hiBorder : _border, RoundedRect(rect, 10));

            double photoH = ch - 48;
            var photoRect = new Rect(6, 6, cw - 12, photoH - 6);
            var img = GetImage(p.PhotoPath);
            // 统一底衬；有照片时用 Contain 完整显示，竖版一寸照不再被裁掉头顶或肩膀
            dc.DrawGeometry(img == null ? _placeholder : _photoBack, null, RoundedRect(photoRect, 7));
            if (img != null)
            {
                dc.PushClip(RoundedRect(photoRect, 7));
                double ratio = Math.Min(photoRect.Width / img.Width, photoRect.Height / img.Height);
                double dw = img.Width * ratio, dh = img.Height * ratio;
                dc.DrawImage(img, new Rect(photoRect.X + (photoRect.Width - dw) / 2,
                    photoRect.Y + (photoRect.Height - dh) / 2, dw, dh));
                dc.Pop(); // 解除 PushClip
            }
            else
            {
                string ch0 = !string.IsNullOrWhiteSpace(p.Name) ? p.Name.Substring(0, 1) : "★";
                var ft = MakeText(ch0, 30 * textScale, new SolidColorBrush(Color.FromArgb(230, 255, 220, 130)), true);
                dc.DrawText(ft, new Point(photoRect.X + (photoRect.Width - ft.Width) / 2,
                    photoRect.Y + (photoRect.Height - ft.Height) / 2));
                dc.DrawGeometry(_sheen, null, SheenGeometry(photoRect));
            }
            var name = MakeText(p.Name ?? "员工", 12 * textScale, _nameBrush, true);
            dc.DrawText(name, new Point((cw - name.Width) / 2, photoH + 2 * textScale));
            var no = MakeText(p.EmployeeNo ?? "", 9 * textScale, _idBrush);
            dc.DrawText(no, new Point((cw - no.Width) / 2, photoH + 21 * textScale));
            if (highlight)
            {
                var hi = MakeText("★", 12 * textScale, new SolidColorBrush(Color.FromArgb(255, 214, 60, 40)), true);
                dc.DrawText(hi, new Point(cw - 18 * textScale, photoH - 14 * textScale));
            }

            if (opacity < 0.999) dc.Pop(); // 解除 PushOpacity
            dc.Pop(); // 撤销 translate(-cw/2, -ch/2)
            dc.Pop(); // 撤销 scale
            dc.Pop(); // 撤销 rotate
            dc.Pop(); // 撤销 translate(卡片中心)
        }

        /// <summary>照片上的斜向高光带</summary>
        private static Geometry SheenGeometry(Rect r)
        {
            var geo = new PathGeometry();
            var fig = new PathFigure { IsClosed = true, StartPoint = new Point(r.X - 8, r.Bottom) };
            fig.Segments.Add(new LineSegment(new Point(r.X + 16, r.Y), true));
            fig.Segments.Add(new LineSegment(new Point(r.X + 38, r.Y), true));
            fig.Segments.Add(new LineSegment(new Point(r.X + 14, r.Bottom), true));
            geo.Figures.Add(fig);
            return geo;
        }

        private static FormattedText MakeText(string s, double size, Brush brush, bool bold = false)
        {
            return new FormattedText(s ?? "", System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface(new FontFamily("Microsoft YaHei"),
                    bold ? FontStyles.Normal : FontStyles.Normal,
                    bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
                size, brush, 1);
        }

        private static Geometry RoundedRect(Rect r, double radius)
        {
            return new RectangleGeometry(r, radius, radius);
        }
    }
}
