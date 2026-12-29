using System;
using System.Windows;
using AnnualLottery.Services;

namespace AnnualLottery
{
    public partial class App : Application
    {
        public static LotteryAppContext Context { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (s, args) =>
            {
                MessageBox.Show("程序发生异常：" + args.Exception.Message, "年会抽奖系统 - 异常",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                try { Context?.Db.AddLog("程序异常", args.Exception.ToString()); } catch { }
                args.Handled = true;
            };
            try
            {
                Context = new LotteryAppContext();
            }
            catch (Exception ex)
            {
                MessageBox.Show("本地数据库初始化失败：" + ex.Message, "启动失败",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
        }
    }
}
