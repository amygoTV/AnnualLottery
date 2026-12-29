using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;

namespace AnnualLottery.Controls
{
    /// <summary>
    /// WPF 2027 丁未羊年主题动态背景：红金渐变、羊字暗纹与「2027 · 丁未羊年」、双卷角纹章、
    /// 祥云带、羊字摇摆灯笼、飘落祥云/羊角/元宝/红包/彩带/星光、中奖烟花。
    /// </summary>
    public class FestiveBackground : FrameworkElement
    {
        private class Particle
        {
            public double X, Y, Vx, Vy, Size, Angle, Va, Alpha;
            public int Kind;
        }

        private class Spark
        {
            public double X, Y, Vx, Vy, Life, MaxLife;
            public Brush Brush;
        }

        private readonly Random _rand = new Random(); // 仅用于视觉动画，不参与抽奖
        private readonly List<Particle> _particles = new List<Particle>();
        private readonly List<Spark> _sparks = new List<Spark>();
        private readonly Pen _goldPen = new Pen(new SolidColorBrush(Color.FromArgb(220, 255, 208, 100)), 1.5);
        private readonly Pen _stringPen = new Pen(new SolidColorBrush(Color.FromArgb(210, 255, 205, 90)), 2);
        private readonly Brush _goldBrush = new SolidColorBrush(Color.FromArgb(235, 255, 208, 80));
        private readonly Brush _redBrush = new SolidColorBrush(Color.FromArgb(235, 232, 40, 45));
        private readonly Brush _ribbonBrush = new SolidColorBrush(Color.FromArgb(200, 255, 195, 65));

        private double _t;
        private DateTime _lastFrame = DateTime.MinValue;
        private bool _initialized;
        private double _cachedTextH;
        private FormattedText _ftRamBig, _ftYear, _ftZodiac, _ftRamSmall, _ftLantern;

        /// <summary>自定义主题背景图（null=内置 2027 羊年主题）；按 Cover 规则铺满任意分辨率，不拉伸不变形</summary>
        public static readonly DependencyProperty BackgroundImageProperty =
            DependencyProperty.Register(nameof(BackgroundImage), typeof(ImageSource), typeof(FestiveBackground),
                new PropertyMetadata(null, (d, e) => ((FestiveBackground)d).InvalidateVisual()));

        /// <summary>自定义背景上的深红遮罩强度（0~0.85），保证金色文字清晰可读</summary>
        public static readonly DependencyProperty CustomDimProperty =
            DependencyProperty.Register(nameof(CustomDim), typeof(double), typeof(FestiveBackground),
                new PropertyMetadata(0.28, (d, e) => ((FestiveBackground)d).InvalidateVisual()));

        public ImageSource BackgroundImage
        {
            get { return (ImageSource)GetValue(BackgroundImageProperty); }
            set { SetValue(BackgroundImageProperty, value); }
        }

        public double CustomDim
        {
            get { return (double)GetValue(CustomDimProperty); }
            set { SetValue(CustomDimProperty, value); }
        }

        /// <summary>喜庆动画背景开关（支持绑定系统设置）</summary>
        public static readonly DependencyProperty AnimationEnabledProperty =
            DependencyProperty.Register(nameof(AnimationEnabled), typeof(bool), typeof(FestiveBackground),
                new PropertyMetadata(true, (d, e) => ((FestiveBackground)d).InvalidateVisual()));

        /// <summary>动画粒子数量（支持绑定系统设置）</summary>
        public static readonly DependencyProperty ParticleCountProperty =
            DependencyProperty.Register(nameof(ParticleCount), typeof(int), typeof(FestiveBackground),
                new PropertyMetadata(55, (d, e) => ((FestiveBackground)d).InvalidateVisual()));

        public bool AnimationEnabled
        {
            get { return (bool)GetValue(AnimationEnabledProperty); }
            set { SetValue(AnimationEnabledProperty, value); }
        }

        public int ParticleCount
        {
            get { return (int)GetValue(ParticleCountProperty); }
            set { SetValue(ParticleCountProperty, value); }
        }

