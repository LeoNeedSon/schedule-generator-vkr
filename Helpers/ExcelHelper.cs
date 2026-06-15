using OfficeOpenXml;
using OfficeOpenXml.Style;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using WebApplication.Models;
using WebApplication.Models.DbGenerated;
using Microsoft.EntityFrameworkCore;

namespace WebApplication.Helpers
{
    public static class ExcelHelper
    {
        // ===============================
        // 📌 Парсинг Excel → сохранение в БД
        // ===============================
        public static ScheduleData ParseExcel(Stream fileStream, universitydbContext context)
        {
            var scheduleData = new ScheduleData();

            using var package = new ExcelPackage(fileStream);
            var worksheet = package.Workbook.Worksheets[0];

            // Проверяем, есть ли базовый департамент
            if (!context.Departments.Any(d => d.Id == 1))
            {
                context.Departments.Add(new Department { Id = 1, Name = "АИИТ" });
                context.SaveChanges();
            }

            for (int row = 6; row <= 200; row++)
            {
                var groupName = worksheet.Cells[row, 2].Text?.Trim();
                var disciplineName = worksheet.Cells[row, 1].Text?.Trim();
                var teacherName = worksheet.Cells[row, 18].Text?.Trim();
                var hoursText = worksheet.Cells[row, 17].Text?.Trim();

                if (string.IsNullOrEmpty(groupName) || string.IsNullOrEmpty(teacherName))
                    continue;

                if (teacherName.ToLower().Contains("вакансия"))
                    continue;

                int hours = 1;
                if (double.TryParse(hoursText.Replace(',', '.'),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double parsedHours))
                {
                    hours = (int)Math.Ceiling(parsedHours);
                }

                // === Преподаватель ===
                var teacher = context.Teachers.FirstOrDefault(t => t.FullName == teacherName);
                if (teacher == null)
                {
                    teacher = new Teacher { FullName = teacherName, DepartmentId = 1 };
                    context.Teachers.Add(teacher);
                    context.SaveChanges();
                }

                // === Группа ===
                var group = context.Groups.FirstOrDefault(g => g.Name == groupName);
                if (group == null)
                {
                    group = new Group { Name = groupName, DepartmentId = 1 };
                    context.Groups.Add(group);
                    context.SaveChanges();
                }

                // === Дисциплина ===
                Discipline discipline = null;
                if (!string.IsNullOrEmpty(disciplineName))
                {
                    discipline = context.Disciplines.FirstOrDefault(d => d.Name == disciplineName);
                    if (discipline == null)
                    {
                        discipline = new Discipline
                        {
                            Name = disciplineName,
                            Hours = hours,
                            TeacherId = teacher.Id,
                            DepartmentId = 1
                        };
                        context.Disciplines.Add(discipline);
                        context.SaveChanges();
                    }
                }

                // === Связь DisciplineTeacherGroup ===
                if (discipline != null)
                {
                    var dtg = context.DisciplineTeacherGroups.FirstOrDefault(x =>
                        x.DisciplineId == discipline.Id &&
                        x.TeacherId == teacher.Id &&
                        x.GroupId == group.Id);

                    if (dtg == null)
                    {
                        dtg = new DisciplineTeacherGroup
                        {
                            DisciplineId = discipline.Id,
                            TeacherId = teacher.Id,
                            GroupId = group.Id,
                            AuditoriumId = 1 // временно
                        };
                        context.DisciplineTeacherGroups.Add(dtg);
                        context.SaveChanges();
                    }
                }
            }

            // === Формируем ScheduleData из БД для UI ===
            scheduleData.Disciplines = context.Disciplines.ToList();
            scheduleData.Teachers = context.Teachers.Select(t => t.FullName).ToList();
            scheduleData.Groups = context.Groups.Select(g => g.Name).ToList();

            return scheduleData;
        }

        // ===============================
        // 📌 Парсинг Excel → предварительный просмотр
        // ===============================
        private static double ParseCellDouble(ExcelWorksheet sheet, int row, int col)
        {
            var text = sheet.Cells[row, col].Text?.Trim();
            if (string.IsNullOrWhiteSpace(text)) return 0;
            if (double.TryParse(text.Replace(',', '.'),
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture,
                out double val))
                return val;
            return 0;
        }

