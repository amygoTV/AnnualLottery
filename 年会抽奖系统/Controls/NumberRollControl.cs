using System;
using System.Windows;
using System.Windows.Media;
using AnnualLottery.ViewModels;

namespace AnnualLottery.Controls
{
    /// <summary>WPF 编号滚动显示：逐位固定、已固定位金色高亮</summary>
    public class NumberRollControl : FrameworkElement
    {
        private readonly Pen _border = new Pen(new SolidColorBrush(Color.FromArgb(255, 225, 165, 75)), 2);
        private readonly Pen _lockBorder = new Pen(new SolidColorBrush(Color.FromArgb(255, 255, 220, 90)), 3.2);

        public DrawViewModel ViewModel { get; set; }

        public NumberRollControl()
        {
            Loaded += (s, e) => CompositionTarget.Rendering += OnRendering;
            Unloaded += (s, e) => CompositionTarget.Rendering -= OnRendering;
        }

        private DateTime _last;
        private void OnRendering(object sender, EventArgs e)
        {
            var now = DateTime.Now;
            if ((now - _last).TotalMilliseconds < 45) return;
            _last = now;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var vm = ViewModel;
            if (vm == null || ActualWidth < 10) return;
            int digits = vm.IdDigits;
            double w = ActualWidth, h = ActualHeight;
            int gap = digits >= 8 ? 6 : (digits >= 6 ? 10 : 16);
            double boxW = Math.Min(112, (w - 80 - gap * (digits - 1)) / digits);
            double boxH = Math.Min(168, boxW * 1.45);
            if (boxH > h - 120) boxH = h - 120;
            double total = digits * boxW + (digits - 1) * gap;
            double startX = (w - total) / 2, startY = Math.Max(20, (h - boxH) / 2 - 30);

            var title = MakeText((vm.SelectedPrize != null ? vm.SelectedPrize.Name : "当前奖项") + " · 编号滚动",
                26, "Microsoft YaHei", Brushes.FromArgb(255, 255, 216, 122));
            dc.DrawText(title, new Point((w - title.Width) / 2, Math.Max(8, startY - 58)));

            for (int i = 0; i < digits; i++)
            {
                // 从个位（最右端）起逐位固定：LockedCount 表示右侧已锁定的位数
                bool locked = i >= digits - vm.LockedCount;
                var r = new Rect(startX + i * (boxW + gap), startY, boxW, boxH);
                var bg = new LinearGradientBrush(
                    locked ? Colors.FromArgb(255, 240, 70, 50) : Colors.FromArgb(235, 105, 5, 18),
                    locked ? Colors.FromArgb(255, 165, 10, 22) : Colors.FromArgb(235, 60, 0, 12),
                    new Point(0, 0), new Point(0, 1));
                dc.DrawGeometry(bg, locked ? _lockBorder : _border, new RectangleGeometry(r, 12, 12));

                string ch = i < vm.DigitDisplay.Length ? vm.DigitDisplay[i] : "0";
                var ft = MakeText(ch, Math.Min(96, boxH * 0.62), 36,
                    locked ? Brushes.FromArgb(255, 255, 225, 125) : Brushes.FromArgb(230, 255, 220, 150));
                dc.DrawText(ft, new Point(r.X + (boxW - ft.Width) / 2, r.Y + (boxH - ft.Height) / 2 - 4));
                if (locked)
                {
                    var tag = MakeText("已固定", 9, 12, Brushes.FromArgb(255, 255, 210, 110));
                    dc.DrawText(tag, new Point(r.X + (boxW - tag.Width) / 2, r.Bottom - 22));
                }
            }
            // 已固定右侧 LockedCount 位，下一个待固定位从右往左的索引恰为 LockedCount（0=个位）
            string nextName = DrawViewModel.DigitName(vm.LockedCount);
            string status = !vm.IsDrawing ? "按空格/回车开始滚动编号"
                : (vm.LockedCount == 0 ? "滚动中… 按空格/回车从个位开始固定"
                : (vm.LockedCount < digits ? string.Format("已固定 {0}/{1} 位 · 按空格/回车固定{2}", vm.LockedCount, digits, nextName)
                : "开奖完成！按空格/回车进入下一轮"));
            var st = MakeText(status, 16, 16, Brushes.FromArgb(255, 255, 228, 165));
            dc.DrawText(st, new Point((w - st.Width) / 2, startY + boxH + 26));
        }

        private static FormattedText MakeText(string s, double size, int fontExtra, Brush brush)
        {
            return MakeText(s, size, "Consolas", brush);
        }

        private static FormattedText MakeText(string s, double size, string fontFamily, Brush brush)
        {
            return new FormattedText(s ?? "", System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface(new FontFamily(fontFamily),
                    FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                size, brush, 1);
        }
    }

    internal static class Brushes
    {
        public static Brush FromArgb(byte a, byte r, byte g, byte b) => new SolidColorBrush(Color.FromArgb(a, r, g, b));
    }
}