        public FestiveBackground()
        {
            IsHitTestVisible = false;
            Loaded += (s, e) => CompositionTarget.Rendering += OnRendering;
            Unloaded += (s, e) => CompositionTarget.Rendering -= OnRendering;
        }

        public void Burst()
        {
            if (!AnimationEnabled) return;
            double w = Math.Max(400, ActualWidth), h = Math.Max(300, ActualHeight);
            for (int b = 0; b < 3; b++)
            {
                double cx = w * (0.2 + _rand.NextDouble() * 0.6);
                double cy = h * (0.12 + _rand.NextDouble() * 0.45);
                Brush brush = b % 2 == 0
                    ? new SolidColorBrush(Color.FromArgb(255, 255, 220, 100))
                    : new SolidColorBrush(Color.FromArgb(255, 255, 120, 90));
                for (int i = 0; i < 38; i++)
                {
                    double a = _rand.NextDouble() * Math.PI * 2;
                    double sp = 2 + _rand.NextDouble() * 5;
                    _sparks.Add(new Spark { X = cx, Y = cy, Vx = Math.Cos(a) * sp, Vy = Math.Sin(a) * sp,
                        Life = 38 + _rand.Next(25), MaxLife = 60, Brush = brush });
                }
            }
        }

        private Particle NewParticle(bool randomY)
        {
            double w = Math.Max(400, ActualWidth), h = Math.Max(300, ActualHeight);
            return new Particle
            {
                X = _rand.NextDouble() * w,
                Y = randomY ? _rand.NextDouble() * h : -30 - _rand.NextDouble() * 100,
                Vx = (_rand.NextDouble() - 0.5) * 1.1,
                Vy = 0.6 + _rand.NextDouble() * 1.5,
                Size = 7 + _rand.NextDouble() * 10,
                Angle = _rand.NextDouble() * 360,
                Va = (_rand.NextDouble() - 0.5) * 4,
                Kind = _rand.Next(7),
                Alpha = 0.45 + _rand.NextDouble() * 0.5
            };
        }

        private void OnRendering(object sender, EventArgs e)
        {
            if (!AnimationEnabled || ActualWidth < 10 || ActualHeight < 10) return;
            var now = DateTime.Now;
            if ((now - _lastFrame).TotalMilliseconds < 33) return;
            _lastFrame = now;
            _t += 0.033;

            double w = ActualWidth, h = ActualHeight;
            if (!_initialized)
            {
                for (int i = 0; i < Math.Max(0, Math.Min(150, ParticleCount)); i++)
                    _particles.Add(NewParticle(true));
                _initialized = true;
            }
            while (_particles.Count > Math.Max(0, Math.Min(150, ParticleCount))) _particles.RemoveAt(_particles.Count - 1);
            while (_particles.Count < Math.Max(0, Math.Min(150, ParticleCount))) _particles.Add(NewParticle(true));

            foreach (var p in _particles)
            {
                p.X += p.Vx + Math.Sin(_t * 1.4 + p.Y * 0.01) * 0.5;
                p.Y += p.Vy;
                p.Angle += p.Va;
                if (p.Y > h + 40 || p.X < -60 || p.X > w + 60)
                {
                    var np = NewParticle(false);
                    p.X = np.X; p.Y = np.Y; p.Vx = np.Vx; p.Vy = np.Vy;
                    p.Size = np.Size; p.Angle = np.Angle; p.Va = np.Va; p.Kind = np.Kind; p.Alpha = np.Alpha;
                }
            }
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                var s = _sparks[i];
                s.X += s.Vx; s.Y += s.Vy;
                s.Vx *= 0.98; s.Vy = s.Vy * 0.98 + 0.06;
                s.Life--;
                if (s.Life <= 0) _sparks.RemoveAt(i);
            }
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            if (w < 10 || h < 10) return;

