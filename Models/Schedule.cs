using System.Collections.Generic;

namespace WebApplication.Models
{
    public class Schedule
    {
        public Dictionary<string, List<List<string>>> GroupSchedules { get; set; } = new();
    }
    public class LinkedSchedules
    {
        public Schedule DaySchedule { get; set; } = new Schedule();
        public Schedule EveningSchedule { get; set; } = new Schedule();
        public List<string> NotPlacedLessons { get; set; } = new();
        public List<UnplacedItem> UnplacedItems { get; set; } = new();
    }
}