        public static List<SchedulePreviewRow> ParsePreview(Stream stream)
        {
            var preview = new List<SchedulePreviewRow>();
            using var package = new ExcelPackage(stream);
            int idCounter = 1;

            var sheetNames = new[] { "1 семестр", "2 семестр" };

            for (int si = 0; si < sheetNames.Length; si++)
            {
                var sheetName = sheetNames[si];
                var semesterNumber = si + 1;

                ExcelWorksheet sheet = package.Workbook.Worksheets.FirstOrDefault(s => s.Name == sheetName);
                if (sheet == null) continue;

                preview.AddRange(ParseSheet(sheet, sheetName, semesterNumber, ref idCounter));
            }

            return preview;
        }

        private static List<SchedulePreviewRow> ParseSheet(ExcelWorksheet sheet, string sheetName, int semester, ref int idCounter)
        {
            var result = new List<SchedulePreviewRow>();

            var typeColumns = new (int col, string name)[]
            {
                (5, "Лекция"),
                (6, "Практика"),
                (7, "Лабораторная"),
            };

            for (int row = 6; row <= 200; row++)
            {
                var d = sheet.Cells[row, 1].Text?.Trim();
                var g = sheet.Cells[row, 2].Text?.Trim();
                var t = sheet.Cells[row, 18].Text?.Trim();
                var title = sheet.Cells[row, 19].Text?.Trim();
                var aud = sheet.Cells[row, 20].Text?.Trim();

                if (string.IsNullOrWhiteSpace(d) || string.IsNullOrWhiteSpace(g) || string.IsNullOrWhiteSpace(t))
                    continue;

                if (t.ToLower().Contains("вакансия"))
                    continue;

                var rawHours = new Dictionary<string, double>();
                double totalRaw = 0;
                foreach (var (col, name) in typeColumns)
                {
                    double h = ParseCellDouble(sheet, row, col);
                    rawHours[name] = h;
                    totalRaw += h;
                }

                double ksr = ParseCellDouble(sheet, row, 8);

                var adjustedHours = new Dictionary<string, int>();
                var typesNeedingKsr = new List<(string name, int shortfall)>();

                foreach (var (_, name) in typeColumns)
                {
                    double h = rawHours[name];
                    int baseHours = (int)Math.Ceiling(h);
                    adjustedHours[name] = baseHours;

                    if (baseHours > 0 && baseHours % 9 != 0)
                    {
                        int shortfall = 9 - (baseHours % 9);
                        typesNeedingKsr.Add((name, shortfall));
                    }
                }

                if (ksr > 0 && typesNeedingKsr.Count > 0)
                {
                    int totalShortfall = typesNeedingKsr.Sum(x => x.shortfall);
                    int ksrInt = (int)Math.Ceiling(ksr);
                    int remainingKsr = ksrInt;

                    foreach (var (name, shortfall) in typesNeedingKsr)
                    {
                        int allocated = (int)Math.Floor((double)ksrInt * shortfall / totalShortfall);
                        if (allocated > shortfall) allocated = shortfall;
                        if (remainingKsr >= allocated)
                        {
                            adjustedHours[name] += allocated;
                            remainingKsr -= allocated;
                        }
                    }

                    if (remainingKsr > 0 && typesNeedingKsr.Count > 0)
                    {
                        var top = typesNeedingKsr.OrderByDescending(x => x.shortfall).First();
                        adjustedHours[top.name] += remainingKsr;
                    }
                }

                bool hasAnyHours = false;
                foreach (var (_, name) in typeColumns)
                {
                    int hours = adjustedHours[name];
                    if (hours <= 0) continue;
                    hasAnyHours = true;

                    result.Add(new SchedulePreviewRow
                    {
                        Id = idCounter++,
                        Discipline = d,
                        Group = g,
                        Teacher = t,
                        Hours = hours,
                        Title = title,
                        Auditorium = aud ?? "",
                        LessonType = name,
                        Semester = semester
                    });
                }

                if (!hasAnyHours)
                {
                    int hours = (int)Math.Ceiling(ParseCellDouble(sheet, row, 17));
                    if (hours <= 0) hours = 1;

                    result.Add(new SchedulePreviewRow
                    {
                        Id = idCounter++,
                        Discipline = d,
                        Group = g,
                        Teacher = t,
                        Hours = hours,
                        Title = title,
                        Auditorium = aud ?? "",
                        LessonType = "",
                        Semester = semester
                    });
                }
            }

            return result;
        }