            var custom = BackgroundImage;
            if (custom != null && custom.Width > 0 && custom.Height > 0)
            {
                // Cover 铺满：按较大缩放比居中裁切，任意屏幕比例均无缝无黑边、不拉伸变形
                double scale = Math.Max(w / custom.Width, h / custom.Height);
                double dw = custom.Width * scale, dh = custom.Height * scale;
                dc.DrawImage(custom, new Rect((w - dw) / 2, (h - dh) / 2, dw, dh));

                double dim = Math.Max(0, Math.Min(0.85, CustomDim));
                if (dim > 0.001)
                    dc.DrawRectangle(new SolidColorBrush(Colors.FromArgb((byte)(255 * dim), 118, 0, 16)),
                        null, new Rect(0, 0, w, h));
                // 底部金色暗角，保证状态条与标题可读
                dc.DrawRectangle(new LinearGradientBrush(Colors.FromArgb(0, 90, 0, 12),
                    Colors.FromArgb(150, 90, 0, 12), new Point(0, 0), new Point(0, 1)),
                    null, new Rect(0, h * 0.72, w, h * 0.28));
            }
            else
            {
                var bg = new LinearGradientBrush(Colors.FromArgb(255, 118, 0, 16), Colors.FromArgb(255, 186, 12, 36),
                    new Point(0, 0), new Point(0, 1));
                dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));

                var glow = new RadialGradientBrush(Colors.FromArgb(115, 255, 175, 70), Colors.FromArgb(0, 120, 0, 10))
                {
                    Center = new Point(0.5, 0.42),
                    GradientOrigin = new Point(0.5, 0.42),
                    RadiusX = 0.72, RadiusY = 0.72
                };
                dc.DrawRectangle(glow, null, new Rect(0, 0, w, h));

                var stripe = new Pen(new SolidColorBrush(Color.FromArgb(20, 255, 215, 130)), 2);
                for (int x = (int)(-h); x < w + h; x += 80)
                    dc.DrawLine(stripe, new Point(x + Math.Sin(_t * 0.5) * 16, h), new Point(x + h + Math.Sin(_t * 0.5) * 16, 0));

