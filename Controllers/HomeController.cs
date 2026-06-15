using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using OfficeOpenXml;
using WebApplication.Services;
using OfficeOpenXml.Style;
using WebApplication.Models;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using WebApplication.Models.DbGenerated;
using WebApplication.Helpers;
using System.Data.Common;
using Microsoft.EntityFrameworkCore; // Для DbException
using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;


namespace WebApplication.Controllers
{
    // 🔹 ДОБАВЛЯЕМ НЕДОСТАЮЩИЕ МОДЕЛИ ПРЯМО В КОНТРОЛЛЕРЕ
    public class ScheduleItem
    {
        public int DayOfWeek { get; set; } // 1-6 (пн-сб)
        public int PairNumber { get; set; } // 1-7
        public string GroupName { get; set; } = string.Empty;
        public string SubjectName { get; set; } = string.Empty;
        public string TeacherName { get; set; } = string.Empty;
        public string Classroom { get; set; } = string.Empty;
        public bool IsFirstWeek { get; set; } = true;
    }

    // 🔹 ПОЛНОСТЬЮ НОВАЯ МОДЕЛЬ ДАННЫХ ДЛЯ РАСПИСАНИЯ
    public class ScheduleDataForExcel
    {
        public List<string> Teachers { get; set; } = new List<string>();
        public List<string> Groups { get; set; } = new List<string>();
        public List<ScheduleItem> ScheduleItems { get; set; } = new List<ScheduleItem>();

        // Для обратной совместимости с существующим кодом
        public List<object> Disciplines { get; set; } = new List<object>();
    }

    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly universitydbContext _context;
        private readonly IServiceScopeFactory _scopeFactory;

        public class GenerationProgress
        {
            public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
            public int CurrentOuter { get; set; }
            public int TotalOuter { get; set; } = 60;
            public bool IsCompleted { get; set; }
            public bool IsRunning { get; set; } = true;
            public string ResultUrl { get; set; }
            public string Error { get; set; }
            public double Percent => TotalOuter > 0 ? Math.Round((double)CurrentOuter / TotalOuter * 100, 1) : 0;
        }

        private static readonly ConcurrentDictionary<Guid, GenerationProgress> GenProgressStore = new();
        private static readonly ConcurrentDictionary<Guid, MultiVariantResult> GenResultCache = new();

        public HomeController(ILogger<HomeController> logger, universitydbContext context, IServiceScopeFactory scopeFactory)
        {
            _logger = logger;
            _context = context;
            _scopeFactory = scopeFactory;
        }

        // WebApplication/Controllers/HomeController.cs

        // WebApplication/Controllers/HomeController.cs

        public IActionResult Index()
        {
            try
            {
                // 🔹 СБОР СТАТИСТИКИ ИЗ БД
                int teachersCount = _context.Teachers.Count();
                int groupsCount = _context.Groups.Count();
                int disciplinesCount = _context.Disciplines.Count();
                int departmentsCount = _context.Departments.Count();
                int auditoriaCount = _context.Auditoria.Count();
                int dtgCount = _context.DisciplineTeacherGroups.Count();

                // 🔹 ПЕРЕДАЕМ КАЖДУЮ ПЕРЕМЕННУЮ ОТДЕЛЬНО В ViewBag
                ViewBag.TeachersCount = teachersCount;
                ViewBag.GroupsCount = groupsCount;
                ViewBag.DisciplinesCount = disciplinesCount;
                ViewBag.DepartmentsCount = departmentsCount;
                ViewBag.AuditoriaCount = auditoriaCount;
                ViewBag.DtgCount = dtgCount;
                ViewBag.HasData = dtgCount > 0; // Есть ли данные для генерации расписания

                _logger.LogInformation($"📊 Главная страница: {teachersCount} преподавателей, {groupsCount} групп, {disciplinesCount} дисциплин");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при загрузке статистики на главной странице");

                // 🔹 УСТАНАВЛИВАЕМ ЗНАЧЕНИЯ ПО УМОЛЧАНИЮ
                ViewBag.TeachersCount = 0;
                ViewBag.GroupsCount = 0;
                ViewBag.DisciplinesCount = 0;
                ViewBag.DepartmentsCount = 0;
                ViewBag.AuditoriaCount = 0;
                ViewBag.DtgCount = 0;
                ViewBag.HasData = false;
            }

            return View();
        }
        public IActionResult Privacy() => View();

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        // ===============================================
        // 📘 ЗАГРУЗКА EXCEL ДЛЯ ПРЕДПРОСМОТРА
        // ===============================================
        [HttpGet]
        public IActionResult UploadExcel()
        {
            var preview = HttpContext.Session.GetObject<List<SchedulePreviewRow>>("PreviewRows");
            return View(preview ?? new List<SchedulePreviewRow>());
        }

        [HttpPost]
        public async Task<IActionResult> UploadExcel(IFormFile file)
        {
            if (file == null || file.Length == 0)
            {
                ViewBag.Message = "⚠️ Файл не выбран.";
                return View(new List<SchedulePreviewRow>());
            }

            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            stream.Position = 0;

            List<SchedulePreviewRow> preview;
            try
            {
                preview = ExcelHelper.ParsePreview(stream);
                HttpContext.Session.SetObject("PreviewRows", preview);
                ViewBag.Message = $"✅ Файл загружен — загружено {preview.Count} записей.";
            }
            catch (Exception ex)
            {
                ViewBag.Message = $"❌ {ex.Message}";
                return View(new List<SchedulePreviewRow>());
            }

            return View(preview);
        }

        // ===============================================
        // 🧩 ДОБАВЛЕНИЕ / УДАЛЕНИЕ СТРОК
        // ===============================================
        [HttpPost]
        public IActionResult AddRow(SchedulePreviewRow row)
        {
            var list = HttpContext.Session.GetObject<List<SchedulePreviewRow>>("PreviewRows") ?? new();
            row.Id = list.Any() ? list.Max(r => r.Id) + 1 : 1;
            list.Add(row);
            HttpContext.Session.SetObject("PreviewRows", list);

            ViewBag.Message = "✅ Запись добавлена.";
            return View("UploadExcel", list);
        }

        [HttpPost]
        public IActionResult DeleteRow(int id)
        {
            var list = HttpContext.Session.GetObject<List<SchedulePreviewRow>>("PreviewRows") ?? new();
            list.RemoveAll(r => r.Id == id);
            HttpContext.Session.SetObject("PreviewRows", list);

            TempData["Message"] = "Запись удалена.";
            return RedirectToAction("UploadExcel");
        }

