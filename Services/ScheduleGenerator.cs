using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using WebApplication.Models;
using WebApplication.Models.DbGenerated;

namespace WebApplication.Services
{
    public class ScheduleGenerator
    {
        private readonly ILogger<ScheduleGenerator> _logger;

        public ScheduleGenerator(ILogger<ScheduleGenerator> logger)
        {
            _logger = logger;
        }

        public LinkedSchedules GenerateLinkedSchedules(
      ScheduleData data,
      ScheduleConfig config,
      List<string> dayGroups,
      List<string> eveningGroups,
      Dictionary<string, HashSet<(int week, int day, int pair)>> teacherRestrictions = null,
      Dictionary<string, HashSet<(int week, int day, int pair)>> teacherMandatory = null,
      Dictionary<string, HashSet<(int week, int day, int pair)>> teacherNotRecommended = null,
      Dictionary<string, HashSet<(int week, int day, int pair)>> teacherPreferred = null,
      int seedOffset = 0,
      Dictionary<string, int> groupWeeks = null)
        {
            var allDtg = data.Disciplines
                .SelectMany(x => x.DisciplineTeacherGroups)
                .Where(x => x.Hours > 0)
                .ToList();

            _logger.LogInformation($"Всего связей Д-Т-Г: {allDtg.Count}");

            var dayWorkload = BuildWorkload(
                allDtg.Where(x => x.Group != null && dayGroups.Contains(x.Group.Name)).ToList(),
                groupWeeks ?? new Dictionary<string, int>());

            var eveningWorkload = BuildWorkload(
                allDtg.Where(x => x.Group != null && eveningGroups.Contains(x.Group.Name)).ToList(),
                groupWeeks ?? new Dictionary<string, int>());

            _logger.LogInformation($"Генерация: {dayGroups.Count} дневных, {eveningGroups.Count} вечерних");

            if (teacherRestrictions?.Any() == true)
                _logger.LogInformation($"Запрещённые слоты (Status=1): {teacherRestrictions.Sum(kv => kv.Value.Count)} слотов у {teacherRestrictions.Count} преп.");
            if (teacherMandatory?.Any() == true)
                _logger.LogInformation($"Обязательные слоты (Status=5): {teacherMandatory.Sum(kv => kv.Value.Count)} слотов у {teacherMandatory.Count} преп.");
            if (teacherNotRecommended?.Any() == true)
                _logger.LogInformation($"Не рекомендуется (Status=2): {teacherNotRecommended.Sum(kv => kv.Value.Count)} слотов у {teacherNotRecommended.Count} преп.");
            if (teacherPreferred?.Any() == true)
                _logger.LogInformation($"Желательные слоты (Status=4): {teacherPreferred.Sum(kv => kv.Value.Count)} слотов у {teacherPreferred.Count} преп.");

            LinkedSchedules bestResult = null;
            int bestNotPlacedCount = int.MaxValue;

            int innerAttempts = 7;
            for (int attempt = 0; attempt < innerAttempts; attempt++)
            {
                int actualSeed = seedOffset * 100 + attempt;
                _logger.LogInformation($"\n=== Внутренняя попытка {attempt + 1}/{innerAttempts} (seed={actualSeed}) ===");

                var result = new LinkedSchedules
                {
                    DaySchedule = new Schedule
                    {
                        GroupSchedules = new Dictionary<string, List<List<string>>>()
                    },
                    EveningSchedule = new Schedule
                    {
                        GroupSchedules = new Dictionary<string, List<List<string>>>()
                    }
                };

                foreach (var group in dayGroups)
                    result.DaySchedule.GroupSchedules[group] =
                        CreateEmptySchedule(config.TotalDays, config.PairsPerDay);

                foreach (var group in eveningGroups)
                    result.EveningSchedule.GroupSchedules[group] =
                        CreateEmptySchedule(config.TotalDays, config.PairsPerDay);

                var teacherBusy = new Dictionary<string, HashSet<(int day, int pair)>>();
                var groupBusy = new Dictionary<string, HashSet<(int day, int pair)>>();
                var auditoriumBusy = new Dictionary<string, HashSet<(int day, int pair)>>();
                var notPlaced = new List<string>();
                var unplacedItems = new List<UnplacedItem>();

                Distribute(result.DaySchedule, dayWorkload, teacherBusy, groupBusy, auditoriumBusy, config, "дневное", notPlaced,
                    actualSeed, teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred,
                    unplacedItems);
                Distribute(result.EveningSchedule, eveningWorkload, teacherBusy, groupBusy, auditoriumBusy, config, "вечернее", notPlaced,
                    actualSeed, teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred,
                    unplacedItems);

                result.NotPlacedLessons = notPlaced;
                result.UnplacedItems = unplacedItems;

                if (notPlaced.Count < bestNotPlacedCount)
                {
                    bestNotPlacedCount = notPlaced.Count;
                    bestResult = result;
                }

                _logger.LogInformation($"Попытка {attempt + 1}/{innerAttempts}: {(notPlaced.Count == 0 ? "все" : notPlaced.Count.ToString())} размещено");
            }

            _logger.LogWarning($"После {innerAttempts} попыток {bestResult.NotPlacedLessons.Count} дисциплин не размещены (лучший результат)");
            foreach (var item in bestResult.NotPlacedLessons.Take(10))
                _logger.LogWarning($"  {item}");

            return bestResult;
        }

