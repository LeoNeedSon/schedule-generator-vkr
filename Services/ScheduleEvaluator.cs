using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using WebApplication.Models;

namespace WebApplication.Services
{
    public class ScheduleEvaluator
    {
        private readonly ILogger<ScheduleEvaluator> _logger;

        public ScheduleEvaluator(ILogger<ScheduleEvaluator> logger)
        {
            _logger = logger;
        }

        public EvaluationResult Evaluate(LinkedSchedules schedules, ScheduleConfig config)
        {
            var result = new EvaluationResult();

            var teacherSlots = new Dictionary<string, HashSet<(int week, int day, int pair)>>();
            var auditoriumSlots = new Dictionary<string, HashSet<(int week, int day, int pair)>>();

            int totalDays = config.TotalDays;

            foreach (var groupSchedules in new[] { schedules.DaySchedule.GroupSchedules, schedules.EveningSchedule.GroupSchedules })
            {
                foreach (var kvp in groupSchedules)
                {
                    var groupName = kvp.Key;
                    var data = kvp.Value;

                    for (int dayIdx = 0; dayIdx < data.Count && dayIdx < totalDays; dayIdx++)
                    {
                        int week = dayIdx / 6;
                        int dayInWeek = dayIdx % 6;

                        for (int pair = 0; pair < data[dayIdx].Count; pair++)
                        {
                            var lesson = data[dayIdx][pair];
                            if (string.IsNullOrWhiteSpace(lesson))
                                continue;

                            var parts = lesson.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                            string teacherName = parts.Length > 1 ? parts[1].Trim() : "";
                            string auditorium = "";
                            string discipline = parts.Length > 0 ? parts[0].Trim() : "";

                            foreach (var p in parts)
                            {
                                var trimmed = p.Trim();
                                if (trimmed.StartsWith("ауд.") || trimmed.StartsWith("ауд "))
                                    auditorium = NormalizeAuditoriumName(trimmed);
                            }

                            // Teacher conflict check
                            if (!string.IsNullOrEmpty(teacherName))
                            {
                                var key = (week, dayInWeek, pair);
                                if (teacherSlots.TryGetValue(teacherName, out var existing))
                                {
                                    if (existing.Contains(key))
                                    {
                                        result.TeacherConflicts++;
                                        result.TotalScore -= 30;
                                        result.CriticalViolations.Add(new CriticalViolation
                                        {
                                            Type = "teacher",
                                            Description = $"👤 {teacherName} — конфликт: нед.{week + 1} д.{dayInWeek + 1} п.{pair + 1}",
                                            Week = week, Day = dayInWeek, Pair = pair
                                        });
                                    }
                                    else
                                    {
                                        existing.Add(key);
                                    }
                                }
                                else
                                {
                                    teacherSlots[teacherName] = new HashSet<(int, int, int)> { key };
                                }
                            }

                            // Auditorium conflict check
                            if (!string.IsNullOrEmpty(auditorium))
                            {
                                var key = (week, dayInWeek, pair);
                                if (auditoriumSlots.TryGetValue(auditorium, out var existingAud))
                                {
                                    if (existingAud.Contains(key))
                                    {
                                        result.AuditoriumConflicts++;
                                        result.TotalScore -= 20;
                                        result.CriticalViolations.Add(new CriticalViolation
                                        {
                                            Type = "auditorium",
                                            Description = $"🏫 {auditorium} — конфликт: нед.{week + 1} д.{dayInWeek + 1} п.{pair + 1} (группа {groupName})",
                                            Week = week, Day = dayInWeek, Pair = pair
                                        });
                                    }
                                    else
                                    {
                                        existingAud.Add(key);
                                    }
                                }
                                else
                                {
                                    auditoriumSlots[auditorium] = new HashSet<(int, int, int)> { key };
                                }
                            }
                        }
                    }
                }
            }

            _logger.LogInformation($"📊 Оценка расписания: преподавательских конфликтов={result.TeacherConflicts}, аудиторных конфликтов={result.AuditoriumConflicts}, итоговый счёт={result.TotalScore}");

            return result;
        }

        private string NormalizeAuditoriumName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            name = name.Trim();
            if (name.StartsWith("ауд.")) name = name.Substring(4).Trim();
            else if (name.StartsWith("ауд ")) name = name.Substring(4).Trim();
            return name;
        }
    }
}