        // ===============================
        // 📌 Генерация Excel расписания (простая версия)
        // ===============================
       /* public static byte[] GenerateScheduleExcel(Schedule schedule) 
        {
            using var package = new ExcelPackage();
            var sheet = package.Workbook.Worksheets.Add("Расписание");

            int colOffset = 2;
            int row = 1;

            // Заголовок: список групп
            sheet.Cells[row, colOffset].Value = "Группа / День/Пара";
            int col = colOffset + 1;
            foreach (var group in schedule.GroupSchedules.Keys)
            {
                sheet.Cells[row, col].Value = group;
                col++;
            }

            row++;

            // Максимальные размеры
            int totalDays = schedule.GroupSchedules.Values.First().Count;
            int totalPairs = schedule.GroupSchedules.Values.First()[0].Count;

            // Перебор дней и пар
            for (int day = 0; day < totalDays; day++)
            {
                for (int pair = 0; pair < totalPairs; pair++)
                {
                    sheet.Cells[row, colOffset].Value = $"День {day + 1}, Пара {pair + 1}";

                    col = colOffset + 1;
                    foreach (var group in schedule.GroupSchedules.Keys)
                    {
                        sheet.Cells[row, col].Value = schedule.GroupSchedules[group][day][pair];
                        col++;
                    }

                    row++;
                }

                // пустая строка после дня
                row++;
            }

            sheet.Cells.AutoFitColumns();
            return package.GetAsByteArray();
        }*/

        // WebApplication/Helpers/ExcelHelper.cs

        // WebApplication/Helpers/ExcelHelper.cs

        public static byte[] GenerateComplexScheduleExcel(Schedule schedule, List<string> groups)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

            using var package = new ExcelPackage();
            var worksheet = package.Workbook.Worksheets.Add("Расписание");

            // 🔹 ФИЛЬТРУЕМ И СОРТИРУЕМ ГРУППЫ
            var sortedGroups = groups
                .Where(g => g.Contains("1бЧФ"))
                .Select(g => new
                {
                    Original = g,
                    NumberPart = ExtractNumberBetweenDashes(g)
                })
                .Where(x => x.NumberPart.HasValue)
                .OrderByDescending(x => x.NumberPart.Value)
                .ThenBy(x => x.Original)
                .Select(x => x.Original)
                .ToList();

            int totalGroups = sortedGroups.Count;

            // 🔹 ИСПРАВЛЕННЫЙ РАСЧЕТ ПОЗИЦИЙ - ПРАВАЯ ЧАСТЬ НА 2 СТОЛБЦА ЛЕВЕЕ
            int approvalStartCol = totalGroups + 2;  // Утверждение начинается раньше
            int approvalEndCol = approvalStartCol + 4;

            // Правые столбцы расписания начинаются сразу после групп
            int scheduleRightStartCol = totalGroups + 4;
            int scheduleRightEndCol = scheduleRightStartCol + 2; // Только 3 столбца: день, номер пары, время

            // 🔹 ШАПКА ДОКУМЕНТА - ЛЕВАЯ ЧАСТЬ
            worksheet.Cells[1, 9, 1, 11].Merge = true;
            worksheet.Cells[1, 9].Value = "ЧАЙКОВСКИЙ ФИЛИАЛ";

            worksheet.Cells[2, 9, 2, 11].Merge = true;
            worksheet.Cells[2, 9].Value = "федерального государственного автономного образовательного учреждения\nвысшего образования";

            worksheet.Cells[3, 9, 3, 11].Merge = true;
            worksheet.Cells[3, 9].Value = "\"Пермский национальный исследовательский \nполитехнический университет\"\nЧФ ПНИПУ";

