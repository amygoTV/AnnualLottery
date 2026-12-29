using System;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AnnualLottery.Models;
using AnnualLottery.Services;

namespace AnnualLottery.Views
{
    public partial class PrizeEditWindow : Window
    {
        public Prize Prize { get; }

        private BitmapSource _sourceImage;
        private readonly DispatcherTimer _previewTimer;

        public PrizeEditWindow(Prize source)
        {
            InitializeComponent();
            UiScaleHelper.FitWindow(this, 580, 1120, 0.85, 1.4);
            _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            _previewTimer.Tick += (s, e) =>
            {
                _previewTimer.Stop();
                UpdateCutoutPreview();
            };

            // 直接持有调用方传入的对象引用，确保「确定」写回的结果能被 ViewModel 持久化
            Prize = source ?? new Prize();
            TxtName.Text = Prize.Name;
            TxtCount.Text = Prize.Count.ToString();
            TxtBatch.Text = Prize.BatchCount.ToString();
            TxtLevel.Text = Prize.Level.ToString();
            TxtRounds.Text = Prize.Rounds.ToString();
            // 第 0 项为「跟随全局（系统设置）」，其余依次为照片墙/编号滚动/名单滚动
            CboDrawMode.SelectedIndex = Prize.DrawModeFollowGlobal
                ? 0
                : (Prize.DrawMode >= 0 && Prize.DrawMode <= 2 ? Prize.DrawMode + 1 : 1);
            // 下拉第 0 项为「跟随全局」(内部值 -1)，其余依次为横向/纵向/波浪/漂浮/球面/环形/隧道/翻转/弹幕
            CboScrollMode.SelectedIndex = Prize.PhotoScrollMode < 0 ? 0 : Math.Min(9, Prize.PhotoScrollMode + 1);
            ChkDigitsFollowGlobal.IsChecked = Prize.IdDigitsFollowGlobal;
            TxtDigits.IsEnabled = !Prize.IdDigitsFollowGlobal;
            TxtDigits.Text = Prize.IdDigits.ToString();
            ChkActive.IsChecked = Prize.IsActive;
            ChkRepeat.IsChecked = Prize.AllowRepeatWin;
            TxtDesc.Text = Prize.PrizeDescription;
            TxtPrizeImage.Text = Prize.PrizeImagePath;
            TxtPhotoFolder.Text = Prize.PhotoFolder;

            bool auto = Prize.WhiteCutoutThreshold < 0;
            ChkAutoCutout.IsChecked = auto;
            SldCutout.IsEnabled = !auto;
            SldCutout.Value = auto
                ? 245
                : Math.Max(180, Math.Min(255, Prize.WhiteCutoutThreshold));
            UpdateCutoutValueText();
            TxtPrizeImage.TextChanged += (s, e) => LoadPreviewImage();
            LoadPreviewImage();
        }

