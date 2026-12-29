using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnnualLottery.Services
{
    /// <summary>
    /// 自动抠除白底奖品图的白色背景（保守策略，优先保护白色商品主体）：
    /// 1) 从四边像素自适应估计背景白度，避免固定阈值误伤浅灰/纯白商品；
    /// 2) 仅从四边 flood fill 与边缘连通的近白区域，且遇到明显灰度下降的轮廓线即停止，
    ///    防止白色耳机盒、白色家电等主体与白底相连时被整块抠透；
    /// 3) 若检测到前景被过度抠除（过抠保护），自动切换到更严格阈值重试；
    /// 4) 边缘只做 1 像素轻度羽化，不反推前景色，避免产生黑边或白色碎片。
    /// </summary>
    public static class WhiteBackgroundRemover
    {
        private const int FeatherRadius = 1;

        /// <summary>
        /// 抠除白底。threshold &lt; 0 时采用自动自适应阈值；
        /// threshold 为 180~255 时按用户指定阈值（数值越大越保守、保留更多白色主体）。
        /// </summary>
        public static BitmapSource Remove(BitmapSource source, int threshold = -1)
        {
            if (source == null) return null;

            BitmapSource bgra = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            if (w <= 0 || h <= 0) return source;

            int stride = w * 4;
            var original = new byte[stride * h];
            bgra.CopyPixels(original, stride, 0);
            int total = w * h;

            // 手动模式：严格按用户预览确认的阈值处理，不做自动收紧，保证预览与大屏一致
            Threshold[] attempts;
            if (threshold >= 0)
            {
                int t = Clamp(threshold, 120, 255);
                attempts = new[] { new Threshold(t, 14) };
            }
            else
            {
                int bgLevel = EstimateBackgroundLevel(original, w, h);
                // 第 1 轮：自适应阈值；第 2 轮：过抠时收紧阈值，保住白色主体
                attempts = new[]
                {
                    new Threshold(Clamp(bgLevel - 10, 235, 252), 14),
                    new Threshold(Clamp(bgLevel - 3, 242, 254), 8)
                };
            }

            byte[] pixels = null;
            bool[] bg = null;
            double fgRatio = 1;

            foreach (var th in attempts)
            {
                pixels = (byte[])original.Clone();
                bg = FloodBackground(pixels, w, h, th.Min, th.Chroma);
                int bgCount = 0;
                for (int i = 0; i < total; i++) if (bg[i]) bgCount++;
                fgRatio = 1.0 - (double)bgCount / total;
                // 自动模式下前景几乎被抠光才收紧重试；手动模式只跑一轮
                if (threshold >= 0 || fgRatio >= 0.03) break;
            }

            // 背景像素完全透明
            for (int i = 0; i < total; i++)
                if (bg[i]) pixels[i * 4 + 3] = 0;

            // 距背景 1 像素的轻量羽化：只降 alpha，不反推前景色，避免黑边与碎片
            var dist = new byte[total];
            for (int i = 0; i < total; i++) dist[i] = bg[i] ? (byte)0 : byte.MaxValue;
            var queue = new int[total];
            int head = 0, tail = 0;
            for (int i = 0; i < total; i++) if (bg[i]) queue[tail++] = i;
            while (head < tail)
            {
                int idx = queue[head++];
                if (dist[idx] >= FeatherRadius) continue;
                int x = idx % w, y = idx / w;
                void Relax(int n)
                {
                    if (dist[n] > dist[idx] + 1)
                    {
                        dist[n] = (byte)(dist[idx] + 1);
                        queue[tail++] = n;
                    }
                }
                if (x > 0) Relax(idx - 1);
                if (x < w - 1) Relax(idx + 1);
                if (y > 0) Relax(idx - w);
                if (y < h - 1) Relax(idx + w);
            }

            for (int idx = 0; idx < total; idx++)
            {
                if (dist[idx] != 1) continue;
                int p = idx * 4;
                byte b = pixels[p], g = pixels[p + 1], r = pixels[p + 2];
                int min = Math.Min(r, Math.Min(g, b));
                int max = Math.Max(r, Math.Max(g, b));
                if (min < 205 || max - min > 35) continue;
                // 越接近纯白越透明，浅灰轮廓/主体保持不透明
                double t = Clamp((255.0 - min) / 50.0, 0.45, 1.0);
                pixels[p + 3] = ToByte(pixels[p + 3] * t);
            }

            // 自动裁掉四周透明留白，保留少量边距防止切到主体
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (pixels[(y * w + x) * 4 + 3] <= 8) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }

            if (maxX < 0)
            {
                var full = BitmapSource.Create(w, h, bgra.DpiX, bgra.DpiY, PixelFormats.Bgra32, null, pixels, stride);
                full.Freeze();
                return full;
            }

            int pad = Math.Max(3, Math.Min(w, h) / 40);
            minX = Math.Max(0, minX - pad);
            minY = Math.Max(0, minY - pad);
            maxX = Math.Min(w - 1, maxX + pad);
            maxY = Math.Min(h - 1, maxY + pad);

            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            int cstride = cw * 4;
            var cropped = new byte[cstride * ch];
            for (int y = 0; y < ch; y++)
                Array.Copy(pixels, ((minY + y) * w + minX) * 4, cropped, y * cstride, cstride);

            var result = BitmapSource.Create(cw, ch, bgra.DpiX, bgra.DpiY, PixelFormats.Bgra32, null, cropped, cstride);
            result.Freeze();
            return result;
        }

        private readonly struct Threshold
        {
            public readonly int Min;
            public readonly int Chroma;
            public Threshold(int min, int chroma) { Min = min; Chroma = chroma; }
        }

        /// <summary>从四边最外 3 圈不透明像素估计背景白度（取 min 通道中位数）</summary>
        private static int EstimateBackgroundLevel(byte[] pixels, int w, int h)
        {
            var samples = new System.Collections.Generic.List<int>();
            int band = Math.Max(1, Math.Min(3, Math.Min(w, h) / 10));
            void Add(int idx)
            {
                int p = idx * 4;
                if (pixels[p + 3] < 200) return;
                byte b = pixels[p], g = pixels[p + 1], r = pixels[p + 2];
                int max = Math.Max(r, Math.Max(g, b));
                int min = Math.Min(r, Math.Min(g, b));
                if (max - min <= 25) samples.Add(min);
            }
            for (int y = 0; y < h; y += Math.Max(1, h / 64))
                for (int k = 0; k < band; k++) { Add(y * w + k); Add(y * w + w - 1 - k); }
            for (int x = 0; x < w; x += Math.Max(1, w / 64))
                for (int k = 0; k < band; k++) { Add(k * w + x); Add((h - 1 - k) * w + x); }

            if (samples.Count == 0) return 255;
            samples.Sort();
            return samples[samples.Count / 2];
        }

        /// <summary>四边连通白底洪泛；遇到明显灰度下降的轮廓线即停止，不渗入商品主体</summary>
        private static bool[] FloodBackground(byte[] pixels, int w, int h, int bgMin, int bgChroma)
        {
            int total = w * h;
            var bg = new bool[total];
            var queue = new int[total];
            int head = 0, tail = 0;

            bool IsBg(int idx)
            {
                int p = idx * 4;
                if (pixels[p + 3] < 200) return false;
                byte b = pixels[p], g = pixels[p + 1], r = pixels[p + 2];
                int min = Math.Min(r, Math.Min(g, b));
                int max = Math.Max(r, Math.Max(g, b));
                return min >= bgMin && (max - min) <= bgChroma;
            }

            void TrySeed(int idx)
            {
                if (bg[idx]) return;
                if (IsBg(idx)) { bg[idx] = true; queue[tail++] = idx; }
            }

            void TryExpand(int idx, int fromIdx)
            {
                if (bg[idx]) return;
                if (!IsBg(idx)) return;
                // 轮廓屏障：从当前背景像素进入目标像素时亮度明显下降，说明碰到商品描边/阴影，停止扩散
                int pFrom = fromIdx * 4, pTo = idx * 4;
                int fromMin = Math.Min(pixels[pFrom], Math.Min(pixels[pFrom + 1], pixels[pFrom + 2]));
                int toMin = Math.Min(pixels[pTo], Math.Min(pixels[pTo + 1], pixels[pTo + 2]));
                if (fromMin - toMin > 18) return;
                bg[idx] = true;
                queue[tail++] = idx;
            }

            for (int x = 0; x < w; x++) { TrySeed(x); TrySeed((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { TrySeed(y * w); TrySeed(y * w + w - 1); }

            while (head < tail)
            {
                int idx = queue[head++];
                int x = idx % w, y = idx / w;
                if (x > 0) TryExpand(idx - 1, idx);
                if (x < w - 1) TryExpand(idx + 1, idx);
                if (y > 0) TryExpand(idx - w, idx);
                if (y < h - 1) TryExpand(idx + w, idx);
            }
            return bg;
        }

        private static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }
        private static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        private static byte ToByte(double v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)Math.Round(v);
        }
    }
}