            worksheet.Cells[4, 9, 4, 11].Merge = true;
            worksheet.Cells[4, 9].Value = "РАСПИСАНИЕ ЗАНЯТИЙ";

            worksheet.Cells[5, 9, 5, 11].Merge = true;
            worksheet.Cells[5, 9].Value = "очной формы обучения";

            worksheet.Cells[6, 9, 6, 11].Merge = true;
            worksheet.Cells[6, 9].Value = "2 семестр 2024-2025 учебного года";

            // 🔹 ШАПКА ДОКУМЕНТА - ПРАВАЯ ЧАСТЬ (УТВЕРЖДЕНИЕ) - ТЕПЕРЬ БЛИЖЕ
            worksheet.Cells[2, approvalStartCol, 2, approvalEndCol].Merge = true;
            worksheet.Cells[2, approvalStartCol].Value = "УТВЕРЖДАЮ:";

            worksheet.Cells[3, approvalStartCol, 3, approvalEndCol].Merge = true;
            worksheet.Cells[3, approvalStartCol].Value = "директор ЧФ ПНИПУ";

            worksheet.Cells[4, approvalStartCol, 4, approvalEndCol].Merge = true;
            worksheet.Cells[4, approvalStartCol].Value = "_______________________ Н.М. Куликов";

            worksheet.Cells[5, approvalStartCol, 5, approvalEndCol].Merge = true;
            worksheet.Cells[5, approvalStartCol].Value = "\"__13__\"___января_____     2025 г.";

            // 🔹 ЗАГОЛОВОК ТАБЛИЦЫ - ЛЕВАЯ ЧАСТЬ
            worksheet.Cells[8, 1, 8, 3].Merge = true;
            worksheet.Cells[8, 1].Value = "группа";

            // 🔹 НАЗВАНИЯ ГРУПП В ШАПКЕ ТАБЛИЦЫ
            for (int i = 0; i < totalGroups; i++)
            {
                worksheet.Cells[8, 4 + i, 9, 4 + i].Merge = true;
                worksheet.Cells[8, 4 + i].Value = sortedGroups[i];
            }

            // 🔹 ЗАГОЛОВОК ТАБЛИЦЫ - ПРАВАЯ ЧАСТЬ (РАСПИСАНИЕ) - ТЕПЕРЬ БЛИЖЕ
            worksheet.Cells[8, scheduleRightStartCol, 8, scheduleRightStartCol + 2].Merge = true;
            worksheet.Cells[8, scheduleRightStartCol].Value = "группа";

            // Левая часть "время"
            worksheet.Cells[9, 1, 9, 3].Merge = true;
            worksheet.Cells[9, 1].Value = "время";

            // Правая часть "время" - ТЕПЕРЬ БЛИЖЕ
            worksheet.Cells[9, scheduleRightStartCol, 9, scheduleRightStartCol + 2].Merge = true;
            worksheet.Cells[9, scheduleRightStartCol].Value = "время";

            // 🔹 ЗАПОЛНЕНИЕ ОСНОВНОЙ ЧАСТИ РАСПИСАНИЯ
            FillScheduleData(worksheet, schedule, sortedGroups, scheduleRightStartCol);

            // 🔹 ПРИМЕНЕНИЕ СТИЛЕЙ И ФОРМАТИРОВАНИЯ
            ApplyStyles(worksheet, totalGroups, scheduleRightStartCol, scheduleRightEndCol);

            return package.GetAsByteArray();
        }



