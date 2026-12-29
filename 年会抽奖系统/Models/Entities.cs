using System;
using System.ComponentModel;

namespace AnnualLottery.Models
{
    /// <summary>员工</summary>
    public class Employee : INotifyPropertyChanged
    {
        public int Id { get; set; }
        public string EmployeeNo { get; set; } = "";
        public string Name { get; set; } = "";
        public string Department { get; set; } = "";
        public bool IsActive { get; set; } = true;
        /// <summary>员工照片路径（照片墙模式使用，可为空）</summary>
        public string PhotoPath { get; set; } = "";
        public string CreatedAt { get; set; } = "";

        private bool _isSelected;
        /// <summary>员工管理页批量勾选标记（仅界面状态，不写入数据库）</summary>
        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    /// <summary>奖项</summary>
    public class Prize
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int Count { get; set; } = 1;
        /// <summary>奖项级别（数字越小级别越高）</summary>
        public int Level { get; set; } = 1;
        public int SortOrder { get; set; } = 0;
        public bool IsActive { get; set; } = true;
        /// <summary>该奖项是否允许重复中奖（默认 false，全局规则由 AllowRepeatWin 控制）</summary>
        public bool AllowRepeatWin { get; set; } = false;
        /// <summary>抽取轮次（同一奖项可分多轮抽完）</summary>
        public int Rounds { get; set; } = 1;
        /// <summary>奖品素材图片路径</summary>
        public string PrizeImagePath { get; set; } = "";
        /// <summary>白底抠图阈值（-1=自动；180~255 数值越大越保守，可在奖项编辑中实时预览调节）</summary>
        public int WhiteCutoutThreshold { get; set; } = -1;
        public string PrizeDescription { get; set; } = "";
        /// <summary>中奖照片归档目录（留空则自动创建 数据目录/中奖照片/奖项名）</summary>
        public string PhotoFolder { get; set; } = "";
        /// <summary>该奖项使用的抽奖方式（0=照片墙，1=编号滚动，2=名单滚动）</summary>
        public int DrawMode { get; set; } = 0;
        /// <summary>抽奖方式是否跟随系统「默认抽奖方式」（默认 true，保证全局设置即时生效）</summary>
        public bool DrawModeFollowGlobal { get; set; } = true;
        /// <summary>该奖项使用的照片墙滚动模式（-1=跟随全局默认，0=横向单排，1=纵向单列，2=中央轮播，3=漂浮，4=球面，5=环形，6=隧道，7=翻转，8=弹幕）</summary>
        public int PhotoScrollMode { get; set; } = -1;
        /// <summary>该奖项每次点击/按键抽取的人数（1~20）</summary>
        public int BatchCount { get; set; } = 1;
        /// <summary>该奖项编号滚动模式下的工号位数（1~10）</summary>
        public int IdDigits { get; set; } = 4;
        /// <summary>工号位数是否跟随系统设置（默认 true，保证系统设置中的工号位数即时生效）</summary>
        public bool IdDigitsFollowGlobal { get; set; } = true;
        /// <summary>展示用：工号位数（跟随全局时显示文字，便于在奖项表中识别）</summary>
        public string IdDigitsText { get { return IdDigitsFollowGlobal ? "跟随全局" : IdDigits.ToString(); } }
        /// <summary>展示用：抽奖方式名称</summary>
        public string DrawModeText
        {
            get
            {
                if (DrawModeFollowGlobal) return "跟随全局";
                return DrawMode == 1 ? "编号滚动" : (DrawMode == 2 ? "名单滚动" : "照片墙");
            }
        }
        /// <summary>展示用：照片墙滚动模式名称</summary>
        public string ScrollModeText
        {
            get
            {
                switch (PhotoScrollMode)
                {
                    case -1: return "跟随全局";
                    case 1: return "纵向";
                    case 2: return "波浪";
                    case 3: return "漂浮";
                    case 4: return "球面";
                    case 5: return "环形";
                    case 6: return "隧道";
                    case 7: return "翻转";
                    case 8: return "弹幕";
                    default: return "横向";
                }
            }
        }
    }

    /// <summary>中奖/抽奖记录（状态：中奖、弃奖、已重抽）</summary>
    public class DrawRecord
    {
        public int Id { get; set; }
        public int PrizeId { get; set; }
        public string PrizeName { get; set; } = "";
        public int EmployeeId { get; set; }
        public string EmployeeNo { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Department { get; set; } = "";
        public string DrawTime { get; set; } = "";
        public int Round { get; set; } = 1;
        public string Status { get; set; } = DrawStatus.Won;
        public string Mode { get; set; } = "大屏滚动";
        public string PhotoPath { get; set; } = "";
        public string Note { get; set; } = "";
    }

    public static class DrawStatus
    {
        public const string Won = "中奖";
        public const string Forfeited = "弃奖";
        public const string Redrawn = "已重抽";
    }

    /// <summary>系统设置键值对</summary>
    public class AppSetting
    {
        public string Key { get; set; } = "";
        public string Value { get; set; } = "";
    }

    /// <summary>操作日志</summary>
    public class OperationLog
    {
        public int Id { get; set; }
        public string Action { get; set; } = "";
        public string Detail { get; set; } = "";
        public string CreatedAt { get; set; } = "";
    }

    /// <summary>抽奖方式</summary>
    public enum DrawMode
    {
        PhotoWall = 0,
        NumberRoll = 1,
        ListRoll = 2
    }

    /// <summary>照片墙滚动模式</summary>
    public enum PhotoScrollMode
    {
        /// <summary>横向单排滚动</summary>
        Horizontal = 0,
        /// <summary>纵向单列滚动</summary>
        Vertical = 1,
        /// <summary>中央轮播（屏幕中间单独窗口逐位展示人员信息）</summary>
        Wave = 2,
        /// <summary>随机漂浮</summary>
        Floating = 3,
        /// <summary>球面环绕（3D 球体旋转）</summary>
        Sphere = 4,
        /// <summary>环形旋转</summary>
        Ring = 5,
        /// <summary>隧道推进</summary>
        Tunnel = 6,
        /// <summary>翻转矩阵</summary>
        Flip = 7,
        /// <summary>弹幕飞入</summary>
        Danmaku = 8
    }

    /// <summary>编号来源</summary>
    public enum NumberPoolSource
    {
        Generated = 0,
        FromEmployees = 1
    }
}