                DrawZodiacTheme(dc, w, h);
            }

            foreach (var p in _particles) DrawParticle(dc, p);

            int lanternCount = Math.Max(2, Math.Min(6, (int)(w / 260)));
            for (int i = 0; i < lanternCount; i++)
            {
                double x = w * (i + 0.5) / lanternCount;
                double sway = Math.Sin(_t * 1.15 + i * 1.3) * 12;
                DrawLantern(dc, x, 26 + (i % 2) * 18, sway);
            }

            foreach (var s in _sparks)
            {
                double a = Math.Max(0, s.Life / s.MaxLife);
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(255 * a), 255, 220, 120)), 2);
                dc.DrawLine(pen, new Point(s.X, s.Y), new Point(s.X - s.Vx * 2.2, s.Y - s.Vy * 2.2));
            }
        }

        private void EnsureTexts(double h)
        {
            if (h < 10) h = 600;
            if (Math.Abs(_cachedTextH - h) < 1 && _ftRamBig != null) return;
            _cachedTextH = h;
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            var kai = new Typeface("KaiTi");
            var gold = new SolidColorBrush(Color.FromArgb(255, 255, 214, 120));
            _ftRamBig = new FormattedText("羊", culture, FlowDirection.LeftToRight, kai, h * 0.30, gold, 1);
            _ftYear = new FormattedText("2027", culture, FlowDirection.LeftToRight,
                new Typeface("Georgia"), h * 0.055, gold, 1);
            _ftZodiac = new FormattedText("丁 未 羊 年", culture, FlowDirection.LeftToRight, kai, h * 0.032, gold, 1);
            _ftRamSmall = new FormattedText("羊", culture, FlowDirection.LeftToRight, kai, h * 0.055, gold, 1);
            _ftLantern = new FormattedText("羊", culture, FlowDirection.LeftToRight, kai, 14, _goldBrush, 1);
        }

        /// <summary>2027 丁未羊年主题暗纹：中央羊字水印、年份、双卷角纹章与祥云带</summary>
        private void DrawZodiacTheme(DrawingContext dc, double w, double h)
        {
            EnsureTexts(h);

            dc.PushOpacity(0.12);
            dc.DrawText(_ftRamBig, new Point((w - _ftRamBig.Width) / 2, h * 0.45));
            dc.Pop();

            dc.PushOpacity(0.30);
            dc.DrawText(_ftYear, new Point((w - _ftYear.Width) / 2, h * 0.75));
            dc.Pop();

            dc.PushOpacity(0.24);
            dc.DrawText(_ftZodiac, new Point((w - _ftZodiac.Width) / 2, h * 0.805));
            dc.Pop();

            double r = Math.Min(w, h) * 0.068;
            DrawRamMedallion(dc, w * 0.10, h * 0.74, r);
            DrawRamMedallion(dc, w * 0.90, h * 0.74, r);

            DrawCloudBand(dc, w, h * 0.24);
            DrawCloudBand(dc, w, h * 0.90);
        }

        private void DrawRamMedallion(DrawingContext dc, double cx, double cy, double r)
        {
            dc.PushOpacity(0.34);
            var ring = new Pen(new SolidColorBrush(Color.FromArgb(255, 255, 208, 100)), 2);
            dc.DrawEllipse(null, ring, new Point(cx, cy), r, r);
            dc.DrawEllipse(null, ring, new Point(cx, cy), r * 0.86, r * 0.86);
            DrawRamHorns(dc, cx, cy - r * 0.10, r * 0.66, Math.Max(2, r * 0.10));
            dc.Pop();

            dc.PushOpacity(0.44);
            dc.DrawText(_ftRamSmall, new Point(cx - _ftRamSmall.Width / 2, cy + r * 0.06));
            dc.Pop();
        }

        private void DrawRamHorns(DrawingContext dc, double cx, double cy, double r, double thickness)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(255, 255, 214, 120)), thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            for (int side = -1; side <= 1; side += 2)
            {
                var fig = new PathFigure { StartPoint = new Point(cx, cy - r * 0.05) };
                fig.Segments.Add(new BezierSegment(
                    new Point(cx + side * r * 0.45, cy - r * 0.72),
                    new Point(cx + side * r * 1.05, cy - r * 0.25),
                    new Point(cx + side * r * 0.62, cy + r * 0.06), true));
                fig.Segments.Add(new BezierSegment(
                    new Point(cx + side * r * 0.36, cy + r * 0.22),
                    new Point(cx + side * r * 0.38, cy - r * 0.28),
                    new Point(cx + side * r * 0.66, cy - r * 0.26), true));
                dc.DrawGeometry(null, pen, new PathGeometry(new[] { fig }));
            }
        }

        private void DrawCloudBand(DrawingContext dc, double w, double y)
        {
            dc.PushOpacity(0.13);
            var brush = new SolidColorBrush(Color.FromArgb(255, 255, 212, 110));
            var line = new Pen(new SolidColorBrush(Color.FromArgb(255, 255, 220, 130)), 1.5);
            for (double x = -60; x < w + 160; x += 165)
            {
                dc.DrawEllipse(brush, null, new Point(x, y), 36, 13);
                dc.DrawEllipse(brush, null, new Point(x + 30, y - 9), 26, 16);
                dc.DrawEllipse(brush, null, new Point(x + 62, y), 32, 12);
                dc.DrawLine(line, new Point(x - 28, y + 8), new Point(x + 92, y + 8));
            }
            dc.Pop();
        }

        private void DrawLantern(DrawingContext dc, double x, double rope, double sway)
        {
            double cx = x + sway, cy = rope + 26;
            dc.DrawLine(_stringPen, new Point(x, 0), new Point(cx, cy - 26));
            var body = new RadialGradientBrush(Colors.FromArgb(255, 245, 60, 50), Colors.FromArgb(255, 165, 8, 18))
            {
                Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.6, RadiusY = 0.6
            };
            dc.DrawEllipse(body, _goldPen, new Point(cx, cy), 20, 25);
            dc.DrawLine(_goldPen, new Point(cx - 23, cy - 25), new Point(cx + 23, cy - 25));
            dc.DrawLine(_goldPen, new Point(cx - 23, cy + 25), new Point(cx + 23, cy + 25));
            for (int k = -2; k <= 2; k++)
                dc.DrawLine(_goldPen, new Point(cx + k * 3, cy + 29), new Point(cx + k * 4 + sway * 0.15, cy + 49));

            EnsureTexts(ActualHeight);
            dc.DrawText(_ftLantern, new Point(cx - _ftLantern.Width / 2, cy - _ftLantern.Height / 2 - 2));
        }

        private void DrawParticle(DrawingContext dc, Particle p)
        {
            dc.PushTransform(new TranslateTransform(p.X, p.Y));
            dc.PushTransform(new RotateTransform(p.Angle));
            var alpha = (byte)(255 * p.Alpha);
            Brush gold = new SolidColorBrush(Color.FromArgb(alpha, 255, 208, 75));
            switch (p.Kind)
            {
                case 0:
                    dc.DrawEllipse(gold, null, new Point(0, 0), p.Size / 2, p.Size / 3);
                    dc.DrawRectangle(gold, null, new Rect(-p.Size * 0.28, -p.Size * 0.48, p.Size * 0.56, p.Size * 0.26));
                    break;
                case 1:
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(alpha, 255, 195, 65)), null,
                        new Rect(-p.Size * 0.16, -p.Size * 0.7, p.Size * 0.32, p.Size * 1.4));
                    break;
                case 2:
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(alpha, 232, 40, 45)), null,
                        new Rect(-p.Size * 0.42, -p.Size * 0.6, p.Size * 0.84, p.Size * 1.2));
                    dc.DrawRectangle(gold, null, new Rect(-p.Size * 0.42, -p.Size * 0.18, p.Size * 0.84, p.Size * 0.22));
                    break;
                case 3:
                    double r = p.Size * 0.55;
                    var star = new GeometryGroup();
                    star.Children.Add(new RectangleGeometry(new Rect(-r, -r * 0.16, r * 2, r * 0.32)));
                    star.Children.Add(new RectangleGeometry(new Rect(-r * 0.16, -r, r * 0.32, r * 2)));
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(alpha, 255, 238, 160)), null, star);
                    break;
                case 5:
                    {
                        // 金色祥云
                        var cb = new SolidColorBrush(Color.FromArgb(alpha, 255, 212, 110));
                        dc.DrawEllipse(cb, null, new Point(0, 0), p.Size * 0.46, p.Size * 0.22);
                        dc.DrawEllipse(cb, null, new Point(-p.Size * 0.26, -p.Size * 0.16), p.Size * 0.28, p.Size * 0.25);
                        dc.DrawEllipse(cb, null, new Point(p.Size * 0.26, -p.Size * 0.12), p.Size * 0.30, p.Size * 0.22);
                        break;
                    }
                case 6:
                    {
                        // 金色双卷羊角
                        var hornPen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, 255, 220, 120)),
                            Math.Max(1.4, p.Size * 0.13))
                        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                        double hr = p.Size * 0.48;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var fig = new PathFigure { StartPoint = new Point(0, -hr * 0.05) };
                            fig.Segments.Add(new BezierSegment(
                                new Point(side * hr * 0.45, -hr * 0.70),
                                new Point(side * hr * 1.00, -hr * 0.20),
                                new Point(side * hr * 0.60, hr * 0.08), true));
                            dc.DrawGeometry(null, hornPen, new PathGeometry(new[] { fig }));
                        }
                        break;
                    }
                default:
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, 230, 45, 45)), _goldPen,
                        new Point(0, 0), p.Size * 0.4, p.Size * 0.5);
                    break;
            }
            dc.Pop();
            dc.Pop();
        }
    }

    internal static class Colors
    {
        public static Color FromArgb(byte a, byte r, byte g, byte b) => Color.FromArgb(a, r, g, b);
    }
}