        private Dictionary<string, List<WorkItem>> BuildWorkload(List<DisciplineTeacherGroup> dtgs, Dictionary<string, int> groupWeeks)
        {
            var result = new Dictionary<string, List<WorkItem>>();

            var deduped = dtgs
                .GroupBy(d => new { Disc = d.Discipline?.Name, Grp = d.Group?.Name, Teacher = d.Teacher?.FullName, Type = d.LessonType })
                .Select(g => g.First())
                .ToList();

            foreach (var dtg in deduped)
            {
                var teacherEntity = dtg.Teacher;
                var teacherName = teacherEntity?.FullName ?? "НЕ УСТАНОВЛЕНО";
                var title = teacherEntity?.Title ?? "";
                var group = dtg.Group?.Name ?? "UNKNOWN";
                var discipline = dtg.Discipline?.Name ?? "UNKNOWN";
                var auditoriumRaw = dtg.Auditorium?.Name ?? "";
                var auditoriums = SplitAuditoriumNames(auditoriumRaw);
                var auditorium = auditoriums.Count > 0 ? auditoriums[0] : "";
                var type = string.IsNullOrWhiteSpace(dtg.LessonType)
                    ? "НЕ УСТАНОВЛЕНО"
                    : dtg.LessonType;
                int weeks = groupWeeks.GetValueOrDefault(group, 18);
                var weekly = (int)Math.Ceiling((double)dtg.Hours / weeks);

                if (weekly <= 0) continue;

                if (!result.ContainsKey(teacherName))
                    result[teacherName] = new List<WorkItem>();

                result[teacherName].Add(new WorkItem
                {
                    Discipline = discipline,
                    Group = group,
                    WeeklyHours = weekly,
                    LessonType = type,
                    Teacher = teacherName,
                    Title = title,
                    Auditorium = auditorium,
                    Auditoriums = auditoriums
                });
            }

            return result;
        }

