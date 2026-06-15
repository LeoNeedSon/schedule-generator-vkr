namespace WebApplication.Models
{
    public class ScheduleSettings
    {
        public int MaxLecturesPerDay { get; set; } = 6;
        public int MaxLecturesPerTeacherPerDay { get; set; } = 4;

        public int TotalDays { get; set; } = 12; // 🔥 теперь по умолчанию 12
        public int PairsPerDay { get; set; } = 7;
    }
}