        // ===============================================
        // 💾 СОХРАНЕНИЕ ВСЕХ ИЗМЕНЕНИЙ В БД
        // ===============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SaveAllChanges([FromForm] List<SchedulePreviewRow> rows, int semester = 1)
        {
            _logger.LogInformation($"=== НАЧАЛО SaveAllChanges (семестр {semester}) ===");

            try
            {
                var rowsToProcess = rows?.ToList() ?? new List<SchedulePreviewRow>();

                if (rowsToProcess.Count == 0)
                {
                    _logger.LogWarning("⚠️ Нет данных для сохранения");
                    TempData["Message"] = "❌ Нет данных для сохранения.";
                    return RedirectToAction("UploadExcel");
                }

                _logger.LogInformation($"🔹 Будет обработано {rowsToProcess.Count} строк");

                if (!_context.Database.CanConnect())
                {
                    TempData["Message"] = "❌ Нет подключения к базе данных";
                    return RedirectToAction("UploadExcel");
                }

                using var transaction = _context.Database.BeginTransaction();
                int teachersCreated = 0;
                int groupsCreated = 0;
                int disciplinesCreated = 0;
                int dtgCreated = 0;

                try
                {
                    // 🔹 БАЗОВЫЙ ДЕПАРТАМЕНТ
                    var department = _context.Departments.FirstOrDefault(d => d.Id == 1);
                    if (department == null)
                    {
                        department = new Department { Name = "АИИТ" };
                        _context.Departments.Add(department);
                        _context.SaveChanges();
                        _logger.LogInformation("✅ Создан базовый департамент");
                    }

                    // 🔹 ОБРАБОТКА КАЖДОЙ ЗАПИСИ
                    foreach (var row in rowsToProcess)
                    {
                        if (string.IsNullOrWhiteSpace(row.Teacher) ||
                            string.IsNullOrWhiteSpace(row.Group) ||
                            string.IsNullOrWhiteSpace(row.Discipline))
                        {
                            _logger.LogWarning($"⚠️ Пропущена строка с пустыми данными");
                            continue;
                        }

                        // 🔹 ПРЕПОДАВАТЕЛЬ
                        var teacherName = row.Teacher.Trim();
                        var teacher = _context.Teachers.FirstOrDefault(t => t.FullName == teacherName);
                        if (teacher == null)
                        {
                            teacher = new Teacher
                            {
                                FullName = teacherName,
                                DepartmentId = department.Id,
                                Title = row.Title ?? "—"
                            };
                            _context.Teachers.Add(teacher);
                            _context.SaveChanges();
                            teachersCreated++;
                            _logger.LogInformation($"✅ Создан преподаватель: {teacherName}");
                        }

                        // 🔹 ГРУППА
                        var groupName = row.Group.Trim();
                        var group = _context.Groups.FirstOrDefault(g => g.Name == groupName);
                        if (group == null)
                        {
                            group = new Group
                            {
                                Name = groupName,
                                DepartmentId = department.Id
                            };
                            _context.Groups.Add(group);
                            _context.SaveChanges();
                            groupsCreated++;
                            _logger.LogInformation($"✅ Создана группа: {groupName}");
                        }

                        // 🔹 ДИСЦИПЛИНА
                        var disciplineName = row.Discipline.Trim();
                        var discipline = _context.Disciplines.FirstOrDefault(d =>
                            d.Name == disciplineName && d.TeacherId == teacher.Id && d.Semester == semester);
                        if (discipline == null)
                        {
                            discipline = new Discipline
                            {
                                Name = disciplineName,
                                Hours = row.Hours,
                                DepartmentId = department.Id,
                                TeacherId = teacher.Id,
                                Semester = semester
                            };
                            _context.Disciplines.Add(discipline);
                            _context.SaveChanges();
                            disciplinesCreated++;
                            _logger.LogInformation($"✅ Создана дисциплина: {disciplineName} ({row.Hours}ч, семестр {semester})");
                        }
                        else
                        {
                            _logger.LogDebug($"Дисциплина {disciplineName} уже существует ({discipline.Hours}ч, семестр {semester}).");
                        }

                        // 🔹 АУДИТОРИЯ: ищем по имени или создаём
                        string audName = row.Auditorium?.Trim();
                        int auditoriumId;
                        if (!string.IsNullOrWhiteSpace(audName))
                        {
                            var aud = _context.Auditoria.FirstOrDefault(a => a.Name == audName);
                            if (aud == null)
                            {
                                aud = new Auditorium { Name = audName };
                                _context.Auditoria.Add(aud);
                                _context.SaveChanges();
                                _logger.LogInformation($"✅ Создана аудитория: {audName}");
                            }
                            auditoriumId = aud.Id;
                        }
                        else
                        {
                            auditoriumId = 1; // базовая
                        }

                        // 🔹 ОПРЕДЕЛЯЕМ ТИП ЗАНЯТИЯ
                        string lessonType = string.IsNullOrWhiteSpace(row.LessonType) ? "Практика" : row.LessonType;

                        // 🔹 СВЯЗЬ DISCIPLINE-TEACHER-GROUP (с учётом типа занятия)
                        var dtg = _context.DisciplineTeacherGroups
                            .FirstOrDefault(x => x.DisciplineId == discipline.Id &&
                                               x.TeacherId == teacher.Id &&
                                               x.GroupId == group.Id &&
                                               x.LessonType == lessonType);

                        if (dtg == null)
                        {
                            dtg = new DisciplineTeacherGroup
                            {
                                DisciplineId = discipline.Id,
                                TeacherId = teacher.Id,
                                GroupId = group.Id,
                                AuditoriumId = auditoriumId,
                                Hours = row.Hours,
                                LessonType = lessonType
                            };
                            _context.DisciplineTeacherGroups.Add(dtg);
                            dtgCreated++;
                            _logger.LogInformation($"✅ Создана связь: {disciplineName} - {teacherName} - {groupName} ({lessonType}, ауд.{audName})");
                        }
                        else
                        {
                            // Обновляем существующую связь
                            dtg.AuditoriumId = auditoriumId;
                            dtg.Hours = row.Hours;
                            dtg.LessonType = lessonType;
                            _context.DisciplineTeacherGroups.Update(dtg);
                            _logger.LogInformation($"🔄 Обновлена связь: {disciplineName} - {teacherName} - {groupName} ({lessonType})");
                        }
                    }

                    _context.SaveChanges();
                    transaction.Commit();

                    var message = $"✅ УСПЕШНО СОХРАНЕНО (семестр {semester})! " +
                                 $"Обработано: {rowsToProcess.Count} строк | " +
                                 $"Преподавателей: {teachersCreated} | " +
                                 $"Групп: {groupsCreated} | " +
                                 $"Дисциплин: {disciplinesCreated} | " +
                                 $"Связей: {dtgCreated}";

                    TempData["Message"] = message;
                    _logger.LogInformation(message);

                    HttpContext.Session.SetObject("PreviewRows", rowsToProcess);
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    _logger.LogError(ex, "❌ Ошибка БД");
                    TempData["Message"] = $"❌ Ошибка сохранения: {ex.Message}";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Общая ошибка");
                TempData["Message"] = $"❌ Ошибка: {ex.Message}";
            }

            return RedirectToAction("UploadExcel");
        }

        // ===============================================
        // 📥 СКАЧАТЬ ГОТОВОЕ РАСПИСАНИЕ
        // ===============================================
        // WebApplication/Controllers/HomeController.cs

        [HttpGet]
        public IActionResult DownloadScheduleExcel()
        {
            try
            {
                _logger.LogInformation("=== НАЧАЛО DownloadScheduleExcel ===");

                // 🔹 ПРОВЕРЯЕМ ДАННЫЕ В БД
                var teachers = _context.Teachers.ToList();
                var allGroups = _context.Groups.Select(g => g.Name).ToList();

                // 🔹 РАЗДЕЛЯЕМ ГРУППЫ НА ДНЕВНЫЕ И ВЕЧЕРНИЕ
                var dayGroups = allGroups.Where(g => g.Contains("1бЧФ") && !g.Contains("1бзЧФ")).ToList();
                var eveningGroups = allGroups.Where(g => g.Contains("1бзЧФ")).ToList();

                var disciplines = _context.Disciplines
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Teacher)
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Group)
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Auditorium)
                    .ToList();

                if ((!dayGroups.Any() && !eveningGroups.Any()) || !disciplines.Any())
                {
                    return Content("❌ В базе данных нет достаточных данных для генерации расписания.\n" +
                                 "Сначала сохраните данные через форму редактирования.");
                }

                _logger.LogInformation($"📊 Данные для генерации: {dayGroups.Count} дневных групп, {eveningGroups.Count} вечерних групп, {disciplines.Count} дисциплин");

                // 🔹 СОЗДАЕМ ДАННЫЕ ДЛЯ ГЕНЕРАТОРА
                var scheduleData = new ScheduleData
                {
                    Disciplines = disciplines,
                    Teachers = teachers.Select(t => t.FullName).ToList(),
                    Groups = allGroups
                };

                // 🔹 ГЕНЕРИРУЕМ РАСПИСАНИЕ
                var config = new ScheduleConfig
                {
                    TotalDays = 12,    // 2 недели по 6 дней
                    PairsPerDay = 7,   // 7 пар в день
                    MaxLecturesPerDay = 6,
                    MaxLecturesPerTeacherPerDay = 4,
                    WeeksInSemester = 18
                };

                var scheduleGeneratorLogger = LoggerFactory.Create(builder => builder.AddConsole())
                    .CreateLogger<ScheduleGenerator>();
                var scheduleGenerator = new ScheduleGenerator(scheduleGeneratorLogger);

                var (teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred) = LoadTeacherRestrictions();

                var schedules = scheduleGenerator.GenerateLinkedSchedules(scheduleData, config, dayGroups, eveningGroups, teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred);

                _logger.LogInformation("🔹 Создаем Excel файлы с форматом ЧФ ПНИПУ...");

                // 🔹 СОЗДАЕМ ZIP АРХИВ С ДВУМЯ ФАЙЛАМИ
                using var memoryStream = new MemoryStream();
                using (var archive = new System.IO.Compression.ZipArchive(memoryStream, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    // 📄 ДНЕВНОЕ РАСПИСАНИЕ
                    if (schedules.DaySchedule.GroupSchedules.Any())
                    {
                        var dayBytes = ExcelHelper.GenerateComplexScheduleExcel(schedules.DaySchedule, dayGroups);
                        var dayEntry = archive.CreateEntry($"расписание_дневное_ЧФ_ПНИПУ_{DateTime.Now:yyyy-MM-dd}.xlsx");
                        using (var entryStream = dayEntry.Open())
                        using (var streamWriter = new MemoryStream(dayBytes))
                        {
                            streamWriter.CopyTo(entryStream);
                        }
                    }

                    // 🌙 ВЕЧЕРНЕЕ РАСПИСАНИЕ
                    if (schedules.EveningSchedule.GroupSchedules.Any())
                    {
                        var eveningBytes = ExcelHelper.GenerateComplexScheduleExcel(schedules.EveningSchedule, eveningGroups);
                        var eveningEntry = archive.CreateEntry($"расписание_вечернее_ЧФ_ПНИПУ_{DateTime.Now:yyyy-MM-dd}.xlsx");
                        using (var entryStream = eveningEntry.Open())
                        using (var streamWriter = new MemoryStream(eveningBytes))
                        {
                            streamWriter.CopyTo(entryStream);
                        }
                    }
                }

                _logger.LogInformation("✅ Файлы расписания успешно созданы");

                return File(
                    memoryStream.ToArray(),
                    "application/zip",
                    $"расписания_ЧФ_ПНИПУ_{DateTime.Now:yyyy-MM-dd}.zip"
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при генерации расписания");
                return Content($"❌ Ошибка при создании расписания: {ex.Message}\n\n" +
                             $"Детали: {ex.StackTrace}");
            }
        }

        // ===============================================
        // 🎨 СОЗДАНИЕ ШАБЛОНА EXCEL
        // ===============================================
        private ExcelPackage CreateExcelTemplate()
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            var package = new ExcelPackage();
            var worksheet = package.Workbook.Worksheets.Add("Расписание");

            // 🔹 ПОЛУЧАЕМ ГРУППЫ ИЗ БД И СОРТИРУЕМ
            var groups = GetFilteredGroups();
            int totalGroups = groups.Count;

            // 🔹 ЗАГОЛОВКИ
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

            int baseRightStartCol = totalGroups + 4;
            int rightStartCol = baseRightStartCol - 2;
            int rightEndCol = rightStartCol + 4;

            worksheet.Cells[2, rightStartCol, 2, rightEndCol].Merge = true;
            worksheet.Cells[2, rightStartCol].Value = "УТВЕРЖДАЮ:";
            worksheet.Cells[3, rightStartCol, 3, rightEndCol].Merge = true;
            worksheet.Cells[3, rightStartCol].Value = "директор ЧФ ПНИПУ";
            worksheet.Cells[4, rightStartCol, 4, rightEndCol].Merge = true;
            worksheet.Cells[4, rightStartCol].Value = "_______________________ Н.М. Куликов";
            worksheet.Cells[5, rightStartCol, 5, rightEndCol].Merge = true;
            worksheet.Cells[5, rightStartCol].Value = "\"__13__\"___января_____     2025 г.";

            // 🔹 ЗАГОЛОВКИ ТАБЛИЦЫ
            worksheet.Cells[8, 1, 8, 3].Merge = true;
            worksheet.Cells[8, 1].Value = "группа";

            for (int i = 0; i < totalGroups; i++)
            {
                worksheet.Cells[8, 4 + i, 9, 4 + i].Merge = true;
                worksheet.Cells[8, 4 + i].Value = groups[i];
            }