        private void Distribute(
    Schedule schedule,
    Dictionary<string, List<WorkItem>> workload,
    Dictionary<string, HashSet<(int day, int pair)>> teacherBusy,
    Dictionary<string, HashSet<(int day, int pair)>> groupBusy,
    Dictionary<string, HashSet<(int day, int pair)>> auditoriumBusy,
    ScheduleConfig config,
    string mode,
    List<string> notPlaced,
    int attempt = 0,
    Dictionary<string, HashSet<(int week, int day, int pair)>> teacherRestrictions = null,
    Dictionary<string, HashSet<(int week, int day, int pair)>> teacherMandatory = null,
    Dictionary<string, HashSet<(int week, int day, int pair)>> teacherNotRecommended = null,
    Dictionary<string, HashSet<(int week, int day, int pair)>> teacherPreferred = null,
    List<UnplacedItem> unplacedItems = null)
        {
            var rawLessons = new List<WorkItem>();
            foreach (var teacher in workload)
            {
                foreach (var item in teacher.Value)
                {
                    int total = item.WeeklyHours * 2;
                    for (int i = 0; i < total; i++)
                    {
                        rawLessons.Add(new WorkItem
                        {
                            Discipline = item.Discipline,
                            Group = item.Group,
                            LessonType = item.LessonType,
                            Teacher = item.Teacher,
                            Title = item.Title,
                            Auditorium = item.Auditorium,
                            Auditoriums = item.Auditoriums
                        });
                    }
                }
            }

            var mergedLessons = new List<WorkItem>();
            var mergeBuckets = rawLessons
                .GroupBy(l => (l.Teacher, l.Discipline, l.LessonType))
                .ToList();

            int mergedCount = 0;
            foreach (var bucket in mergeBuckets)
            {
                var groupsWithCounts = bucket
                    .GroupBy(l => l.Group)
                    .Select(g => new { Group = g.Key, Count = g.Count() })
                    .ToList();

                if (groupsWithCounts.Count > 1 &&
                    groupsWithCounts.Select(g => g.Count).Distinct().Count() == 1)
                {
                    int perGroupCount = groupsWithCounts[0].Count;
                    var allGroups = groupsWithCounts.Select(g => g.Group).ToList();
                    var sample = bucket.First();

                    for (int i = 0; i < perGroupCount; i++)
                    {
                        mergedLessons.Add(new WorkItem
                        {
                            Discipline = sample.Discipline,
                            Groups = new List<string>(allGroups),
                            LessonType = sample.LessonType,
                            Teacher = sample.Teacher,
                            Title = sample.Title,
                            Auditorium = sample.Auditorium,
                            Auditoriums = sample.Auditoriums
                        });
                    }
                    mergedCount += perGroupCount;
                    _logger.LogDebug($"  Объединены группы [{string.Join(", ", allGroups)}] «{sample.Discipline}» ({sample.LessonType}) — {perGroupCount} пар");
                }
                else
                {
                    foreach (var lesson in bucket)
                        mergedLessons.Add(lesson);
                }
            }

            if (mergedCount > 0)
                _logger.LogInformation($"Объединённых занятий: {mergedCount} (экономия {rawLessons.Count - mergedLessons.Count} слотов)");

            var rng = new Random(attempt * 137 + 42);
            var allLessons = mergedLessons
                .Select(l => new
                {
                    Lesson = l,
                    Tier = (teacherMandatory != null && teacherMandatory.ContainsKey(l.Teacher)) ? 4 :
                           (teacherPreferred != null && teacherPreferred.ContainsKey(l.Teacher)) ? 3 :
                           (teacherNotRecommended != null && teacherNotRecommended.ContainsKey(l.Teacher)) ? 2 : 1,
                    OrderKey = rng.Next()
                })
                .OrderByDescending(x => x.Tier)
                .ThenBy(x => x.OrderKey)
                .Select(x => x.Lesson)
                .ToList();

            _logger.LogDebug($"Distribute({mode}): всего уроков={allLessons.Count}, " +
                $"TotalDays={config.TotalDays}, PairsPerDay={config.PairsPerDay}");

            if (allLessons.Count == 0) return;

            var firstGroups = allLessons[0].Groups;
            if (!firstGroups.Any(g => schedule.GroupSchedules.ContainsKey(g)))
            {
                notPlaced.Add($"ОШИБКА: ни одна из групп [{string.Join(",", firstGroups)}] не найдена в расписании!");
                _logger.LogError($"Группы не найдены! Доступные: [{string.Join(", ", schedule.GroupSchedules.Keys.Take(5))}...]");
                return;
            }

            int totalPlaced = 0;
            int mandatoryFilled = 0;
            int mandatoryTotal = teacherMandatory?.Sum(kv => kv.Value.Count) ?? 0;
            int preferredFilled = 0;
            int preferredTotal = teacherPreferred?.Sum(kv => kv.Value.Count) ?? 0;

            var discWeekCount = new Dictionary<string, Dictionary<int, int>>();

            foreach (var lesson in allLessons)
            {
                int bestScore = int.MinValue;
                int bestDay = -1;
                int bestPair = -1;
                string rejectReason = "нет свободных слотов";

                for (int day = 0; day < config.TotalDays; day++)
                {
                    bool anyMissing = lesson.Groups.Any(g => !schedule.GroupSchedules.ContainsKey(g));
                    if (anyMissing) continue;

                    for (int pair = 0; pair < config.PairsPerDay; pair++)
                    {
                        bool allFree = true;
                        foreach (var g in lesson.Groups)
                        {
                            if (!schedule.GroupSchedules.ContainsKey(g) ||
                                !string.IsNullOrWhiteSpace(schedule.GroupSchedules[g][day][pair]))
                            {
                                allFree = false;
                                break;
                            }
                        }
                        if (!allFree) continue;

                        int score = EvaluateSlot(
                            lesson, day, pair,
                            teacherBusy, groupBusy, auditoriumBusy, schedule, config,
                            teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred,
                            discWeekCount);

                        if (score == int.MinValue)
                        {
                            if (bestScore == int.MinValue && rejectReason == "нет свободных слотов")
                            {
                                int w = day / 6;
                                int diw = day % 6;
                                if (lesson.Teacher != "НЕ УСТАНОВЛЕНО" &&
                                    teacherRestrictions?.TryGetValue(lesson.Teacher, out var _) == true)
                                    rejectReason = "запрещённый слот (Status=1)";
                                else if (teacherBusy.TryGetValue(lesson.Teacher, out var tb) && tb.Contains((day, pair)))
                                    rejectReason = "преподаватель занят";
                                else if (lesson.Groups.Any(g => groupBusy.TryGetValue(g, out var gb) && gb.Contains((day, pair))))
                                    rejectReason = "одна из групп занята";
                                else
                                    rejectReason = $"неизвестная (d={day} p={pair})";
                            }
                            continue;
                        }

                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestDay = day;
                            bestPair = pair;
                        }
                    }
                }

                if (bestScore == int.MinValue)
                {
                    string groupsStr = string.Join(",", lesson.Groups);
                    notPlaced.Add($"{lesson.Discipline} | группы [{groupsStr}] | преп.{lesson.Teacher} | причина: {rejectReason}");
                    unplacedItems?.Add(new UnplacedItem
                    {
                        Discipline = lesson.Discipline,
                        Groups = new List<string>(lesson.Groups),
                        Teacher = lesson.Teacher,
                        LessonType = lesson.LessonType,
                        Auditorium = lesson.Auditorium,
                        WeeklyHours = lesson.WeeklyHours,
                        Reason = rejectReason
                    });
                    continue;
                }

                // Choose auditorium BEFORE formatting lesson text
                string chosenAuditorium = null;
                foreach (var aud in lesson.Auditoriums)
                {
                    if (IsFree(auditoriumBusy, aud, bestDay, bestPair))
                    {
                        chosenAuditorium = aud;
                        break;
                    }
                }

                string lessonText = FormatLesson(lesson, chosenAuditorium);
                foreach (var g in lesson.Groups)
                {
                    schedule.GroupSchedules[g][bestDay][bestPair] = lessonText;
                    MarkBusy(groupBusy, g, bestDay, bestPair);
                }

                string dcKey = lesson.Discipline + "|" + lesson.Teacher + "|" + lesson.LessonType + "|" + (lesson.IsMerged ? "MERGED" : lesson.Group);
                int weekIdx = bestDay / 6;
                if (!discWeekCount.TryGetValue(dcKey, out var weekMap))
                    discWeekCount[dcKey] = weekMap = new Dictionary<int, int>();
                weekMap[weekIdx] = weekMap.GetValueOrDefault(weekIdx, 0) + 1;

                if (lesson.Teacher != "НЕ УСТАНОВЛЕНО")
                {
                    MarkBusy(teacherBusy, lesson.Teacher, bestDay, bestPair);

                    int bestWk = weekIdx % 2;
                    int bestDiw = bestDay % 6;
                    if (teacherMandatory != null &&
                        teacherMandatory.TryGetValue(lesson.Teacher, out var man) &&
                        man.Contains((bestWk, bestDiw, bestPair)))
                        mandatoryFilled++;
                    if (teacherPreferred != null &&
                        teacherPreferred.TryGetValue(lesson.Teacher, out var pref) &&
                        pref.Contains((bestWk, bestDiw, bestPair)))
                        preferredFilled++;
                }

                if (chosenAuditorium != null)
                    MarkBusy(auditoriumBusy, chosenAuditorium, bestDay, bestPair);

                totalPlaced++;
            }

