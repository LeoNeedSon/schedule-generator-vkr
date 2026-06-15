namespace WebApplication.Models
{
    public class SchedulePreviewRow
    {
        public int Id { get; set; }
        public string Discipline { get; set; }
        public string Group { get; set; }
        public string Teacher { get; set; }
        public int Hours { get; set; }
        public string Title { get; set; }
        public string Auditorium { get; set; }
        public string LessonType { get; set; }
        public int Semester { get; set; } = 1;
    }
}