        private static void CreateHeader(ExcelWorksheet worksheet, int totalGroups, int rightStartCol, int rightEndCol)
        {
            // 🔹 ЛЕВАЯ ЧАСТЬ ШАПКИ
            worksheet.Cells[1, 9, 1, 11].Merge = true;
            worksheet.Cells[1, 9].Value = "ЧАЙКОВСКИЙ ФИЛИАЛ";

            worksheet.Cells[2, 9, 2, 11].Merge = true;
            worksheet.Cells[2, 9].Value = "федерального государственного автономного образовательного учреждения\nвысшего образования";

            worksheet.Cells[3, 9, 3, 11].Merge = true;
            worksheet.Cells[3, 9].Value = "\"Пермский национальный исследовательский \nполитехнический университет\"\nЧФ ПНИПУ";

            worksheet.Cells[4, 9, 4, 11].Merge = true;
            worksheet.Cells[4, 9].Value = "РАСПИСАНИЕ ЗАНЯТИЙ";

            worksheet.Cells[5, 9, 5, 11].Merge = true;
            worksheet.Cells[5, 9].Value = "очной формы обучения";

            worksheet.Cells[6, 9, 6, 11].Merge = true;
            worksheet.Cells[6, 9].Value = "2 семестр 2024-2025 учебного года";

            // 🔹 ПРАВАЯ ЧАСТЬ ШАПКИ (УТВЕРЖДЕНИЕ)
            worksheet.Cells[2, rightStartCol, 2, rightEndCol].Merge = true;
            worksheet.Cells[2, rightStartCol].Value = "УТВЕРЖДАЮ:";

            worksheet.Cells[3, rightStartCol, 3, rightEndCol].Merge = true;
            worksheet.Cells[3, rightStartCol].Value = "директор ЧФ ПНИПУ";

            worksheet.Cells[4, rightStartCol, 4, rightEndCol].Merge = true;
            worksheet.Cells[4, rightStartCol].Value = "_______________________ Н.М. Куликов";

            worksheet.Cells[5, rightStartCol, 5, rightEndCol].Merge = true;
            worksheet.Cells[5, rightStartCol].Value = "\"__13__\"___января_____     2025 г.";
        }

        private static void CreateTableHeader(ExcelWorksheet worksheet, List<string> groups, int rightStartCol, int rightEndCol)
        {
            int totalGroups = groups.Count;

            // 🔹 ЗАГОЛОВОК "ГРУППА"
            worksheet.Cells[8, 1, 8, 3].Merge = true;
            worksheet.Cells[8, 1].Value = "группа";

            // 🔹 НАЗВАНИЯ ГРУПП
            for (int i = 0; i < totalGroups; i++)
            {
                worksheet.Cells[8, 4 + i, 9, 4 + i].Merge = true;
                worksheet.Cells[8, 4 + i].Value = groups[i];
            }

            // 🔹 ПРАВАЯ ЧАСТЬ "ГРУППА"
            worksheet.Cells[8, rightStartCol + 2, 8, rightEndCol].Merge = true;
            worksheet.Cells[8, rightStartCol + 2].Value = "группа";

            // 🔹 ЗАГОЛОВОК "ВРЕМЯ"
            worksheet.Cells[9, 1, 9, 3].Merge = true;
            worksheet.Cells[9, 1].Value = "время";

            // 🔹 ПРАВАЯ ЧАСТЬ "ВРЕМЯ"
            worksheet.Cells[9, rightStartCol + 2, 9, rightEndCol].Merge = true;
            worksheet.Cells[9, rightStartCol + 2].Value = "время";
        }

        // WebApplication/Helpers/ExcelHelper.cs