            worksheet.Cells[8, rightStartCol + 2, 8, rightEndCol].Merge = true;
            worksheet.Cells[8, rightStartCol + 2].Value = "группа";
            worksheet.Cells[9, 1, 9, 3].Merge = true;
            worksheet.Cells[9, 1].Value = "время";
            worksheet.Cells[9, rightStartCol + 2, 9, rightEndCol].Merge = true;
            worksheet.Cells[9, rightStartCol + 2].Value = "время";

            // 🔹 ОСНОВНОЕ ФОРМАТИРОВАНИЕ
            using (var range = worksheet.Cells[1, 1, 113, rightEndCol])
            {
                range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                range.Style.WrapText = true;
                range.Style.Font.Bold = true;
                range.Style.Font.Name = "Bookman Old Style";
            }

            using (var range = worksheet.Cells[2, rightStartCol, 5, rightStartCol])
            {
                range.Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
                range.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
            }

            // 🔹 ДНИ НЕДЕЛИ И РАСПИСАНИЕ ПАР
            string[] daysOfWeek = { "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота" };
            string[] pairTimes = new[]
            {
                "8:00-9:30",
                "9:40-11:10",
                "11:20-12:50",
                "13:20-14:50",
                "15:00-16:30",
                "16:40-18:10",
                "18:20-19:50"
            };

            int startRow = 10;
            int rowsPerDay = 14; // 7 пар × 2 строки (1 и 2 неделя)
            int gapBetweenDays = 1; // Пропуск между днями

            for (int day = 0; day < 6; day++)
            {
                int currentRow = startRow + day * (rowsPerDay + gapBetweenDays);

                // 🔹 ДЕНЬ НЕДЕЛИ (объединяем 14 строк)
                worksheet.Cells[currentRow, 1, currentRow + rowsPerDay - 1, 1].Merge = true;
                worksheet.Cells[currentRow, 1].Value = daysOfWeek[day];
                worksheet.Cells[currentRow, 1].Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                worksheet.Cells[currentRow, 1].Style.TextRotation = 90; // Вертикальный текст

                // 🔹 НОМЕРА ПАР И ВРЕМЯ
                for (int pair = 0; pair < 7; pair++)
                {
                    int pairRow1 = currentRow + pair * 2;     // Строка для 1 недели
                    int pairRow2 = currentRow + pair * 2 + 1; // Строка для 2 недели

                    // Номер пары
                    worksheet.Cells[pairRow1, 2, pairRow2, 2].Merge = true;
                    worksheet.Cells[pairRow1, 2].Value = pair + 1;

                    // Время пары
                    worksheet.Cells[pairRow1, 3, pairRow2, 3].Merge = true;
                    worksheet.Cells[pairRow1, 3].Value = pairTimes[pair];
                }

                // 🔹 ПРАВАЯ ЧАСТЬ (для второй половины групп)
                int rightStartRow = currentRow;
                for (int pair = 0; pair < 7; pair++)
                {
                    int pairRow1 = rightStartRow + pair * 2;     // Строка для 1 недели
                    int pairRow2 = rightStartRow + pair * 2 + 1; // Строка для 2 недели

                    // Номер пары (правая часть)
                    worksheet.Cells[pairRow1, rightStartCol + 2, pairRow2, rightStartCol + 2].Merge = true;
                    worksheet.Cells[pairRow1, rightStartCol + 2].Value = pair + 1;

                    // Время пары (правая часть)
                    worksheet.Cells[pairRow1, rightStartCol + 3, pairRow2, rightStartCol + 3].Merge = true;
                    worksheet.Cells[pairRow1, rightStartCol + 3].Value = pairTimes[pair];
                }
            }

            // 🔹 НАСТРОЙКА ШИРИНЫ КОЛОНОК
            worksheet.Column(1).Width = 12;  // День недели (уже из-за вертикального текста)
            worksheet.Column(2).Width = 8;   // Номер пары
            worksheet.Column(3).Width = 12;  // Время

            for (int i = 4; i < rightEndCol - 4; i++)
            {
                worksheet.Column(i).Width = 95.89;
            }

            worksheet.Cells.AutoFitColumns();

