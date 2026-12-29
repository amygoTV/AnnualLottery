using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace AnnualLottery.ViewModels
{
    public class ViewModelBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(name);
            return true;
        }

        protected static void Info(string message)
        {
            System.Windows.MessageBox.Show(message, "年会抽奖系统", System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Information);
        }

        protected static void Warn(string message)
        {
            System.Windows.MessageBox.Show(message, "提示", System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Warning);
        }

        protected static bool Confirm(string message)
        {
            return System.Windows.MessageBox.Show(message, "二次确认",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) == System.Windows.MessageBoxResult.Yes;
        }
    }

    /// <summary>简洁命令实现，避免引入额外 MVVM 框架</summary>
    public class RelayCommand : ICommand
    {
        private readonly Action _execute;
        private readonly Func<bool> _canExecute;

        public RelayCommand(Action execute, Func<bool> canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        public event EventHandler CanExecuteChanged;

        public bool CanExecute(object parameter) { return _canExecute == null || _canExecute(); }
        public void Execute(object parameter) { _execute?.Invoke(); }
        public void RaiseCanExecuteChanged() { CanExecuteChanged?.Invoke(this, EventArgs.Empty); }
    }
}
