// В файле где находится ScheduleData и ScheduleConfig

using System.Collections.Generic;
using WebApplication.Models.DbGenerated;

namespace WebApplication.Models
{
    public class ScheduleData
    {
        public List<Discipline> Disciplines { get; set; } = new List<Discipline>();
        public List<string> Teachers { get; set; } = new List<string>();
        public List<string> Groups { get; set; } = new List<string>();
    }

    public class ScheduleConfig
    {
        public int MaxLecturesPerDay { get; set; } = 6;
        public int MaxLecturesPerTeacherPerDay { get; set; } = 4;
        public int TotalDays { get; set; } = 12; // 2 недели по 6 дней
        public int PairsPerDay { get; set; } = 7;
        public int WeeksInSemester { get; set; } = 18; // 🔹 ДОБАВЛЯЕМ: 18 недель в семестре
    }
}