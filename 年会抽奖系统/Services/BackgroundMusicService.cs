using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace AnnualLottery.Services
{
    /// <summary>背景音乐服务：自动扫描程序目录「背景音乐」文件夹，可选启用、循环播放</summary>
    public class BackgroundMusicService
    {
        private static readonly string[] AudioExts = { ".mp3", ".wav", ".wma", ".m4a", ".aac" };
        private readonly MediaPlayer _player = new MediaPlayer();
        private readonly LotteryAppContext _app;
        private int _index = -1;

        public string MusicDirectory { get; }
        public ObservableCollection<string> Playlist { get; } = new ObservableCollection<string>();
        public bool Enabled { get; private set; }
        public double Volume { get; private set; } = 0.5;
        public string CurrentTrack { get; private set; } = "";
        public string Status { get; private set; } = "未启用";

        public BackgroundMusicService(LotteryAppContext app)
        {
            _app = app;
            MusicDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "背景音乐");
            Directory.CreateDirectory(MusicDirectory);
            _player.MediaEnded += (s, e) =>
            {
                if (Enabled) Next();
            };
            _player.MediaFailed += (s, e) =>
            {
                _app.Db.AddLog("背景音乐异常", (CurrentTrack ?? "") + " " + e.ErrorException?.Message);
                if (Enabled && Playlist.Count > 1) Next();
            };
            RefreshPlaylist();
            Enabled = app.Settings.MusicEnabled;
            Volume = app.Settings.MusicVolume;
            _player.Volume = Volume;
        }

        public void RefreshPlaylist()
        {
            Playlist.Clear();
            if (!Directory.Exists(MusicDirectory)) return;
            var files = Directory.GetFiles(MusicDirectory, "*.*", SearchOption.AllDirectories)
                .Where(f => AudioExts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => f).ToList();
            foreach (var f in files) Playlist.Add(f);
            _index = -1;
            Status = Playlist.Count == 0 ? "「背景音乐」文件夹暂无音频文件" : ("已加载 " + Playlist.Count + " 首音乐");
        }

        public void ApplySettings(bool enabled, double volume)
        {
            Enabled = enabled;
            Volume = Math.Max(0, Math.Min(1, volume));
            _player.Volume = Volume;
            if (Enabled) Play();
            else { _player.Pause(); Status = "已关闭（音乐已加载，可随时启用）"; }
            _app.Db.AddLog("背景音乐设置", enabled ? ("启用，音量 " + Volume.ToString("0%")) : "关闭");
        }

        public void Play()
        {
            if (Playlist.Count == 0) { Status = "「背景音乐」文件夹暂无音频文件"; return; }
            if (_index < 0 || _index >= Playlist.Count) LoadAt(0);
            if (CurrentTrack == Playlist[_index] && _player.Source != null)
                _player.Play();
            else LoadAt(_index);
            Status = "播放中：" + Path.GetFileName(CurrentTrack);
        }

        public void Pause()
        {
            _player.Pause();
            Status = "已暂停";
        }

        public void Toggle()
        {
            if (Enabled) ApplySettings(false, Volume);
            else ApplySettings(true, Volume);
        }

        private void Next()
        {
            if (Playlist.Count == 0) return;
            LoadAt((_index + 1) % Playlist.Count);
            if (Enabled) _player.Play();
        }

        private void LoadAt(int index)
        {
            if (Playlist.Count == 0) return;
            _index = index % Playlist.Count;
            CurrentTrack = Playlist[_index];
            try
            {
                _player.Close();
                _player.Open(new Uri(CurrentTrack, UriKind.Absolute));
                _player.Volume = Volume;
            }
            catch (Exception ex)
            {
                _app.Db.AddLog("背景音乐加载失败", CurrentTrack + " " + ex.Message);
            }
        }
    }
}