        private static void FillScheduleData(ExcelWorksheet worksheet, Schedule schedule, List<string> groups, int rightStartCol)
        {
            var daysOfWeek = new[] { "ПОНЕДЕЛЬНИК", "ВТОРНИК", "СРЕДА", "ЧЕТВЕРГ", "ПЯТНИЦА", "СУББОТА" };

            var pairTimes = new[]
            {
        "8:00-9:30", "9:40-11:10", "11:20-12:50", "13:20-14:50",
        "15:00-16:30", "16:40-18:10", "18:20-19:50"
    };

            int totalGroups = groups.Count;
            int totalSequences = 6;
            int pairsPerSequence = 7;
            int startRow = 10;

            // 🔹 ПРАВАЯ ЧАСТЬ РАСПИСАНИЯ - ТЕПЕРЬ БЛИЖЕ (используем переданные параметры)
            int rightDayCol = rightStartCol;        // Дни недели справа
            int rightPairCol = rightStartCol + 1;   // Номера пар справа  
            int rightTimeCol = rightStartCol + 2;   // Время пар справа

            // 🔹 ЗАПОЛНЕНИЕ ДАННЫХ ПО ДНЯМ НЕДЕЛИ
            for (int seq = 0; seq < totalSequences; seq++)
            {
                int baseRow = startRow + seq * (pairsPerSequence * 2 + 1);

                // 🔹 ЛЕВАЯ ЧАСТЬ: ДЕНЬ НЕДЕЛИ В СТОЛБЦЕ A
                worksheet.Cells[baseRow, 1, baseRow + pairsPerSequence * 2 - 1, 1].Merge = true;
                worksheet.Cells[baseRow, 1].Value = daysOfWeek[seq];
                worksheet.Cells[baseRow, 1].Style.Font.Bold = true;
                worksheet.Cells[baseRow, 1].Style.Fill.PatternType = ExcelFillStyle.Solid;
                worksheet.Cells[baseRow, 1].Style.Fill.BackgroundColor.SetColor(Color.LightGray);
                worksheet.Cells[baseRow, 1].Style.TextRotation = 90;
                worksheet.Cells[baseRow, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                worksheet.Cells[baseRow, 1].Style.VerticalAlignment = ExcelVerticalAlignment.Center;

                // 🔹 ПРАВАЯ ЧАСТЬ: ДЕНЬ НЕДЕЛИ - ТЕПЕРЬ БЛИЖЕ
                worksheet.Cells[baseRow, rightDayCol, baseRow + pairsPerSequence * 2 - 1, rightDayCol].Merge = true;
                worksheet.Cells[baseRow, rightDayCol].Value = daysOfWeek[seq];
                worksheet.Cells[baseRow, rightDayCol].Style.Font.Bold = true;
                worksheet.Cells[baseRow, rightDayCol].Style.Fill.PatternType = ExcelFillStyle.Solid;
                worksheet.Cells[baseRow, rightDayCol].Style.Fill.BackgroundColor.SetColor(Color.LightGray);
                worksheet.Cells[baseRow, rightDayCol].Style.TextRotation = 90;
                worksheet.Cells[baseRow, rightDayCol].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                worksheet.Cells[baseRow, rightDayCol].Style.VerticalAlignment = ExcelVerticalAlignment.Center;

                // 🔹 ЗАПОЛНЕНИЕ ДАННЫХ ПО ПАРАМ
                for (int i = 0; i < pairsPerSequence; i++)
                {
                    int rowStart = baseRow + i * 2;
                    int rowEnd = rowStart + 1;

                    // 🔹 ЛЕВАЯ ЧАСТЬ: НОМЕР ПАРЫ И ВРЕМЯ
                    worksheet.Cells[rowStart, 2, rowEnd, 2].Merge = true;
                    worksheet.Cells[rowStart, 2].Value = (i + 1);

                    worksheet.Cells[rowStart, 3, rowEnd, 3].Merge = true;
                    worksheet.Cells[rowStart, 3].Value = pairTimes[i];

                    // 🔹 ПРАВАЯ ЧАСТЬ: НОМЕР ПАРЫ И ВРЕМЯ - ТЕПЕРЬ БЛИЖЕ
                    worksheet.Cells[rowStart, rightPairCol, rowEnd, rightPairCol].Merge = true;
                    worksheet.Cells[rowStart, rightPairCol].Value = (i + 1);

                    worksheet.Cells[rowStart, rightTimeCol, rowEnd, rightTimeCol].Merge = true;
                    worksheet.Cells[rowStart, rightTimeCol].Value = pairTimes[i];

                    // 🔹 ЗАПОЛНЕНИЕ ЗАНЯТИЙ ДЛЯ КАЖДОЙ ГРУППЫ
                    for (int groupIdx = 0; groupIdx < groups.Count; groupIdx++)
                    {
                        var group = groups[groupIdx];
                        if (schedule.GroupSchedules.ContainsKey(group) &&
                            seq < schedule.GroupSchedules[group].Count &&
                            i < schedule.GroupSchedules[group][seq].Count)
                        {
                            var lesson = schedule.GroupSchedules[group][seq][i];
                            if (!string.IsNullOrEmpty(lesson))
                            {
                                worksheet.Cells[rowStart, 4 + groupIdx].Value = lesson;
                                worksheet.Cells[rowEnd, 4 + groupIdx].Value = lesson;
                            }
                        }
                    }
                }
            }
        }

        // WebApplication/Helpers/ExcelHelper.cs

        private static void ApplyStyles(ExcelWorksheet worksheet, int totalGroups, int rightStartCol, int rightEndCol)
        {
            // 🔹 ПРАВАЯ ЧАСТЬ РАСПИСАНИЯ - ТЕПЕРЬ БЛИЖЕ
            int rightDayCol = rightStartCol;        // Дни недели справа
            int rightPairCol = rightStartCol + 1;   // Номера пар справа
            int rightTimeCol = rightStartCol + 2;   // Время пар справа

            // 🔹 ОСНОВНЫЕ СТИЛИ ДЛЯ ВСЕГО ДОКУМЕНТА
            using (var range = worksheet.Cells[1, 1, 113, rightEndCol])
            {
                range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                range.Style.WrapText = true;
                range.Style.Font.Bold = true;
                range.Style.Font.Name = "Bookman Old Style";
                range.Style.Font.Size = 10;
            }

            // 🔹 ВЫРАВНИВАНИЕ ДЛЯ ПРАВОЙ ЧАСТИ ШАПКИ (УТВЕРЖДЕНИЕ)
            int approvalStartCol = totalGroups + 2; // Утверждение теперь ближе
            using (var range = worksheet.Cells[2, approvalStartCol, 5, approvalStartCol])
            {
                range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
                range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            }

            // 🔹 НАСТРОЙКИ ШИРИНЫ СТОЛБЦОВ
            worksheet.Column(1).Width = 4;          // Дни недели слева
            worksheet.Column(2).Width = 8;          // Номера пар слева
            worksheet.Column(3).Width = 12;         // Время пар слева

            // Столбцы групп
            for (int i = 4; i < 4 + totalGroups; i++)
            {
                worksheet.Column(i).Width = 20;
            }

            // 🔹 ПРАВАЯ ЧАСТЬ РАСПИСАНИЯ - ТЕПЕРЬ БЛИЖЕ
            worksheet.Column(rightDayCol).Width = 4;    // Дни недели справа
            worksheet.Column(rightPairCol).Width = 8;   // Номера пар справа
            worksheet.Column(rightTimeCol).Width = 12;  // Время пар справа

            // 🔹 ГРАНИЦЫ ДЛЯ ОСНОВНОЙ ТАБЛИЦЫ
            int totalSequences = 6;
            int pairsPerSequence = 7;
            int startRow = 10;
            int totalTableRows = startRow + totalSequences * (pairsPerSequence * 2 + 1) - 1;

            using (var range = worksheet.Cells[10, 1, totalTableRows, rightEndCol])
            {
                range.Style.Border.Top.Style = ExcelBorderStyle.Thin;
                range.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
                range.Style.Border.Left.Style = ExcelBorderStyle.Thin;
                range.Style.Border.Right.Style = ExcelBorderStyle.Thin;
            }

            // 🔹 ОТДЕЛЬНЫЕ ГРАНИЦЫ ДЛЯ ВСЕХ ЯЧЕЕК
            for (int seq = 0; seq < totalSequences; seq++)
            {
                int baseRow = startRow + seq * (pairsPerSequence * 2 + 1);

                for (int i = 0; i < pairsPerSequence; i++)
                {
                    int rowStart = baseRow + i * 2;
                    int rowEnd = rowStart + 1;

                    // Границы для ячеек с занятиями
                    for (int groupIdx = 0; groupIdx < totalGroups; groupIdx++)
                    {
                        worksheet.Cells[rowStart, 4 + groupIdx].Style.Border.BorderAround(ExcelBorderStyle.Thin);
                        worksheet.Cells[rowEnd, 4 + groupIdx].Style.Border.BorderAround(ExcelBorderStyle.Thin);
                    }

                    // Границы для левой части
                    worksheet.Cells[rowStart, 2, rowEnd, 2].Style.Border.BorderAround(ExcelBorderStyle.Thin);
                    worksheet.Cells[rowStart, 3, rowEnd, 3].Style.Border.BorderAround(ExcelBorderStyle.Thin);

                    // Границы для правой части - ТЕПЕРЬ БЛИЖЕ
                    worksheet.Cells[rowStart, rightPairCol, rowEnd, rightPairCol].Style.Border.BorderAround(ExcelBorderStyle.Thin);
                    worksheet.Cells[rowStart, rightTimeCol, rowEnd, rightTimeCol].Style.Border.BorderAround(ExcelBorderStyle.Thin);
                }

                // Границы для дней недели
                worksheet.Cells[baseRow, 1, baseRow + pairsPerSequence * 2 - 1, 1].Style.Border.BorderAround(ExcelBorderStyle.Thin);
                worksheet.Cells[baseRow, rightDayCol, baseRow + pairsPerSequence * 2 - 1, rightDayCol].Style.Border.BorderAround(ExcelBorderStyle.Thin);
            }
        }




        public static TeacherAvailabilityUploadModel ParseTeacherAvailability(byte[] file)
        {
            using var package = new ExcelPackage(new MemoryStream(file));
            var ws = package.Workbook.Worksheets[0];

            var result = new TeacherAvailabilityUploadModel
            {
                Availability = new()
            };

            for (int w = 0; w < 2; w++)
            {
                var week = new List<List<int>>();

                for (int d = 0; d < 6; d++)
                {
                    var day = new List<int>();

                    for (int p = 0; p < 7; p++)
                    {
                        int row = 2 + d * 7 + p;

                        var cell = ws.Cells[row, 4 + w].Text;

                        int value = cell switch
                        {
                            "✓" => 1,
                            "✗" => 2,
                            _ => 0
                        };

                        day.Add(value);
                    }

                    week.Add(day);
                }

                result.Availability.Add(week);
            }

            result.TeacherName = ws.Cells["B46"].Text.Trim();

            return result;
        }

        private static int? ExtractNumberBetweenDashes(string groupName)
        {
            try
            {
                var parts = groupName.Split('-');
                if (parts.Length >= 2 && int.TryParse(parts[1], out int number))
                {
                    return number;
                }
            }
            catch
            {
                // Игнорируем ошибки парсинга
            }
            return null;
        }
        public static byte[] GenerateExcelFromEditedSchedule(EditedSchedule schedule)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

            using var package = new ExcelPackage();
            var ws = package.Workbook.Worksheets.Add("Расписание");

            var groups = schedule.GroupSchedules.Keys.ToList();

            const int weekCount = 2;
            const int dayCount = 6;
            const int pairCount = 7;

            string[] dayNames =
            {
        "ПОНЕДЕЛЬНИК","ВТОРНИК","СРЕДА",
        "ЧЕТВЕРГ","ПЯТНИЦА","СУББОТА"
    };

            string[] pairTimes =
            {
        "8:00-9:30","9:40-11:10","11:20-12:50",
        "13:20-14:50","15:00-16:30","16:40-18:10","18:20-19:50"
    };

            // Заголовок
            ws.Cells[1, 1].Value = "Неделя";
            ws.Cells[1, 2].Value = "День";
            ws.Cells[1, 3].Value = "№ пары";
            ws.Cells[1, 4].Value = "Время";

            for (int g = 0; g < groups.Count; g++)
                ws.Cells[1, g + 5].Value = groups[g];

            int currentRow = 2;

            for (int week = 0; week < weekCount; week++)
            {
                for (int day = 0; day < dayCount; day++)
                {
                    for (int pair = 0; pair < pairCount; pair++)
                    {
                        ws.Cells[currentRow, 1].Value = week == 0 ? "Верхняя" : "Нижняя";
                        ws.Cells[currentRow, 2].Value = dayNames[day];
                        ws.Cells[currentRow, 3].Value = pair + 1;
                        ws.Cells[currentRow, 4].Value = pairTimes[pair];

                        for (int g = 0; g < groups.Count; g++)
                        {
                            var group = groups[g];
                            var value = schedule.GroupSchedules[group][week][day][pair];

                            ws.Cells[currentRow, g + 5].Value = value;
                        }

                        currentRow++;
                    }
                }
            }

            ws.Cells.AutoFitColumns();
            return package.GetAsByteArray();
        }
    }
}