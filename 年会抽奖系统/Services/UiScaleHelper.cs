using System;
using System.Windows;

namespace AnnualLottery.Services
{
    /// <summary>
    /// 统一等比缩放辅助：所有窗口以固定设计尺寸布局，外层 Viewbox(Stretch=Uniform)
    /// 负责把设计画布等比映射到实际窗口；本类按屏幕工作区计算窗口尺寸，
    /// 确保不同分辨率下控件、字号、间距、滚动动画全部严格等比例缩放、不拉伸变形。
    /// </summary>
    public static class UiScaleHelper
    {
        /// <summary>抽奖大屏设计基准（16:9）</summary>
        public const double StageWidth = 1920;
        public const double StageHeight = 1080;

        /// <summary>设置中心设计基准</summary>
        public const double SettingsWidth = 1360;
        public const double SettingsHeight = 840;

        /// <summary>
        /// 计算等比缩放倍率：在设计宽高比不变的前提下，尽量填满可用区域。
        /// </summary>
        public static double ComputeScale(double availWidth, double availHeight,
            double designWidth, double designHeight, double maxFillRatio, double maxScale)
        {
            if (availWidth <= 0 || availHeight <= 0 || designWidth <= 0 || designHeight <= 0)
                return 1.0;
            double scale = Math.Min(availWidth * maxFillRatio / designWidth,
                                   availHeight * maxFillRatio / designHeight);
            if (scale > maxScale) scale = maxScale;
            if (scale < 0.35) scale = 0.35;
            return scale;
        }

        /// <summary>把窗口尺寸按当前主屏工作区等比适配到设计基准</summary>
        public static void FitWindow(Window window, double designWidth, double designHeight,
            double maxFillRatio, double maxScale)
        {
            var work = SystemParameters.WorkArea;
            double scale = ComputeScale(work.Width, work.Height, designWidth, designHeight, maxFillRatio, maxScale);
            window.Width = Math.Round(designWidth * scale);
            window.Height = Math.Round(designHeight * scale);
        }
    }
}