            string stats = $"Распределение {mode}: размещено={totalPlaced}, не влезло={allLessons.Count - totalPlaced}";
            if (mandatoryTotal > 0)
                stats += $", обязат.слоты={mandatoryFilled}/{mandatoryTotal}";
            if (preferredTotal > 0)
                stats += $", желат.слоты={preferredFilled}/{preferredTotal}";
            _logger.LogInformation(stats);
        }

        private int EvaluateSlot(
    WorkItem lesson,
    int day,
    int pair,
    Dictionary<string, HashSet<(int day, int pair)>> teacherBusy,
    Dictionary<string, HashSet<(int day, int pair)>> groupBusy,
    Dictionary<string, HashSet<(int day, int pair)>> auditoriumBusy,
    Schedule schedule,
    ScheduleConfig config,
    Dictionary<string, HashSet<(int week, int day, int pair)>> teacherRestrictions = null,
    Dictionary<string, HashSet<(int week, int day, int pair)>> teacherMandatory = null,
    Dictionary<string, HashSet<(int week, int day, int pair)>> teacherNotRecommended = null,
    Dictionary<string, HashSet<(int week, int day, int pair)>> teacherPreferred = null,
    Dictionary<string, Dictionary<int, int>> discWeekCount = null)
        {
            int week = day / 6;
            int wk = week % 2;
            int diw = day % 6;

            if (lesson.Teacher != "НЕ УСТАНОВЛЕНО" &&
                teacherRestrictions != null &&
                teacherRestrictions.TryGetValue(lesson.Teacher, out var forbidden) &&
                forbidden.Contains((wk, diw, pair)))
                return int.MinValue;

            if (lesson.Teacher != "НЕ УСТАНОВЛЕНО" && !IsFree(teacherBusy, lesson.Teacher, day, pair))
                return int.MinValue;

            if (lesson.Groups.Any(g => !IsFree(groupBusy, g, day, pair)))
                return int.MinValue;

            bool anyAuditoriumFree = lesson.Auditoriums.Count == 0;
            foreach (var aud in lesson.Auditoriums)
            {
                if (IsFree(auditoriumBusy, aud, day, pair))
                {
                    anyAuditoriumFree = true;
                    break;
                }
            }
            if (!anyAuditoriumFree)
                return int.MinValue;

            int score = 0;

            if (lesson.Teacher != "НЕ УСТАНОВЛЕНО" &&
                teacherMandatory != null &&
                teacherMandatory.TryGetValue(lesson.Teacher, out var mandatory) &&
                mandatory.Contains((wk, diw, pair)))
                score += 100;

            if (lesson.Teacher != "НЕ УСТАНОВЛЕНО" &&
                teacherPreferred != null &&
                teacherPreferred.TryGetValue(lesson.Teacher, out var preferred) &&
                preferred.Contains((wk, diw, pair)))
                score += 50;

            if (lesson.Teacher != "НЕ УСТАНОВЛЕНО" &&
                teacherNotRecommended != null &&
                teacherNotRecommended.TryGetValue(lesson.Teacher, out var notRec) &&
                notRec.Contains((wk, diw, pair)))
                score -= 50;

            if (lesson.Teacher != "НЕ УСТАНОВЛЕНО" &&
                teacherBusy.TryGetValue(lesson.Teacher, out var tb))
            {
                int todayCount = tb.Count(s => s.day == day);
                if (todayCount >= config.MaxLecturesPerTeacherPerDay)
                    score -= 200;
            }

            var firstGroup = lesson.Groups[0];
            var daySchedule = schedule.GroupSchedules[firstGroup][day];
            bool hasBefore = pair > 0 && !string.IsNullOrWhiteSpace(daySchedule[pair - 1]);
            bool hasAfter = pair < config.PairsPerDay - 1 && !string.IsNullOrWhiteSpace(daySchedule[pair + 1]);

            if (hasBefore || hasAfter)
                score += 10;
            else
                score -= 5;

            score += (config.PairsPerDay - pair);

            if (discWeekCount != null)
            {
                string dk = lesson.Discipline + "|" + lesson.Teacher + "|" + lesson.LessonType + "|" + (lesson.IsMerged ? "MERGED" : lesson.Group);
                if (discWeekCount.TryGetValue(dk, out var wm))
                {
                    int inThisWeek = wm.GetValueOrDefault(week, 0);
                    score -= inThisWeek * 5;
                }
            }

            foreach (var g in lesson.Groups)
            {
                if (!schedule.GroupSchedules.TryGetValue(g, out var gs)) continue;
                if (day >= gs.Count) continue;
                int filled = 0;
                foreach (var p in gs[day])
                    if (!string.IsNullOrWhiteSpace(p)) filled++;
                int after = filled + 1;
                if (after > 4)
                    score -= (after - 4) * 50;
            }

            return score;
        }

