using System.Collections.Generic;
using System.Linq;

namespace WebApplication.Models
{
    public class ScheduleDisplayViewModel
    {
        // Основные расписания
        public Schedule DaySchedule { get; set; }
        public Schedule EveningSchedule { get; set; }

        // Отсортированные списки групп (как в Excel)
        public List<string> DayGroups { get; set; }
        public List<string> EveningGroups { get; set; }

        // Время пар (фиксированное)
        public string[] PairTimes { get; set; }

        // Дни недели (фиксированные для отображения)
        public string[] DaysOfWeek => new[]
        {
            "ПОНЕДЕЛЬНИК", "ВТОРНИК", "СРЕДА",
            "ЧЕТВЕРГ", "ПЯТНИЦА", "СУББОТА"
        };

        // Статистика (вычисляемые свойства)
        public int DayGroupsCount => DayGroups?.Count ?? 0;
        public int EveningGroupsCount => EveningGroups?.Count ?? 0;

        public int DayLessonsCount => DaySchedule?.GroupSchedules?
            .Sum(g => g.Value.Sum(day => day.Count(lesson => !string.IsNullOrEmpty(lesson)))) ?? 0;

        public int EveningLessonsCount => EveningSchedule?.GroupSchedules?
            .Sum(g => g.Value.Sum(day => day.Count(lesson => !string.IsNullOrEmpty(lesson)))) ?? 0;

        // Список всех преподавателей для переключения
        public List<string> AllTeachers { get; set; } = new();

        // Валидные пары "Дисциплина|Группа" для проверки конфликтов
        public HashSet<string> ValidDisciplineGroupPairs { get; set; } = new();

        // Неразмещённые элементы для боковой панели
        public List<UnplacedItem> UnplacedItems { get; set; } = new();
    }
}