            return package;
        }

        // ===============================================
        // 📊 ЗАПОЛНЕНИЕ ДАННЫМИ ИЗ БД
        // ===============================================
        private void FillScheduleWithData(ExcelWorksheet worksheet)
        {
            try
            {
                // 🔹 ПОЛУЧАЕМ ДАННЫЕ ИЗ БД
                var scheduleData = GetScheduleDataFromDatabase();
                var groups = GetFilteredGroups();

                if (!groups.Any())
                {
                    _logger.LogWarning("⚠️ Не найдено групп с фильтром '1бЧФ'");
                    return;
                }

                var groupColumns = new Dictionary<string, int>();
                for (int i = 0; i < groups.Count; i++)
                {
                    groupColumns[groups[i]] = 4 + i;
                }

                int totalGroups = groups.Count;
                int baseRightStartCol = totalGroups + 4;
                int rightStartCol = baseRightStartCol - 2;
                int rightColumnOffset = rightStartCol + 2 - 4;

                // 🔹 ГРУППИРУЕМ ЗАНЯТИЯ ПО ДНЮ, ПАРЕ, ГРУППЕ И НЕДЕЛЕ
                var scheduleByDayPairGroupWeek = scheduleData.ScheduleItems?
                    .GroupBy(x => new
                    {
                        Day = x.DayOfWeek,
                        Pair = x.PairNumber,
                        Group = x.GroupName,
                        Week = x.IsFirstWeek ? 1 : 2
                    })
                    .ToDictionary(
                        g => (g.Key.Day, g.Key.Pair, g.Key.Group, g.Key.Week),
                        g => g.FirstOrDefault()
                    ) ?? new Dictionary<(int Day, int Pair, string Group, int Week), ScheduleItem>();

                // 🔹 СТРУКТУРА ДНЕЙ
                int startRow = 10;
                int rowsPerDay = 14; // 7 пар × 2 строки
                int gapBetweenDays = 1;

                // 🔹 ЗАПОЛНЯЕМ ДАННЫЕ ДЛЯ КАЖДОГО ДНЯ
                for (int day = 1; day <= 6; day++)
                {
                    int currentRow = startRow + (day - 1) * (rowsPerDay + gapBetweenDays);

                    // 🔹 ЛЕВАЯ ЧАСТЬ (группы)
                    for (int pair = 1; pair <= 7; pair++)
                    {
                        int rowWeek1 = currentRow + (pair - 1) * 2;     // 1 неделя
                        int rowWeek2 = currentRow + (pair - 1) * 2 + 1; // 2 неделя

                        foreach (var group in groups)
                        {
                            var keyWeek1 = (day, pair, group, 1);
                            var keyWeek2 = (day, pair, group, 2);

                            bool hasWeek1 = scheduleByDayPairGroupWeek.TryGetValue(keyWeek1, out var itemWeek1) && itemWeek1 != null;
                            bool hasWeek2 = scheduleByDayPairGroupWeek.TryGetValue(keyWeek2, out var itemWeek2) && itemWeek2 != null;

                            int col = groupColumns[group];

                            // Если предмет одинаковый в обе недели - объединяем ячейки
                            if (hasWeek1 && hasWeek2 &&
                                itemWeek1.SubjectName == itemWeek2.SubjectName &&
                                itemWeek1.TeacherName == itemWeek2.TeacherName &&
                                itemWeek1.Classroom == itemWeek2.Classroom)
                            {
                                worksheet.Cells[rowWeek1, col, rowWeek2, col].Merge = true;
                                worksheet.Cells[rowWeek1, col].Value = FormatScheduleCell(itemWeek1);
                            }
                            else
                            {
                                // Заполняем отдельно для каждой недели
                                if (hasWeek1)
                                {
                                    worksheet.Cells[rowWeek1, col].Value = FormatScheduleCell(itemWeek1);
                                }
                                if (hasWeek2)
                                {
                                    worksheet.Cells[rowWeek2, col].Value = FormatScheduleCell(itemWeek2);
                                }
                            }
                        }
                    }

                    // 🔹 ПРАВАЯ ЧАСТЬ (для второй половины групп)
                    int rightStartRow = currentRow;
                    for (int pair = 1; pair <= 7; pair++)
                    {
                        int rowWeek1 = rightStartRow + (pair - 1) * 2;     // 1 неделя
                        int rowWeek2 = rightStartRow + (pair - 1) * 2 + 1; // 2 неделя

                        foreach (var group in groups)
                        {
                            var keyWeek1 = (day, pair, group, 1);
                            var keyWeek2 = (day, pair, group, 2);

                            bool hasWeek1 = scheduleByDayPairGroupWeek.TryGetValue(keyWeek1, out var itemWeek1) && itemWeek1 != null;
                            bool hasWeek2 = scheduleByDayPairGroupWeek.TryGetValue(keyWeek2, out var itemWeek2) && itemWeek2 != null;

                            int col = groupColumns[group] + rightColumnOffset;

                            // Если предмет одинаковый в обе недели - объединяем ячейки
                            if (hasWeek1 && hasWeek2 &&
                                itemWeek1.SubjectName == itemWeek2.SubjectName &&
                                itemWeek1.TeacherName == itemWeek2.TeacherName &&
                                itemWeek1.Classroom == itemWeek2.Classroom)
                            {
                                worksheet.Cells[rowWeek1, col, rowWeek2, col].Merge = true;
                                worksheet.Cells[rowWeek1, col].Value = FormatScheduleCell(itemWeek1);
                            }
                            else
                            {
                                // Заполняем отдельно для каждой недели
                                if (hasWeek1)
                                {
                                    worksheet.Cells[rowWeek1, col].Value = FormatScheduleCell(itemWeek1);
                                }
                                if (hasWeek2)
                                {
                                    worksheet.Cells[rowWeek2, col].Value = FormatScheduleCell(itemWeek2);
                                }
                            }
                        }
                    }
                }

                _logger.LogInformation($"✅ Данные успешно заполнены в Excel: {scheduleData.ScheduleItems.Count} занятий");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при заполнении данных в Excel");
            }
        }

        // ===============================================
        // 🗃️ ПОЛУЧЕНИЕ ДАННЫХ ДЛЯ РАСПИСАНИЯ ИЗ БД
        // ===============================================
        private ScheduleDataForExcel GetScheduleDataFromDatabase()
        {
            var scheduleData = new ScheduleDataForExcel();

            try
            {
                // Получаем связи из БД
                var dtgList = _context.DisciplineTeacherGroups
                    .Include(dtg => dtg.Discipline)
                    .Include(dtg => dtg.Teacher)
                    .Include(dtg => dtg.Group)
                    .Include(dtg => dtg.Auditorium)
                    .ToList();

                // Преобразуем в ScheduleItems (временная логика распределения)
                scheduleData.ScheduleItems = dtgList.Select((dtg, index) => new ScheduleItem
                {
                    DayOfWeek = (index % 6) + 1, // 1-6 (временная логика)
                    PairNumber = (index % 7) + 1, // 1-7 (временная логика)
                    GroupName = dtg.Group?.Name ?? "",
                    SubjectName = dtg.Discipline?.Name ?? "",
                    TeacherName = dtg.Teacher?.FullName ?? "",
                    Classroom = dtg.Auditorium?.Name ?? "101"
                }).ToList();

                // Заполняем базовые свойства
                scheduleData.Groups = dtgList
                    .Select(dtg => dtg.Group?.Name)
                    .Where(name => !string.IsNullOrEmpty(name))
                    .Distinct()
                    .ToList()!;

                scheduleData.Teachers = dtgList
                    .Select(dtg => dtg.Teacher?.FullName)
                    .Where(name => !string.IsNullOrEmpty(name))
                    .Distinct()
                    .ToList()!;

                // 🔹 Disciplines оставляем пустым, так как он не используется в новой логике
                scheduleData.Disciplines = new List<object>();

                _logger.LogInformation($"✅ Получены данные из БД: {scheduleData.ScheduleItems.Count} занятий, " +
                                      $"{scheduleData.Groups.Count} групп, " +
                                      $"{scheduleData.Teachers.Count} преподавателей");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при получении данных из БД");
            }

            return scheduleData;
        }

        // ===============================================
        // 🚫 ЗАГРУЗКА ОГРАНИЧЕНИЙ ДОСТУПНОСТИ ПРЕПОДАВАТЕЛЕЙ
        // ===============================================
        private (
            Dictionary<string, HashSet<(int week, int day, int pair)>> Forbidden,
            Dictionary<string, HashSet<(int week, int day, int pair)>> Mandatory,
            Dictionary<string, HashSet<(int week, int day, int pair)>> NotRecommended,
            Dictionary<string, HashSet<(int week, int day, int pair)>> Preferred
        ) LoadTeacherRestrictions(universitydbContext ctx = null)
        {
            ctx ??= _context;
            var forbidden = new Dictionary<string, HashSet<(int week, int day, int pair)>>();
            var mandatory = new Dictionary<string, HashSet<(int week, int day, int pair)>>();
            var notRecommended = new Dictionary<string, HashSet<(int week, int day, int pair)>>();
            var preferred = new Dictionary<string, HashSet<(int week, int day, int pair)>>();

            var teachers = ctx.Teachers.ToDictionary(t => t.Id, t => t.FullName);

            var allSlots = ctx.TeacherAvailabilities
                .Where(a => a.Status == 1 || a.Status == 2 || a.Status == 4 || a.Status == 5)
                .ToList();

            foreach (var slot in allSlots)
            {
                if (!teachers.TryGetValue(slot.TeacherId, out var teacherName))
                    continue;

                switch (slot.Status)
                {
                    case 1:
                        if (!forbidden.ContainsKey(teacherName))
                            forbidden[teacherName] = new HashSet<(int week, int day, int pair)>();
                        forbidden[teacherName].Add((slot.Week, slot.Day, slot.Pair));
                        break;
                    case 2:
                        if (!notRecommended.ContainsKey(teacherName))
                            notRecommended[teacherName] = new HashSet<(int week, int day, int pair)>();
                        notRecommended[teacherName].Add((slot.Week, slot.Day, slot.Pair));
                        break;
                    case 4:
                        if (!preferred.ContainsKey(teacherName))
                            preferred[teacherName] = new HashSet<(int week, int day, int pair)>();
                        preferred[teacherName].Add((slot.Week, slot.Day, slot.Pair));
                        break;
                    case 5:
                        if (!mandatory.ContainsKey(teacherName))
                            mandatory[teacherName] = new HashSet<(int week, int day, int pair)>();
                        mandatory[teacherName].Add((slot.Week, slot.Day, slot.Pair));
                        break;
                }
            }

            _logger.LogInformation($"Загружено: запрет={forbidden.Count}пр, не рек-ся={notRecommended.Count}пр, желат={preferred.Count}пр, обязательно={mandatory.Count}пр");
            return (forbidden, mandatory, notRecommended, preferred);
        }

        // ===============================================
        // 🎯 ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ
        // ===============================================
        private List<string> GetFilteredGroups()
        {
            // Сначала получаем все группы из БД
            var allGroups = _context.Groups
                .Where(g => g.Name.Contains("1бЧФ"))
                .Select(g => g.Name)
                .ToList(); // Выполняем запрос к БД

            // Затем фильтруем и сортируем в памяти
            return allGroups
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
        }

        private string FormatScheduleCell(ScheduleItem item)
        {
            if (item == null) return string.Empty;

            var parts = new List<string>();

            if (!string.IsNullOrEmpty(item.SubjectName))
                parts.Add(item.SubjectName);

            if (!string.IsNullOrEmpty(item.TeacherName))
                parts.Add(item.TeacherName);

            if (!string.IsNullOrEmpty(item.Classroom))
                parts.Add($"ауд. {item.Classroom}");

            return string.Join("\n", parts);
        }

        private int? ExtractNumberBetweenDashes(string groupName)
        {
            if (string.IsNullOrEmpty(groupName))
                return null;

            var parts = groupName.Split('-');
            if (parts.Length >= 3 && int.TryParse(parts[1], out int number))
            {
                return number;
            }
            return null;
        }

        // ===============================================
        // 📊 СКАЧАТЬ ВСЕ ТАБЛИЦЫ ИЗ БД
        // ===============================================
        [HttpGet]
        public async Task<IActionResult> DownloadAllTablesExcel()
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var package = new ExcelPackage();

            void AddWorksheet<T>(string name, List<T> data)
            {
                var ws = package.Workbook.Worksheets.Add(name);
                var props = typeof(T).GetProperties();
                for (int i = 0; i < props.Length; i++)
                    ws.Cells[1, i + 1].Value = props[i].Name;
                for (int i = 0; i < data.Count; i++)
                    for (int j = 0; j < props.Length; j++)
                        ws.Cells[i + 2, j + 1].Value = props[j].GetValue(data[i])?.ToString();
            }

            AddWorksheet("Teachers", _context.Teachers.ToList());
            AddWorksheet("Groups", _context.Groups.ToList());
            AddWorksheet("Disciplines", _context.Disciplines.ToList());
            AddWorksheet("Departments", _context.Departments.ToList());
            AddWorksheet("Auditoria", _context.Auditoria.ToList());
            AddWorksheet("DisciplineTeacherGroup", _context.DisciplineTeacherGroups.ToList());

            var bytes = package.GetAsByteArray();
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Все_таблицы.xlsx");
        }
        // WebApplication/Controllers/HomeController.cs

        [HttpGet]
        public IActionResult CheckData()
        {
            try
            {
                var disciplines = _context.Disciplines
                    .Include(d => d.Teacher)
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Group)
                    .ToList();

                var result = new List<string>();

                foreach (var disc in disciplines)
                {
                    var groups = disc.DisciplineTeacherGroups
                        .Select(dtg => dtg.Group?.Name)
                        .Where(name => !string.IsNullOrEmpty(name))
                        .ToList();

                    result.Add($"Дисциплина: {disc.Name} | Часы: {disc.Hours} | Преподаватель: {disc.Teacher?.FullName} | Группы: {string.Join(", ", groups)}");
                }

                return Content(string.Join("\n", result));
            }
            catch (Exception ex)
            {
                return Content($"Ошибка: {ex.Message}");
            }
        }


        // WebApplication/Controllers/HomeController.cs

        [HttpGet]
        public IActionResult CheckWeeklyWorkload()
        {
            try
            {
                var allDtg = _context.Disciplines
                    .Include(d => d.Teacher)
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Group)
                    .SelectMany(d => d.DisciplineTeacherGroups)
                    .ToList();

                var weeksInSemester = 18;
                var result = new List<string>();

                result.Add("=== РАСЧЕТ НЕДЕЛЬНОЙ НАГРУЗКИ ===");
                result.Add($"Недель в семестре: {weeksInSemester}");
                result.Add("");

                foreach (var dtg in allDtg.Take(30)) // Покажем первые 30 для примера
                {
                    var teacherName = dtg.Teacher?.FullName ?? "Неизвестно";
                    var disciplineName = dtg.Discipline?.Name ?? "Неизвестно";
                    var groupName = dtg.Group?.Name ?? "Неизвестно";
                    var totalHours = dtg.Discipline?.Hours ?? 0;

                    var weeklyHours = (int)Math.Ceiling((double)totalHours / weeksInSemester);
                    weeklyHours = Math.Min(weeklyHours, 4); // Ограничение 4 часа в неделю
                    var hoursForTwoWeeks = weeklyHours * 2;

                    result.Add($"Дисциплина: {disciplineName.PadRight(50)} | Всего часов: {totalHours.ToString().PadLeft(3)} | Недельных часов: {weeklyHours.ToString().PadLeft(2)} | За 2 недели: {hoursForTwoWeeks.ToString().PadLeft(2)} | Преподаватель: {teacherName.PadRight(20)} | Группа: {groupName}");
                }

                return Content(string.Join("\n", result));
            }
            catch (Exception ex)
            {
                return Content($"Ошибка: {ex.Message}");
            }
        }



        // WebApplication/Controllers/HomeController.cs

        [HttpGet]
        public IActionResult CheckGroups()
        {
            try
            {
                var allGroups = _context.Groups.Select(g => g.Name).ToList();

                var dayGroups = allGroups.Where(g => g.Contains("1бЧФ") && !g.Contains("1бзЧФ")).ToList();
                var eveningGroups = allGroups.Where(g => g.Contains("1бзЧФ")).ToList();
                var otherGroups = allGroups.Except(dayGroups).Except(eveningGroups).ToList();

                var result = new List<string>();

                result.Add("=== РАСПРЕДЕЛЕНИЕ ГРУПП ===");
                result.Add($"Всего групп: {allGroups.Count}");
                result.Add($"Дневные группы (1бЧФ): {dayGroups.Count}");
                result.Add($"Вечерние группы (1бзЧФ): {eveningGroups.Count}");
                result.Add($"Другие группы: {otherGroups.Count}");
                result.Add("");

                result.Add("--- ДНЕВНЫЕ ГРУППЫ ---");
                foreach (var group in dayGroups.OrderBy(g => g))
                {
                    result.Add(group);
                }

                result.Add("");
                result.Add("--- ВЕЧЕРНИЕ ГРУППЫ ---");
                foreach (var group in eveningGroups.OrderBy(g => g))
                {
                    result.Add(group);
                }

                return Content(string.Join("\n", result));
            }
            catch (Exception ex)
            {
                return Content($"Ошибка: {ex.Message}");
            }
        }



        // WebApplication/Controllers/HomeController.cs

        [HttpGet]
        public IActionResult DebugEveningGroups()
        {
            try
            {
                var allGroups = _context.Groups.Select(g => g.Name).ToList();
                var eveningGroups = allGroups.Where(g => g.Contains("1бзЧФ")).ToList();

                var result = new List<string>();
                result.Add("=== ВЕЧЕРНИЕ ГРУППЫ В БАЗЕ ДАННЫХ ===");

                foreach (var group in eveningGroups.OrderBy(g => g))
                {
                    result.Add(group);

                    // Проверим, есть ли дисциплины для этой группы
                    var disciplinesCount = _context.DisciplineTeacherGroups
                        .Include(dtg => dtg.Group)
                        .Include(dtg => dtg.Discipline)
                        .Where(dtg => dtg.Group.Name == group)
                        .Count();

                    result.Add($"   └── Дисциплин: {disciplinesCount}");
                }

                return Content(string.Join("\n", result));
            }
            catch (Exception ex)
            {
                return Content($"Ошибка: {ex.Message}");
            }
        }

        [HttpGet]
        public IActionResult GenerateSchedule()
        {
            var teachers = _context.Teachers.ToList();
            var groups = _context.Groups.Select(g => g.Name).ToList();
            var dayGroups = groups.Where(g => g.Contains("1бЧФ") && !g.Contains("1бзЧФ")).ToList();
            var eveningGroups = groups.Where(g => g.Contains("1бзЧФ")).ToList();

            var disciplines = _context.Disciplines
                .Include(d => d.DisciplineTeacherGroups)
                    .ThenInclude(dtg => dtg.Teacher)
                .Include(d => d.DisciplineTeacherGroups)
                    .ThenInclude(dtg => dtg.Group)
                .Include(d => d.DisciplineTeacherGroups)
                    .ThenInclude(dtg => dtg.Auditorium)
                .ToList();

            if (!groups.Any() || !disciplines.Any())
                return Content("Недостаточно данных.");

            var scheduleData = new ScheduleData
            {
                Disciplines = disciplines,
                Teachers = teachers.Select(t => t.FullName).ToList(),
                Groups = groups
            };

            var config = new ScheduleConfig
            {
                TotalDays = 12,
                PairsPerDay = 7,
                MaxLecturesPerDay = 6,
                MaxLecturesPerTeacherPerDay = 4,
                WeeksInSemester = 18
            };

            var generatorLogger = LoggerFactory
                .Create(builder => builder.AddConsole())
                .CreateLogger<ScheduleGenerator>();
            var evaluatorLogger = LoggerFactory
                .Create(builder => builder.AddConsole())
                .CreateLogger<ScheduleEvaluator>();

            var generator = new ScheduleGenerator(generatorLogger);
            var evaluator = new ScheduleEvaluator(evaluatorLogger);

            var (teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred) = LoadTeacherRestrictions();

            var maxVariants = 10;
            var maxAttempts = 60;
            var scoredSchedules = new List<ScoredSchedule>();

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                var linked = generator.GenerateLinkedSchedules(scheduleData, config, dayGroups, eveningGroups, teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred);
                var evalResult = evaluator.Evaluate(linked, config);

                scoredSchedules.Add(new ScoredSchedule
                {
                    Schedule = linked.DaySchedule,
                    Score = evalResult.TotalScore,
                    AttemptNumber = attempt + 1,
                    CriticalViolations = evalResult.CriticalViolations.Select(v => v.Description).ToList(),
                    NotPlacedLessons = linked.NotPlacedLessons,
                    UnplacedItems = linked.UnplacedItems
                });

                if (scoredSchedules.Count(s => s.CriticalViolations.Count == 0) >= maxVariants)
                    break;
            }

            // Sort by score (best first), take top 10
            scoredSchedules = scoredSchedules
                .OrderByDescending(s => s.Score)
                .ThenBy(s => s.CriticalViolations.Count)
                .Take(maxVariants)
                .ToList();

            // Best schedule for display
            var bestLinked = scoredSchedules.FirstOrDefault();
            var bestDaySchedule = bestLinked?.Schedule ?? new Schedule();
            var bestEveningSchedule = new Schedule();

            // Save best to Session for display/download
            HttpContext.Session.SetString(
                "CurrentSchedule",
                JsonSerializer.Serialize(bestDaySchedule)
            );
            HttpContext.Session.SetObject("DaySchedule", bestDaySchedule);
            HttpContext.Session.SetObject("EveningSchedule", bestEveningSchedule);
            if (bestLinked != null)
            {
                var bestEval = evaluator.Evaluate(
                    new LinkedSchedules { DaySchedule = bestDaySchedule, EveningSchedule = bestEveningSchedule },
                    config);
                HttpContext.Session.SetObject("BestEvaluation", bestEval);
            }
            HttpContext.Session.SetObject("DayGroups", dayGroups);
            HttpContext.Session.SetObject("EveningGroups", eveningGroups);

            // Store variant summaries as JSON for UI
            var variantSummaries = scoredSchedules.Select((s, i) => new
            {
                number = s.AttemptNumber,
                score = s.Score,
                conflicts = s.CriticalViolations.Count
            }).ToList();
            ViewBag.VariantSummariesJson = JsonSerializer.Serialize(variantSummaries);
            ViewBag.BestVariant = scoredSchedules.FirstOrDefault()?.AttemptNumber ?? 1;

            // Valid pairs
            var validPairs = new HashSet<string>();
            foreach (var d in disciplines)
                foreach (var dtg in d.DisciplineTeacherGroups)
                    if (dtg.Group != null)
                        validPairs.Add($"{d.Name}|{dtg.Group.Name}");

            var vm = new ScheduleDisplayViewModel
            {
                DaySchedule = bestDaySchedule,
                EveningSchedule = bestEveningSchedule,
                DayGroups = dayGroups,
                EveningGroups = eveningGroups,
                AllTeachers = teachers.Select(t => t.FullName).ToList(),
                ValidDisciplineGroupPairs = validPairs,
                UnplacedItems = bestLinked?.UnplacedItems ?? new List<UnplacedItem>()
            };

            ViewBag.ScoredSchedules = scoredSchedules;

            return View("GeneratedSchedule", vm);

        }


        [HttpPost]
        public IActionResult StartGeneration(int semester)
        {
            CleanupStaleCaches();
            var progressId = Guid.NewGuid();
            GenProgressStore[progressId] = new GenerationProgress();

            Task.Run(() => RunGeneration(progressId, semester));

            return Json(new { progressId = progressId.ToString() });
        }

        [HttpGet]
        public IActionResult GetGenerationProgress(Guid progressId)
        {
            if (GenProgressStore.TryGetValue(progressId, out var progress))
            {
                return Json(new
                {
                    percent = progress.Percent,
                    currentOuter = progress.CurrentOuter,
                    totalOuter = progress.TotalOuter,
                    isCompleted = progress.IsCompleted,
                    isRunning = progress.IsRunning,
                    resultUrl = progress.ResultUrl,
                    error = progress.Error
                });
            }
            return Json(new { isCompleted = true, isRunning = false, error = "Прогресс не найден" });
        }

        [HttpGet]
        public IActionResult ViewGeneratedSchedule(Guid progressId)
        {
            if (!GenResultCache.TryGetValue(progressId, out var vm))
                return Content("Результаты не найдены. Возможно, генерация ещё не завершена.");
            if (vm.Variants.Any())
            {
                HttpContext.Session.SetString("CurrentSchedule", JsonSerializer.Serialize(vm.Variants[0].Schedule));
                HttpContext.Session.SetObject("DaySchedule", vm.Variants[0].Schedule);
                HttpContext.Session.SetObject("EveningSchedule", new Schedule());
            }
            return View("GeneratedSchedule", new ScheduleDisplayViewModel
            {
                DaySchedule = vm.Variants.FirstOrDefault()?.Schedule ?? new Schedule(),
                DayGroups = vm.Groups,
                AllTeachers = vm.Teachers,
                UnplacedItems = vm.Variants.FirstOrDefault()?.UnplacedItems ?? new List<UnplacedItem>()
            });
        }

        private static void CleanupStaleCaches()
        {
            var cutoff = DateTime.UtcNow.AddMinutes(-30);
            var stale = GenProgressStore.Where(kv => kv.Value.CreatedAt < cutoff).Select(kv => kv.Key).ToList();
            foreach (var key in stale)
            {
                GenProgressStore.TryRemove(key, out _);
                GenResultCache.TryRemove(key, out _);
            }
        }

        private void RunGeneration(Guid progressId, int semester)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var ctx = scope.ServiceProvider.GetRequiredService<universitydbContext>();
                var logFactory = scope.ServiceProvider.GetRequiredService<ILoggerFactory>();
                var genLog = logFactory.CreateLogger<ScheduleGenerator>();

                var teachers = ctx.Teachers.ToList();
                var allGroups = ctx.Groups.Select(g => g.Name).ToList();
                var groups = allGroups.Where(g => g.Contains("1бЧФ") && !g.Contains("1бзЧФ")).ToList();

                var disciplines = ctx.Disciplines
                    .Where(d => d.Semester == semester)
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Teacher)
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Group)
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Auditorium)
                    .ToList();

                if (!groups.Any() || !disciplines.Any())
                {
                    GenProgressStore[progressId].Error = "Недостаточно данных.";
                    GenProgressStore[progressId].IsCompleted = true;
                    GenProgressStore[progressId].IsRunning = false;
                    return;
                }

                var scheduleData = new ScheduleData
                {
                    Disciplines = disciplines,
                    Teachers = teachers.Select(t => t.FullName).ToList(),
                    Groups = allGroups
                };

                var config = new ScheduleConfig
                {
                    TotalDays = 12,
                    PairsPerDay = 7,
                    MaxLecturesPerDay = 6,
                    MaxLecturesPerTeacherPerDay = 4,
                    WeeksInSemester = 18
                };

                var generator = new ScheduleGenerator(genLog);
                var (teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred) = LoadTeacherRestrictions(ctx);

                int globalSeed = new Random().Next(0, 1000000);
                var allVariants = new List<ScoredSchedule>();
                int maxOuterAttempts = 60;

                for (int outerAttempt = 0; outerAttempt < maxOuterAttempts; outerAttempt++)
                {
                    var linked = generator.GenerateLinkedSchedules(
                        scheduleData, config, groups, new List<string>(),
                        teacherRestrictions, teacherMandatory, teacherNotRecommended, teacherPreferred,
                        globalSeed + outerAttempt);

                    var schedule = linked.DaySchedule;
                    if (schedule?.GroupSchedules != null && schedule.GroupSchedules.Any())
                    {
                        allVariants.Add(new ScoredSchedule
                        {
                            Schedule = schedule,
                            Score = 1000 - linked.NotPlacedLessons.Count * 50,
                            AttemptNumber = outerAttempt + 1,
                            NotPlacedLessons = linked.NotPlacedLessons,
                            UnplacedItems = linked.UnplacedItems
                        });
                    }

                    var p = GenProgressStore[progressId];
                    p.CurrentOuter = outerAttempt + 1;
                }

                var best = allVariants
                    .OrderByDescending(v => v.Score)
                    .ThenBy(v => v.AttemptNumber)
                    .Take(10)
                    .ToList();

                if (!best.Any())
                {
                    GenProgressStore[progressId].Error = "Не удалось сгенерировать ни одного варианта.";
                    GenProgressStore[progressId].IsCompleted = true;
                    GenProgressStore[progressId].IsRunning = false;
                    return;
                }

                var vm = new MultiVariantResult
                {
                    Variants = best,
                    Groups = groups,
                    Teachers = teachers.Select(t => t.FullName).ToList(),
                    Semester = semester
                };

                GenResultCache[progressId] = vm;
                var progress = GenProgressStore[progressId];
                progress.IsCompleted = true;
                progress.IsRunning = false;
                progress.ResultUrl = $"/Home/ViewGeneratedSchedule?progressId={progressId}";
            }
            catch (Exception ex)
            {
                var p = GenProgressStore[progressId];
                p.Error = ex.ToString();
                p.IsCompleted = true;
                p.IsRunning = false;
            }
        }

        [HttpGet]
        public IActionResult GetGroupSchedule(string group, int week = 0)
        {
            var json = HttpContext.Session.GetString("CurrentSchedule");
            if (string.IsNullOrEmpty(json))
                return Content("<div class='text-muted p-4 text-center'>Нет расписания в сессии.</div>");

            var schedule = JsonSerializer.Deserialize<Schedule>(json);
            if (schedule == null || !schedule.GroupSchedules.ContainsKey(group))
                return Content("<div class='text-muted p-4 text-center'>Нет данных для группы</div>");

            var data = schedule.GroupSchedules[group];
            // data: 12 days x 7 pairs. Week 0 = days 0-5, week 1 = days 6-11
            int dayOff = week * 6;
            var dayNames = new[] { "ПН", "ВТ", "СР", "ЧТ", "ПТ", "СБ" };
            var pairTimes = new[] { "8:00-9:30", "9:40-11:10", "11:20-12:50", "13:20-14:50", "15:00-16:30", "16:40-18:10", "18:20-19:50" };
            var sb = new StringBuilder();
            sb.Append("<table class='schedule-table' id='editableSchedule'><thead><tr><th style='width:36px'>Пара</th>");
            for (int d = 0; d < 6; d++)
                sb.Append($"<th style='width:40px'>{dayNames[d]}</th>");
            sb.Append("</tr></thead><tbody>");

            for (int p = 0; p < 7; p++)
            {
                sb.Append($"<tr data-day='0' data-pair='{p}' data-week='{week}'>");
                sb.Append($"<td class='pair-time-cell'><strong>{p + 1}</strong><br><small>{pairTimes[p]}</small></td>");
                for (int d = 0; d < 6; d++)
                {
                    var idx = dayOff + d;
                    var lesson = (idx < data.Count && p < data[idx].Count) ? (data[idx][p] ?? "") : "";
                    sb.Append($"<td class='lesson-cell' draggable='true' data-group='{group}' data-day='{d}' data-pair='{p}' data-week='{week}'>");
                    if (!string.IsNullOrWhiteSpace(lesson))
                        PrintLessonParts(sb, lesson);
                    else
                        sb.Append("<div class='empty-lesson'>—</div>");
                    sb.Append("</td>");
                }
                sb.Append("</tr>");
            }
            sb.Append("</tbody></table>");
            return Content(sb.ToString());
        }

        private void PrintLessonParts(StringBuilder sb, string lesson)
        {
            var parts = lesson.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                if (part.Contains("ауд.") || part.Contains("ауд"))
                    sb.Append($"<span class='laud'>{part}</span>");
                else if (part.Contains("(") && (part.Contains("1-") || part.Contains("2-")))
                    sb.Append($"<span class='lgroup'>{part}</span>");
                else if (part.Contains(" ") && part.Length > 25)
                    sb.Append($"<span class='lt'>{part}</span>");
                else
                    sb.Append($"<span class='ld'>{part}</span>");
            }
        }

        [HttpGet]
        public IActionResult GetTeacherSchedule(string teacher, int week = 0)
        {
            var json = HttpContext.Session.GetString("CurrentSchedule");
            if (string.IsNullOrEmpty(json))
                return Content("<div class='text-muted p-4 text-center'>Нет расписания в сессии.</div>");

            var schedule = JsonSerializer.Deserialize<Schedule>(json);
            if (schedule == null)
                return Content("<div class='text-muted p-4 text-center'>Нет данных</div>");

            int dayOff = week * 6;
            var dayNames = new[] { "ПН", "ВТ", "СР", "ЧТ", "ПТ", "СБ" };
            var pairTimes = new[] { "8:00-9:30", "9:40-11:10", "11:20-12:50", "13:20-14:50", "15:00-16:30", "16:40-18:10", "18:20-19:50" };
            var sb = new StringBuilder();
            sb.Append("<table class='schedule-table'><thead><tr><th style='width:36px'>Пара</th>");
            for (int d = 0; d < 6; d++)
                sb.Append($"<th style='width:40px'>{dayNames[d]}</th>");
            sb.Append("</tr></thead><tbody>");

            for (int p = 0; p < 7; p++)
            {
                sb.Append("<tr>");
                sb.Append($"<td class='pair-time-cell'><strong>{p + 1}</strong><br><small>{pairTimes[p]}</small></td>");
                for (int d = 0; d < 6; d++)
                {
                    var lessons = new List<string>();
                    var idx = dayOff + d;
                    foreach (var kv in schedule.GroupSchedules)
                    {
                        var g = kv.Key;
                        var data = kv.Value;
                        if (idx < data.Count && p < data[idx].Count)
                        {
                            var lesson = data[idx][p] ?? "";
                            if (!string.IsNullOrWhiteSpace(lesson) && lesson.Contains(teacher))
                                lessons.Add($"<span class='lgroup'>{g}:</span> {lesson}");
                        }
                    }
                    if (lessons.Any())
                        sb.Append($"<td class='lesson-cell' style='cursor:default'><span class='ld'>" + string.Join("<hr style='margin:2px 0'>", lessons) + "</span></td>");
                    else
                        sb.Append("<td class='lesson-cell empty-lesson' style='cursor:default'>—</td>");
                }
                sb.Append("</tr>");
            }
            sb.Append("</tbody></table>");
            return Content(sb.ToString());
        }

        [HttpGet]
        public IActionResult GetFullSchedule(string mode = "single", int week = 0)
        {
            var json = HttpContext.Session.GetString("CurrentSchedule");
            if (string.IsNullOrEmpty(json))
                return Content("<div class='text-muted p-4 text-center'>Нет расписания в сессии.</div>");

            var schedule = JsonSerializer.Deserialize<Schedule>(json);
            if (schedule == null)
                return Content("<div class='text-muted p-4 text-center'>Нет данных</div>");

            var groups = schedule.GroupSchedules.Keys
                .Where(g => g.Contains("1бЧФ") && !g.Contains("1бзЧФ"))
                .OrderByDescending(g => { var p = g.Split('-'); return p.Length >= 2 && int.TryParse(p[1], out int y) ? y : 0; })
                .ThenBy(g => g)
                .ToList();

            var dayNames = new[] { "ПН", "ВТ", "СР", "ЧТ", "ПТ", "СБ" };
            var pairTimes = new[] { "8:00-9:30", "9:40-11:10", "11:20-12:50", "13:20-14:50", "15:00-16:30", "16:40-18:10", "18:20-19:50" };
            var sb = new StringBuilder();

            sb.Append("<div style='margin-bottom:8px;display:flex;gap:8px;align-items:center;flex-wrap:wrap'>");
            sb.Append("<span style='font-size:13px;font-weight:600'>Группы:</span>");
            foreach (var g in groups)
            {
                int daysCount = schedule.GroupSchedules.TryGetValue(g, out var d) ? d.Count : 0;
                sb.Append($"<span style='font-size:11px;background:#e9ecef;padding:2px 8px;border-radius:4px;color:#6f42c1;font-weight:600' title='дней: {daysCount}'>{g}</span>");
                if (daysCount < 12)
                    sb.Append($"<span style='font-size:10px;color:#dc3545;font-weight:600'>⚠️{daysCount}дн</span>");
            }
            sb.Append("</div>");

            if (mode == "both")
            {
                // Both weeks stacked in each cell
                sb.Append("<table class='full-schedule-table' id='editableSchedule'><thead><tr><th style='width:36px'>Пара</th>");
                for (int d = 0; d < 6; d++)
                    sb.Append($"<th style='width:36px'>{dayNames[d]}</th>");
                sb.Append("</tr></thead><tbody>");
                for (int p = 0; p < 7; p++)
                {
                    sb.Append("<tr>");
                    sb.Append($"<td class='full-pair-cell'><strong>{p + 1}</strong><br><small>{pairTimes[p]}</small></td>");
                    for (int d = 0; d < 6; d++)
                    {
                        sb.Append($"<td class='full-lesson-cell' draggable='true' data-day='{d}' data-pair='{p}' style='padding:2px 4px !important;height:auto;min-height:80px'>");
                        // Week 1 (days 0-5)
                        sb.Append("<div class='week-block' data-week='0' style='border-bottom:1px dashed #adb5bd;padding:2px 0 4px 0;margin-bottom:2px'>");
                        sb.Append("<span style='font-size:9px;color:#198754;font-weight:600'>1 нед</span>");
                        var w1 = new List<string>();
                        foreach (var g in groups)
                            if (schedule.GroupSchedules.TryGetValue(g, out var data) && d < data.Count && p < data[d].Count)
                            { var l = data[d][p] ?? ""; if (!string.IsNullOrWhiteSpace(l)) w1.Add($"<span data-group='{g}'><span class='lgroup'>{g}:</span><span class='ld'>{l}</span></span>"); }
                        if (w1.Any()) sb.Append(string.Join("<hr style='margin:1px 0'>", w1));
                        else sb.Append("<span class='empty-lesson' style='font-size:11px'>—</span>");
                        sb.Append("</div>");
                        // Week 2 (days 6-11)
                        sb.Append("<div class='week-block' data-week='1' style='padding:2px 0'>");
                        sb.Append("<span style='font-size:9px;color:#dc3545;font-weight:600'>2 нед</span>");
                        var w2 = new List<string>();
                        int idx2 = 6 + d;
                        foreach (var g in groups)
                            if (schedule.GroupSchedules.TryGetValue(g, out var data) && idx2 < data.Count && p < data[idx2].Count)
                            { var l = data[idx2][p] ?? ""; if (!string.IsNullOrWhiteSpace(l)) w2.Add($"<span data-group='{g}'><span class='lgroup'>{g}:</span><span class='ld'>{l}</span></span>"); }
                        if (w2.Any()) sb.Append(string.Join("<hr style='margin:1px 0'>", w2));
                        else sb.Append("<span class='empty-lesson' style='font-size:11px'>—</span>");
                        sb.Append("</div>");
                        sb.Append("</td>");
                    }
                    sb.Append("</tr>");
                }
                sb.Append("</tbody></table>");
            }
            else
            {
                // Single week
                int dayOff = week * 6;
                sb.Append("<table class='full-schedule-table'><thead><tr><th style='width:36px'>Пара</th>");
                for (int d = 0; d < 6; d++)
                    sb.Append($"<th style='width:36px'>{dayNames[d]}</th>");
                sb.Append("</tr></thead><tbody>");
                for (int p = 0; p < 7; p++)
                {
                    sb.Append("<tr>");
                    sb.Append($"<td class='full-pair-cell'><strong>{p + 1}</strong><br><small>{pairTimes[p]}</small></td>");
                    for (int d = 0; d < 6; d++)
                    {
                        var cellParts = new List<string>();
                        int idx = dayOff + d;
                        foreach (var g in groups)
                            if (schedule.GroupSchedules.TryGetValue(g, out var data) && idx < data.Count && p < data[idx].Count)
                            {
                                var l = data[idx][p] ?? "";
                                if (!string.IsNullOrWhiteSpace(l))
                                    cellParts.Add($"<span data-group='{g}'><span class='lgroup'>{g}:</span><span class='ld'>{l}</span></span>");
                            }
                        sb.Append($"<td class='full-lesson-cell' draggable='true' data-day='{d}' data-pair='{p}' data-week='{week}'>");
                        if (cellParts.Any()) sb.Append(string.Join("<hr style='margin:1px 0'>", cellParts));
                        else sb.Append("<span class='empty-lesson'>—</span>");
                        sb.Append("</td>");
                    }
                    sb.Append("</tr>");
                }
                sb.Append("</tbody></table>");
            }

            return Content(sb.ToString());
        }

        private string GetEvaluationConflictsHtml(EvaluationResult evaluation)
        {
            var sb = new StringBuilder();
            sb.Append("<div class='conflict-panel'><h4>⚡ Конфликты</h4>");
            if (evaluation == null || (!evaluation.CriticalViolations.Any() && evaluation.TeacherConflicts == 0 && evaluation.AuditoriumConflicts == 0))
            {
                sb.Append("<ul class='conflict-list'><li class='info-ok'>✅ Конфликтов не обнаружено</li></ul>");
            }
            else
            {
                var teacherViolations = evaluation.CriticalViolations.Where(v => v.Type == "teacher").ToList();
                var auditoriumViolations = evaluation.CriticalViolations.Where(v => v.Type == "auditorium").ToList();

                if (teacherViolations.Any())
                {
                    sb.Append("<h5 style='margin:8px 0 4px;font-size:13px;color:#dc3545'>👤 Преподавательские конфликты</h5>");
                    sb.Append("<ul class='conflict-list'>");
                    foreach (var v in teacherViolations.Take(30))
                        sb.Append($"<li class='conflict-teacher'>{v.Description}</li>");
                    if (teacherViolations.Count > 30)
                        sb.Append($"<li>...и ещё {teacherViolations.Count - 30}</li>");
                    sb.Append("</ul>");
                }

                if (auditoriumViolations.Any())
                {
                    sb.Append("<h5 style='margin:8px 0 4px;font-size:13px;color:#dc3545'>🏫 Аудиторные конфликты</h5>");
                    sb.Append("<ul class='conflict-list'>");
                    foreach (var v in auditoriumViolations.Take(30))
                        sb.Append($"<li class='conflict-mismatch'>{v.Description}</li>");
                    if (auditoriumViolations.Count > 30)
                        sb.Append($"<li>...и ещё {auditoriumViolations.Count - 30}</li>");
                    sb.Append("</ul>");
                }

                sb.Append($"<p style='margin:6px 0 0;font-size:12px;color:#6c757d'>📊 Всего: {evaluation.TeacherConflicts} преподавательских, {evaluation.AuditoriumConflicts} аудиторных конфликтов</p>");
            }
            sb.Append("</div>");
            return sb.ToString();
        }

        private string GetConflictsHtml(Schedule schedule, List<string> groups)
        {
            var sb = new StringBuilder();
            sb.Append("<div class='conflict-panel'><h4>⚡ Конфликты</h4>");
            var conflicts = new List<string>();
            var teacherSlots = new Dictionary<string, HashSet<(int d, int p)>>();
            foreach (var g in groups)
            {
                if (!schedule.GroupSchedules.TryGetValue(g, out var data)) continue;
                for (int d = 0; d < data.Count; d++)
                    for (int p = 0; p < data[d].Count; p++)
                    {
                        var lesson = data[d][p] ?? "";
                        if (string.IsNullOrWhiteSpace(lesson)) continue;
                        foreach (var t in lesson.Split('\n'))
                        {
                            var tn = t.Trim();
                            if (string.IsNullOrWhiteSpace(tn)) continue;
                            if (!teacherSlots.ContainsKey(tn))
                                teacherSlots[tn] = new HashSet<(int d, int p)>();
                            if (!teacherSlots[tn].Add((d, p)))
                                conflicts.Add($"👤 {tn} — конфликт: дн.{(d % 6) + 1} п.{p + 1}");
                        }
                    }
            }
            if (!conflicts.Any())
                sb.Append("<ul class='conflict-list'><li class='info-ok'>✅ Конфликтов не обнаружено</li></ul>");
            else
            {
                sb.Append("<ul class='conflict-list'>");
                foreach (var c in conflicts.Take(50))
                    sb.Append($"<li class='conflict-teacher'>{c}</li>");
                if (conflicts.Count > 50)
                    sb.Append($"<li>...и ещё {conflicts.Count - 50}</li>");
                sb.Append("</ul>");
            }
            sb.Append("</div>");
            return sb.ToString();
        }


        // Новый метод для скачивания сгенерированного расписания
        [HttpGet]
        public IActionResult DownloadGeneratedSchedule()
        {
            try
            {
                var daySchedule = HttpContext.Session.GetObject<Schedule>("DaySchedule");
                var eveningSchedule = HttpContext.Session.GetObject<Schedule>("EveningSchedule");
                var dayGroups = HttpContext.Session.GetObject<List<string>>("DayGroups");
                var eveningGroups = HttpContext.Session.GetObject<List<string>>("EveningGroups");

                if (daySchedule == null && eveningSchedule == null)
                {
                    return Content("❌ Расписание не было сгенерировано. Сначала нажмите 'Сформировать расписание'.");
                }

                using var memoryStream = new MemoryStream();
                using (var archive = new System.IO.Compression.ZipArchive(memoryStream,
                    System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    if (daySchedule?.GroupSchedules.Any() == true && dayGroups != null)
                    {
                        var dayBytes = ExcelHelper.GenerateComplexScheduleExcel(daySchedule, dayGroups);
                        var dayEntry = archive.CreateEntry($"расписание_дневное_ЧФ_ПНИПУ_{DateTime.Now:yyyy-MM-dd}.xlsx");
                        using var entryStream = dayEntry.Open();
                        using var streamWriter = new MemoryStream(dayBytes);
                        streamWriter.CopyTo(entryStream);
                    }

                    if (eveningSchedule?.GroupSchedules.Any() == true && eveningGroups != null)
                    {
                        var eveningBytes = ExcelHelper.GenerateComplexScheduleExcel(eveningSchedule, eveningGroups);
                        var eveningEntry = archive.CreateEntry($"расписание_вечернее_ЧФ_ПНИПУ_{DateTime.Now:yyyy-MM-dd}.xlsx");
                        using var entryStream = eveningEntry.Open();
                        using var streamWriter = new MemoryStream(eveningBytes);
                        streamWriter.CopyTo(entryStream);
                    }
                }

                return File(memoryStream.ToArray(), "application/zip",
                    $"сгенерированные_расписания_ЧФ_ПНИПУ_{DateTime.Now:yyyy-MM-dd}.zip");
            }
            catch (Exception ex)
            {
                return Content($"❌ Ошибка при создании файла: {ex.Message}");
            }
        }


        [HttpPost]
        public IActionResult DownloadEditedScheduleExcel([FromBody] EditedSchedule schedule)
        {
            try
            {
                if (schedule == null)
                    return BadRequest("Расписание не передано");

                if (schedule.GroupSchedules == null || !schedule.GroupSchedules.Any())
                    return BadRequest("Пустое расписание");

                // 🔥 нормализация
                schedule.Normalize();

                // 🔥 проверка структуры
                if (!schedule.IsValid())
                    return BadRequest("Некорректная структура расписания");

                // 🔥 генерация Excel
                var bytes = ExcelHelper.GenerateExcelFromEditedSchedule(schedule);

                return File(
                    bytes,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    "Изменённое_расписание.xlsx");
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.InnerException?.Message ?? ex.Message);
            }
        }

        [HttpPost]
        public async Task<IActionResult> UploadTeacherAvailability(IFormFile file)
        {
            if (file == null)
                return BadRequest("Файл не загружен");

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);

            var model = ExcelHelper.ParseTeacherAvailability(ms.ToArray());

            var teacher = _context.Teachers
                .FirstOrDefault(t => t.FullName == model.TeacherName);

            if (teacher == null)
                return BadRequest("Преподаватель не найден");

            var old = _context.TeacherAvailabilities
                .Where(a => a.TeacherId == teacher.Id);

            _context.TeacherAvailabilities.RemoveRange(old);

            for (int w = 0; w < 2; w++)
                for (int d = 0; d < 6; d++)
                    for (int p = 0; p < 7; p++)
                    {
                        _context.TeacherAvailabilities.Add(new TeacherAvailability
                        {
                            TeacherId = teacher.Id,
                            Week = w,
                            Day = d,
                            Pair = p,
                            Status = model.Availability[w][d][p]
                        });
                    }

            await _context.SaveChangesAsync();

            return Ok();
        }



        [HttpPost]
        public async Task<IActionResult> SaveAvailabilityChanges(
    int teacherId,
    int week,
    int day,
    int pair,
    int status)
        {
            var record = _context.TeacherAvailabilities
                .FirstOrDefault(x =>
                    x.TeacherId == teacherId &&
                    x.Week == week &&
                    x.Day == day &&
                    x.Pair == pair);

            if (record == null)
            {
                record = new TeacherAvailability
                {
                    TeacherId = teacherId,
                    Week = week,
                    Day = day,
                    Pair = pair,
                    Status = status
                };

                _context.TeacherAvailabilities.Add(record);
            }
            else
            {
                record.Status = status;
            }

            await _context.SaveChangesAsync();

            return Ok();
        }

        [HttpGet]
        public IActionResult TeacherAvailabilityMatrix(int? teacherId)
        {
            var teachers = _context.Teachers
                .OrderBy(t => t.FullName)
                .ToList();

            var availability = new List<WebApplication.Models.TeacherAvailability>();

            if (teacherId.HasValue)
            {
                availability = _context.TeacherAvailabilities
                    .Where(a => a.TeacherId == teacherId.Value)
                    .ToList();
            }

            ViewBag.Teachers = teachers;
            ViewBag.SelectedTeacherId = teacherId;
            ViewBag.Availability = availability;

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateAvailabilityCell(
     int teacherId,
     int week,
     int day,
     int pair,
     int status)
        {
            var record = _context.TeacherAvailabilities
                .FirstOrDefault(x =>
                    x.TeacherId == teacherId &&
                    x.Week == week &&
                    x.Day == day &&
                    x.Pair == pair);

            if (record == null)
            {
                record = new WebApplication.Models.TeacherAvailability
                {
                    TeacherId = teacherId,
                    Week = week,
                    Day = day,
                    Pair = pair,
                    Status = status
                };

                _context.TeacherAvailabilities.Add(record);
            }
            else
            {
                record.Status = status;
            }

            await _context.SaveChangesAsync();

            return Ok();
        }


        [HttpPost]
        public async Task<IActionResult> SaveAvailabilityBulk([FromBody] SaveAvailabilityRequest request)
        {
            try
            {
                if (request == null || request.Data == null)
                    return BadRequest("Пустые данные");

                // 🔥 1. Удаляем старые записи
                var existing = _context.TeacherAvailabilities
                    .Where(x => x.TeacherId == request.TeacherId)
                    .ToList();

                _context.TeacherAvailabilities.RemoveRange(existing);

                // ❗ КЛЮЧЕВОЕ ИСПРАВЛЕНИЕ
                await _context.SaveChangesAsync();

                // 🔥 2. Добавляем новые
                foreach (var item in request.Data)
                {
                    _context.TeacherAvailabilities.Add(new TeacherAvailability
                    {
                        TeacherId = request.TeacherId,
                        Week = item.Week,
                        Day = item.Day,
                        Pair = item.Pair,
                        Status = item.Status
                    });
                }

                await _context.SaveChangesAsync();

                return Ok();
            }
            catch (Exception ex)
            {
                // 🔥 ВАЖНО — показать реальную ошибку
                var inner = ex.InnerException?.Message;
                return StatusCode(500, inner ?? ex.Message);
            }
        }

        [HttpPost]
        public IActionResult SaveEditedSchedule([FromBody] EditedSchedule model)
        {
            if (model == null)
                return BadRequest("Пустое расписание");

            HttpContext.Session.SetObject("EditedSchedule", model);

            return Ok();
        }

        [HttpPost]
        public IActionResult EvaluateEditedSchedule([FromBody] EditedSchedule edited)
        {
            if (edited == null || edited.GroupSchedules == null)
                return BadRequest("Нет данных");

            edited.Normalize();

            var schedule = new Schedule();
            foreach (var kvp in edited.GroupSchedules)
            {
                var groupName = kvp.Key;
                var weeks = kvp.Value;
                var days = new List<List<string>>();
                for (int w = 0; w < weeks.Count; w++)
                {
                    for (int d = 0; d < weeks[w].Count; d++)
                    {
                        var pairList = new List<string>();
                        for (int p = 0; p < weeks[w][d].Count; p++)
                            pairList.Add(weeks[w][d][p] ?? "");
                        days.Add(pairList);
                    }
                }
                schedule.GroupSchedules[groupName] = days;
            }

            var evalLogger = LoggerFactory
                .Create(b => b.AddConsole())
                .CreateLogger<ScheduleEvaluator>();
            var evaluator = new ScheduleEvaluator(evalLogger);

            var config = new ScheduleConfig
            {
                TotalDays = 12,
                PairsPerDay = 7,
                MaxLecturesPerDay = 6,
                MaxLecturesPerTeacherPerDay = 4,
                WeeksInSemester = 18
            };

            var result = evaluator.Evaluate(
                new LinkedSchedules { DaySchedule = schedule, EveningSchedule = new Schedule() },
                config);

            var conflictPositions = result.CriticalViolations
                .Select(v => new { week = v.Week, day = v.Day, pair = v.Pair, type = v.Type, desc = v.Description })
                .ToList();

            var conflictHtml = GetEvaluationConflictsHtml(result);

            return Json(new
            {
                totalScore = result.TotalScore,
                teacherConflicts = result.TeacherConflicts,
                auditoriumConflicts = result.AuditoriumConflicts,
                conflictPositions,
                conflictHtml
            });
        }

        // WebApplication/Controllers/HomeController.cs

        [HttpGet]
        public IActionResult DebugScheduleDistribution()
        {
            try
            {
                var allDtg = _context.Disciplines
                    .Include(d => d.Teacher)
                    .Include(d => d.DisciplineTeacherGroups)
                        .ThenInclude(dtg => dtg.Group)
                    .SelectMany(d => d.DisciplineTeacherGroups)
                    .ToList();

                var eveningGroups = _context.Groups
                    .Where(g => g.Name.Contains("1бзЧФ"))
                    .Select(g => g.Name)
                    .ToList();

                var result = new List<string>();
                result.Add("=== ОТЛАДКА РАСПРЕДЕЛЕНИЯ ДЛЯ ВЕЧЕРНИХ ГРУПП ===");

                foreach (var group in eveningGroups.OrderBy(g => g))
                {
                    result.Add($"\n--- Группа: {group} ---");

                    var groupDtg = allDtg.Where(dtg => dtg.Group.Name == group).ToList();

                    if (!groupDtg.Any())
                    {
                        result.Add("   Нет связей с дисциплинами");
                        continue;
                    }

                    foreach (var dtg in groupDtg)
                    {
                        var teacherName = dtg.Teacher?.FullName ?? "Неизвестно";
                        var disciplineName = dtg.Discipline?.Name ?? "Неизвестно";
                        var totalHours = dtg.Discipline?.Hours ?? 0;
                        var weeklyHours = (int)Math.Ceiling((double)totalHours / 18);
                        weeklyHours = Math.Min(weeklyHours, 4);
                        var hoursForTwoWeeks = weeklyHours * 2;

                        result.Add($"   Дисциплина: {disciplineName}");
                        result.Add($"   Преподаватель: {teacherName}");
                        result.Add($"   Часы: всего {totalHours}, в неделю {weeklyHours}, за 2 недели {hoursForTwoWeeks}");
                        result.Add("");
                    }
                }

                return Content(string.Join("\n", result));
            }
            catch (Exception ex)
            {
                return Content($"Ошибка: {ex.Message}");
            }
        }

    }
}