        private string FormatLesson(WorkItem item, string chosenAuditorium = null)
        {
            var teacherLine = string.IsNullOrWhiteSpace(item.Title)
                ? item.Teacher
                : $"{item.Teacher} ({item.Title.Trim()})";

            var result = $"{item.Discipline}\n{item.LessonType}\n{teacherLine}";

            if (!string.IsNullOrWhiteSpace(chosenAuditorium))
                result += $"\nауд.{chosenAuditorium}";
            else if (item.Auditoriums.Count > 0)
                result += $"\nауд.{string.Join(", ", item.Auditoriums)}";
            else if (!string.IsNullOrWhiteSpace(item.Auditorium))
                result += $"\nауд.{item.Auditorium}";

            return result;
        }

        private bool IsFree(
     Dictionary<string, HashSet<(int day, int pair)>> busyMap,
     string key,
     int day,
     int pair)
        {
            if (!busyMap.ContainsKey(key))
                return true;
            return !busyMap[key].Contains((day, pair));
        }

        private void MarkBusy(
      Dictionary<string, HashSet<(int day, int pair)>> busyMap,
      string key,
      int day,
      int pair)
        {
            if (!busyMap.ContainsKey(key))
                busyMap[key] = new HashSet<(int day, int pair)>();
            busyMap[key].Add((day, pair));
        }

