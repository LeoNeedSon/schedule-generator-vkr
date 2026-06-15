using OfficeOpenXml;
using OfficeOpenXml.Style;
using System;
using System.IO;
using System.Linq;
using WebApplication.Models;

namespace WebApplication.Helpers
{
    public static class ExcelPackageGenerator
    {
        public static ExcelPackage BuildScheduleExcelPackage(ScheduleData scheduleData, Schedule schedule)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            var package = new ExcelPackage();
            var worksheet = package.Workbook.Worksheets.Add("Расписание");

            var sortedGroups = scheduleData.Groups
                .Where(g => g.Contains("1бЧФ"))
                .Select(g => new { Original = g, NumberPart = ExtractNumberBetweenDashes(g) })
                .Where(x => x.NumberPart.HasValue)
                .OrderByDescending(x => x.NumberPart.Value)
                .ThenBy(x => x.Original)
                .Select(x => x.Original)
                .ToList();

            int totalGroups = sortedGroups.Count;
            int baseRightStartCol = totalGroups + 4;
            int rightStartCol = baseRightStartCol - 2;
            int rightEndCol = rightStartCol + 4;

            string[] pairTimes = {
                "8.30–10.00", "10.10–11.40", "12.10–13.40",
                "14.00–15.30", "15.40–17.10", "17.20–18.30", "18.30–20.00"
            };
            string[] daysOfWeek = { "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота" };
            int totalDays = 12;
            int pairsPerDay = 7;
            int rowsPerDayBlock = 14 + 1;

            // Заполняем заголовки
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

            worksheet.Cells[2, rightStartCol, 2, rightEndCol].Merge = true;
            worksheet.Cells[2, rightStartCol].Value = "УТВЕРЖДАЮ:";
            worksheet.Cells[3, rightStartCol, 3, rightEndCol].Merge = true;
            worksheet.Cells[3, rightStartCol].Value = "директор ЧФ ПНИПУ";
            worksheet.Cells[4, rightStartCol, 4, rightEndCol].Merge = true;
            worksheet.Cells[4, rightStartCol].Value = "_______________________ Н.М. Куликов";
            worksheet.Cells[5, rightStartCol, 5, rightEndCol].Merge = true;
            worksheet.Cells[5, rightStartCol].Value = "\"__13__\"___января_____     2025 г.";

            worksheet.Cells[8, 1, 8, 3].Merge = true;
            worksheet.Cells[8, 1].Value = "группа";
            for (int i = 0; i < totalGroups; i++)
            {
                worksheet.Cells[8, 4 + i, 9, 4 + i].Merge = true;
                worksheet.Cells[8, 4 + i].Value = sortedGroups[i];
            }

            worksheet.Cells[8, rightStartCol + 2, 8, rightEndCol].Merge = true;
            worksheet.Cells[8, rightStartCol + 2].Value = "группа";
            worksheet.Cells[9, 1, 9, 3].Merge = true;
            worksheet.Cells[9, 1].Value = "время";
            worksheet.Cells[9, rightStartCol + 2, 9, rightEndCol].Merge = true;
            worksheet.Cells[9, rightStartCol + 2].Value = "время";

            for (int dayIndex = 0; dayIndex < totalDays; dayIndex++)
            {
                int baseRow = 10 + dayIndex * rowsPerDayBlock;

                var dayCellLeft = worksheet.Cells[baseRow, 1, baseRow + 13, 1];
                dayCellLeft.Merge = true;
                dayCellLeft.Value = daysOfWeek[dayIndex % 6];
                dayCellLeft.Style.TextRotation = 90;
                dayCellLeft.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                dayCellLeft.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

                var dayCellRight = worksheet.Cells[baseRow, rightEndCol, baseRow + 13, rightEndCol];
                dayCellRight.Merge = true;
                dayCellRight.Value = daysOfWeek[dayIndex % 6];
                dayCellRight.Style.TextRotation = 90;
                dayCellRight.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                dayCellRight.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

                for (int pair = 0; pair < pairsPerDay; pair++)
                {
                    int row = baseRow + pair * 2;
                    worksheet.Cells[row, 2, row + 1, 2].Merge = true;
                    worksheet.Cells[row, 2].Value = pair + 1;

                    worksheet.Cells[row, 3, row + 1, 3].Merge = true;
                    worksheet.Cells[row, 3].Value = pairTimes[pair];

                    worksheet.Cells[row, rightEndCol - 1, row + 1, rightEndCol - 1].Merge = true;
                    worksheet.Cells[row, rightEndCol - 1].Value = pair + 1;

                    worksheet.Cells[row, rightEndCol - 2, row + 1, rightEndCol - 2].Merge = true;
                    worksheet.Cells[row, rightEndCol - 2].Value = pairTimes[pair];

                    for (int g = 0; g < totalGroups; g++)
                    {
                        var groupName = sortedGroups[g];
                        if (schedule.GroupSchedules.TryGetValue(groupName, out var table))
                        {
                            if (dayIndex < table.Count && pair < table[dayIndex].Count)
                            {
                                string cellValue = table[dayIndex][pair];
                                if (!string.IsNullOrEmpty(cellValue))
                                {
                                    worksheet.Cells[row, 4 + g].Value = cellValue;
                                }
                            }
                        }
                    }
                }

                for (int col = 4; col <= rightEndCol - 3; col++)
                {
                    for (int r = baseRow; r < baseRow + 14; r += 2)
                    {
                        worksheet.Cells[r, col, r + 1, col].Merge = true;
                    }
                }
            }

            using (var range = worksheet.Cells[1, 1, 188, rightEndCol])
            {
                range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                range.Style.WrapText = true;
                range.Style.Font.Bold = true;
                range.Style.Font.Name = "Bookman Old Style";
            }

            for (int i = 0; i < totalDays; i++)
            {
                int rowStart = 10 + i * rowsPerDayBlock;
                int rowEnd = rowStart + 13;

                using var blockRange = worksheet.Cells[rowStart, 1, rowEnd, rightEndCol];
                blockRange.Style.Border.Top.Style = ExcelBorderStyle.Thin;
                blockRange.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
                blockRange.Style.Border.Left.Style = ExcelBorderStyle.Thin;
                blockRange.Style.Border.Right.Style = ExcelBorderStyle.Thin;
            }

            worksheet.Column(1).Width = 17;
            worksheet.Column(2).Width = 17;
            worksheet.Column(3).Width = 35.89;
            for (int col = 4; col <= rightEndCol - 4; col++)
            {
                worksheet.Column(col).Width = 95.89;
            }
            worksheet.Column(rightEndCol - 3).Width = 35.89;
            worksheet.Column(rightEndCol - 2).Width = 17;
            worksheet.Column(rightEndCol - 1).Width = 17;
            worksheet.Column(rightEndCol).Width = 17;

            return package;
        }

        private static int? ExtractNumberBetweenDashes(string input)
        {
            var parts = input.Split('-');
            if (parts.Length >= 3 && int.TryParse(parts[1], out int number))
            {
                return number;
            }
            return null;
        }
    }
}
