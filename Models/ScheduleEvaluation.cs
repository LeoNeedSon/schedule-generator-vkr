using System.Collections.Generic;

namespace WebApplication.Models
{
    public class CriticalViolation
    {
        public string Type { get; set; }
        public string Description { get; set; }
        public int Week { get; set; }
        public int Day { get; set; }
        public int Pair { get; set; }
    }

    public class EvaluationResult
    {
        public int TotalScore { get; set; }
        public int TeacherConflicts { get; set; }
        public int AuditoriumConflicts { get; set; }
        public int NotPlacedLessons { get; set; }
        public List<CriticalViolation> CriticalViolations { get; set; } = new();
    }

    public class ScoredSchedule
    {
        public Schedule Schedule { get; set; }
        public int Score { get; set; }
        public int AttemptNumber { get; set; }
        public List<string> Violations { get; set; } = new();
        public List<string> CriticalViolations { get; set; } = new();
        public List<string> NotPlacedLessons { get; set; } = new();
        public List<UnplacedItem> UnplacedItems { get; set; } = new();
        public string Label => $"Вариант {AttemptNumber} — {Score} баллов";
    }

    public class UnplacedItem
    {
        public string Discipline { get; set; }
        public List<string> Groups { get; set; }
        public string Teacher { get; set; }
        public string LessonType { get; set; }
        public string Auditorium { get; set; }
        public string Reason { get; set; }
        public int WeeklyHours { get; set; }

        public string LessonText
        {
            get
            {
                var result = $"{Discipline}\n{LessonType}\n{Teacher}";
                if (!string.IsNullOrWhiteSpace(Auditorium))
                    result += $"\nауд.{Auditorium}";
                return result;
            }
        }

        public string GroupsDisplay => Groups != null ? string.Join(", ", Groups) : "";
    }

    public class MultiVariantResult
    {
        public List<ScoredSchedule> Variants { get; set; } = new();
        public List<string> Groups { get; set; } = new();
        public List<string> Teachers { get; set; } = new();
        public int Semester { get; set; }
    }
}