        /// <summary>载入奖品原图并触发抠图预览（大图先等比缩放到预览尺寸，避免拖动滑块卡顿）</summary>
        private void LoadPreviewImage()
        {
            string path = (TxtPrizeImage.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(path))
            {
                _sourceImage = null;
                ImgOriginal.Source = null;
                ImgCutout.Source = null;
                return;
            }
            if (!Path.IsPathRooted(path)) path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);
            if (!File.Exists(path))
            {
                _sourceImage = null;
                ImgOriginal.Source = null;
                ImgCutout.Source = null;
                return;
            }
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(path, UriKind.Absolute);
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.EndInit();
                bi.Freeze();
                const double maxSide = 480;
                if (bi.PixelWidth > maxSide || bi.PixelHeight > maxSide)
                {
                    double scale = maxSide / Math.Max(bi.PixelWidth, bi.PixelHeight);
                    var small = new TransformedBitmap(bi, new ScaleTransform(scale, scale));
                    small.Freeze();
                    _sourceImage = small;
                }
                else _sourceImage = bi;
                ImgOriginal.Source = _sourceImage;
                ScheduleCutoutPreview();
            }
            catch
            {
                _sourceImage = null;
                ImgOriginal.Source = null;
                ImgCutout.Source = null;
            }
        }

        private void ScheduleCutoutPreview()
        {
            if (_previewTimer == null) return;
            _previewTimer.Stop();
            _previewTimer.Start();
        }

        private void UpdateCutoutValueText()
        {
            TxtCutoutValue.Text = ChkAutoCutout.IsChecked == true
                ? "自动"
                : string.Format("阈值 {0}", (int)Math.Round(SldCutout.Value));
        }

        private void UpdateCutoutPreview()
        {
            if (_sourceImage == null)
            {
                ImgCutout.Source = null;
                return;
            }
            int threshold = ChkAutoCutout.IsChecked == true ? -1 : (int)Math.Round(SldCutout.Value);
            try
            {
                ImgCutout.Source = WhiteBackgroundRemover.Remove(_sourceImage, threshold);
            }
            catch { ImgCutout.Source = _sourceImage; }
        }

        private void DigitsFollowChanged(object sender, RoutedEventArgs e)
        {
            if (TxtDigits == null) return;
            TxtDigits.IsEnabled = ChkDigitsFollowGlobal?.IsChecked != true;
        }

        private void AutoCutoutChanged(object sender, RoutedEventArgs e)
        {
            if (SldCutout == null || TxtCutoutValue == null) return;
            SldCutout.IsEnabled = ChkAutoCutout.IsChecked != true;
            UpdateCutoutValueText();
            ScheduleCutoutPreview();
        }

        private void CutoutChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (SldCutout == null || TxtCutoutValue == null) return;
            UpdateCutoutValueText();
            ScheduleCutoutPreview();
        }

        private void BrowsePrizeImage(object sender, RoutedEventArgs e)
        {
            using (var d = new OpenFileDialog { Filter = "图片|*.jpg;*.jpeg;*.png;*.bmp;*.gif" })
                if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) TxtPrizeImage.Text = d.FileName;
        }

        private void OK(object sender, RoutedEventArgs e)
        {
            int count, level, rounds, batch, digits;
            string name = TxtName.Text.Trim();
            if (string.IsNullOrEmpty(name)) { System.Windows.MessageBox.Show("奖项名称不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!int.TryParse(TxtCount.Text, out count) || count < 1)
            { System.Windows.MessageBox.Show("抽取总人数必须为大于 0 的整数。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!int.TryParse(TxtBatch.Text, out batch) || batch < 1 || batch > 20)
            { System.Windows.MessageBox.Show("每次抽取人数须为 1~20 的整数。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!int.TryParse(TxtLevel.Text, out level) || level < 1) level = 1;
            if (!int.TryParse(TxtRounds.Text, out rounds) || rounds < 1) rounds = 1;
            if (!int.TryParse(TxtDigits.Text, out digits) || digits < 1 || digits > 10) digits = 4;
            Prize.Name = name;
            Prize.Count = count;
            Prize.BatchCount = batch;
            Prize.Level = level;
            Prize.Rounds = rounds;
            Prize.DrawModeFollowGlobal = CboDrawMode.SelectedIndex <= 0;
            Prize.DrawMode = Prize.DrawModeFollowGlobal
                ? 0
                : Math.Max(0, Math.Min(2, CboDrawMode.SelectedIndex - 1));
            Prize.PhotoScrollMode = CboScrollMode.SelectedIndex <= 0 ? -1 : CboScrollMode.SelectedIndex - 1;
            Prize.IdDigitsFollowGlobal = ChkDigitsFollowGlobal.IsChecked == true;
            Prize.IdDigits = digits;
            Prize.IsActive = ChkActive.IsChecked == true;
            Prize.AllowRepeatWin = ChkRepeat.IsChecked == true;
            Prize.PrizeDescription = TxtDesc.Text.Trim();
            Prize.PrizeImagePath = TxtPrizeImage.Text.Trim();
            Prize.WhiteCutoutThreshold = ChkAutoCutout.IsChecked == true ? -1 : (int)Math.Round(SldCutout.Value);
            Prize.PhotoFolder = TxtPhotoFolder.Text.Trim();
            DialogResult = true;
            Close();
        }

        private void Cancel(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