        private List<List<string>> CreateEmptySchedule(int days, int pairs)
        {
            var result = new List<List<string>>();
            for (int d = 0; d < days; d++)
            {
                var pairsList = new List<string>();
                for (int p = 0; p < pairs; p++)
                    pairsList.Add("");
                result.Add(pairsList);
            }
            return result;
        }

        private static List<string> SplitAuditoriumNames(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return new List<string>();

            string cleaned = name.Trim();
            if (cleaned.StartsWith("ауд.")) cleaned = cleaned.Substring(4).Trim();
            else if (cleaned.StartsWith("ауд ")) cleaned = cleaned.Substring(4).Trim();

            return cleaned
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => s.Length > 0)
                .ToList();
        }

        private class WorkItem
        {
            public string Discipline { get; set; }
            public string Group { get; set; }
            public List<string> Groups
            {
                get
                {
                    if (_groups == null)
                        _groups = new List<string> { Group ?? "" };
                    return _groups;
                }
                set => _groups = value;
            }
            private List<string> _groups;

            public int WeeklyHours { get; set; }
            public string LessonType { get; set; }
            public string Teacher { get; set; }
            public string Title { get; set; }
            public string Auditorium { get; set; }
            public List<string> Auditoriums
            {
                get
                {
                    if (_auditoriums == null && !string.IsNullOrWhiteSpace(Auditorium))
                        _auditoriums = SplitAuditoriumNames(Auditorium);
                    return _auditoriums ?? (string.IsNullOrWhiteSpace(Auditorium)
                        ? new List<string>()
                        : SplitAuditoriumNames(Auditorium));
                }
                set => _auditoriums = value;
            }
            private List<string> _auditoriums;

            public bool IsMerged => (_groups?.Count ?? 0) > 1;
        }

        public Schedule Generate(ScheduleData data, ScheduleConfig config,
            Dictionary<string, HashSet<(int week, int day, int pair)>> teacherRestrictions = null,
            Dictionary<string, HashSet<(int week, int day, int pair)>> teacherMandatory = null,
            Dictionary<string, HashSet<(int week, int day, int pair)>> teacherNotRecommended = null,
            Dictionary<string, HashSet<(int week, int day, int pair)>> teacherPreferred = null)
        {
            var groups = data.Groups.ToList();
            var day = groups.Where(g => g.Contains("бЧФ") && !g.Contains("з")).ToList();
            var evening = groups.Where(g => g.Contains("з")).ToList();
            return GenerateLinkedSchedules(data, config, day, evening, teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred).DaySchedule;
        }
    }

}
