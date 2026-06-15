using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApplication.Models.DbGenerated;
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;

namespace WebApplication.Controllers
{
    public class DatabaseController : Controller
    {
        private readonly universitydbContext _context;
        private readonly ILogger<DatabaseController> _logger;

        public DatabaseController(universitydbContext context, ILogger<DatabaseController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // 📋 Главная страница управления БД
        public IActionResult Index()
        {
            try
            {
                var model = new DatabaseViewModel
                {
                    Teachers = _context.Teachers.Include(t => t.Department).ToList(),
                    Groups = _context.Groups.Include(g => g.Department).ToList(),
                    Disciplines = _context.Disciplines
                        .Include(d => d.Teacher)
                        .Include(d => d.Department)
                        .ToList(),
                    Departments = _context.Departments.ToList(),
                    Auditoria = _context.Auditoria.ToList(),
                    DisciplineTeacherGroups = _context.DisciplineTeacherGroups
                        .Include(dtg => dtg.Discipline)
                        .Include(dtg => dtg.Teacher)
                        .Include(dtg => dtg.Group)
                        .Include(dtg => dtg.Auditorium)
                        .ToList()
                };

                return View(model);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при загрузке данных БД");
                TempData["Error"] = $"Ошибка при загрузке данных: {ex.Message}";
                return View(new DatabaseViewModel());
            }
        }

        // 🗑️ Очистка всей базы данных
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ClearDatabase()
        {
            try
            {
                _logger.LogWarning("⚠️ Начало очистки базы данных");

                using var transaction = await _context.Database.BeginTransactionAsync();

                // Очищаем в правильном порядке (сначала зависимости)
                _context.DisciplineTeacherGroups.RemoveRange(_context.DisciplineTeacherGroups);
                await _context.SaveChangesAsync();

                _context.Disciplines.RemoveRange(_context.Disciplines);
                await _context.SaveChangesAsync();

                _context.Groups.RemoveRange(_context.Groups);
                await _context.SaveChangesAsync();

                _context.Teachers.RemoveRange(_context.Teachers);
                await _context.SaveChangesAsync();

                // Оставляем только базовый департамент (Id=1)
                var departmentsToRemove = _context.Departments.Where(d => d.Id > 1).ToList();
                _context.Departments.RemoveRange(departmentsToRemove);
                await _context.SaveChangesAsync();

                // Аудитории НЕ удаляем — они сохраняются при очистке
                // Доступность преподавателей НЕ удаляем

                await transaction.CommitAsync();

                _logger.LogInformation("✅ База данных успешно очищена");
                TempData["Success"] = "✅ База данных успешно очищена!";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при очистке базы данных");
                TempData["Error"] = $"❌ Ошибка при очистке базы данных: {ex.Message}";
            }

            return RedirectToAction("Index");
        }

        // ➕ Добавление записи
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddTeacher(Teacher teacher)
        {
            try
            {
                // Если департамент не указан, устанавливаем по умолчанию
                if (teacher.DepartmentId == 0)
                {
                    teacher.DepartmentId = 1; // Базовый департамент
                }

                _context.Teachers.Add(teacher);
                await _context.SaveChangesAsync();
                TempData["Success"] = $"✅ Преподаватель {teacher.FullName} добавлен";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при добавлении преподавателя");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddGroup(Group group)
        {
            try
            {
                // Если департамент не указан, устанавливаем по умолчанию
                if (group.DepartmentId == 0)
                {
                    group.DepartmentId = 1; // Базовый департамент
                }

                _context.Groups.Add(group);
                await _context.SaveChangesAsync();
                TempData["Success"] = $"✅ Группа {group.Name} добавлена";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при добавлении группы");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddDiscipline(Discipline discipline)
        {
            try
            {
                // Если департамент не указан, устанавливаем по умолчанию
                if (discipline.DepartmentId == 0)
                {
                    discipline.DepartmentId = 1; // Базовый департамент
                }

                _context.Disciplines.Add(discipline);
                await _context.SaveChangesAsync();
                TempData["Success"] = $"✅ Дисциплина {discipline.Name} добавлена";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при добавлении дисциплины");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        // ✏️ Редактирование записи
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditTeacher(int id, Teacher teacher)
        {
            try
            {
                var existingTeacher = await _context.Teachers.FindAsync(id);
                if (existingTeacher != null)
                {
                    existingTeacher.FullName = teacher.FullName;
                    existingTeacher.DepartmentId = teacher.DepartmentId;
                    existingTeacher.Title = teacher.Title;

                    await _context.SaveChangesAsync();
                    TempData["Success"] = $"✅ Преподаватель {teacher.FullName} обновлен";
                }
                else
                {
                    TempData["Error"] = $"❌ Преподаватель с ID {id} не найден";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при редактировании преподавателя");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditGroup(int id, Group group)
        {
            try
            {
                var existingGroup = await _context.Groups.FindAsync(id);
                if (existingGroup != null)
                {
                    existingGroup.Name = group.Name;
                    existingGroup.DepartmentId = group.DepartmentId;

                    await _context.SaveChangesAsync();
                    TempData["Success"] = $"✅ Группа {group.Name} обновлена";
                }
                else
                {
                    TempData["Error"] = $"❌ Группа с ID {id} не найден";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при редактировании группы");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditDiscipline(int id, Discipline discipline)
        {
            try
            {
                var existingDiscipline = await _context.Disciplines.FindAsync(id);
                if (existingDiscipline != null)
                {
                    existingDiscipline.Name = discipline.Name;
                    existingDiscipline.Hours = discipline.Hours;
                    existingDiscipline.TeacherId = discipline.TeacherId;
                    existingDiscipline.DepartmentId = discipline.DepartmentId;

                    await _context.SaveChangesAsync();
                    TempData["Success"] = $"✅ Дисциплина {discipline.Name} обновлена";
                }
                else
                {
                    TempData["Error"] = $"❌ Дисциплина с ID {id} не найдена";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при редактировании дисциплины");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        // ❌ Удаление записи
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteTeacher(int id)
        {
            try
            {
                var teacher = await _context.Teachers.FindAsync(id);
                if (teacher != null)
                {
                    // Проверяем, есть ли связанные дисциплины
                    var relatedDisciplines = _context.Disciplines.Where(d => d.TeacherId == id).ToList();
                    if (relatedDisciplines.Any())
                    {
                        TempData["Error"] = $"❌ Нельзя удалить преподавателя {teacher.FullName}, так как у него есть связанные дисциплины ({relatedDisciplines.Count})";
                    }
                    else
                    {
                        _context.Teachers.Remove(teacher);
                        await _context.SaveChangesAsync();
                        TempData["Success"] = $"✅ Преподаватель {teacher.FullName} удален";
                    }
                }
                else
                {
                    TempData["Error"] = $"❌ Преподаватель с ID {id} не найден";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при удалении преподавателя");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteGroup(int id)
        {
            try
            {
                var group = await _context.Groups.FindAsync(id);
                if (group != null)
                {
                    // Проверяем, есть ли связанные связи
                    var relatedLinks = _context.DisciplineTeacherGroups.Where(dtg => dtg.GroupId == id).ToList();
                    if (relatedLinks.Any())
                    {
                        TempData["Error"] = $"❌ Нельзя удалить группу {group.Name}, так как у нее есть связанные дисциплины ({relatedLinks.Count})";
                    }
                    else
                    {
                        _context.Groups.Remove(group);
                        await _context.SaveChangesAsync();
                        TempData["Success"] = $"✅ Группа {group.Name} удалена";
                    }
                }
                else
                {
                    TempData["Error"] = $"❌ Группа с ID {id} не найдена";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при удалении группы");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDiscipline(int id)
        {
            try
            {
                var discipline = await _context.Disciplines.FindAsync(id);
                if (discipline != null)
                {
                    // Проверяем, есть ли связанные связи
                    var relatedLinks = _context.DisciplineTeacherGroups.Where(dtg => dtg.DisciplineId == id).ToList();
                    if (relatedLinks.Any())
                    {
                        TempData["Error"] = $"❌ Нельзя удалить дисциплину {discipline.Name}, так как у нее есть связанные группы ({relatedLinks.Count})";
                    }
                    else
                    {
                        _context.Disciplines.Remove(discipline);
                        await _context.SaveChangesAsync();
                        TempData["Success"] = $"✅ Дисциплина {discipline.Name} удалена";
                    }
                }
                else
                {
                    TempData["Error"] = $"❌ Дисциплина с ID {id} не найдена";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при удалении дисциплины");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteLink(int id)
        {
            try
            {
                var link = await _context.DisciplineTeacherGroups.FindAsync(id);
                if (link != null)
                {
                    _context.DisciplineTeacherGroups.Remove(link);
                    await _context.SaveChangesAsync();
                    TempData["Success"] = $"✅ Связь удалена";
                }
                else
                {
                    TempData["Error"] = $"❌ Связь с ID {id} не найдена";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при удалении связи");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        // 📊 Сохранение всех изменений (для массового редактирования)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveAll([FromForm] DatabaseViewModel model)
        {
            try
            {
                // Сохраняем изменения для преподавателей
                if (model.Teachers != null)
                {
                    foreach (var teacher in model.Teachers)
                    {
                        var existingTeacher = await _context.Teachers.FindAsync(teacher.Id);
                        if (existingTeacher != null)
                        {
                            existingTeacher.FullName = teacher.FullName;
                            existingTeacher.DepartmentId = teacher.DepartmentId;
                            existingTeacher.Title = teacher.Title;
                        }
                    }
                }

                // Сохраняем изменения для групп
                if (model.Groups != null)
                {
                    foreach (var group in model.Groups)
                    {
                        var existingGroup = await _context.Groups.FindAsync(group.Id);
                        if (existingGroup != null)
                        {
                            existingGroup.Name = group.Name;
                            existingGroup.DepartmentId = group.DepartmentId;
                        }
                    }
                }

                await _context.SaveChangesAsync();
                TempData["Success"] = "✅ Все изменения успешно сохранены!";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при сохранении изменений");
                TempData["Error"] = $"❌ Ошибка при сохранении: {ex.Message}";
            }

            return RedirectToAction("Index");
        }

        // 🔗 Добавление связи дисциплина-преподаватель-группа
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddLink([FromForm] int disciplineId, [FromForm] int teacherId, [FromForm] int groupId, [FromForm] int auditoriumId)
        {
            try
            {
                var link = new DisciplineTeacherGroup
                {
                    DisciplineId = disciplineId,
                    TeacherId = teacherId,
                    GroupId = groupId,
                    AuditoriumId = auditoriumId
                };

                // Проверяем, не существует ли уже такая связь
                var existingLink = await _context.DisciplineTeacherGroups
                    .FirstOrDefaultAsync(dtg => dtg.DisciplineId == disciplineId &&
                                               dtg.TeacherId == teacherId &&
                                               dtg.GroupId == groupId);

                if (existingLink != null)
                {
                    TempData["Error"] = "❌ Такая связь уже существует";
                }
                else
                {
                    _context.DisciplineTeacherGroups.Add(link);
                    await _context.SaveChangesAsync();
                    TempData["Success"] = "✅ Связь успешно добавлена";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Ошибка при добавлении связи");
                TempData["Error"] = $"Ошибка: {ex.Message}";
            }
            return RedirectToAction("Index");
        }
    }

    // 📋 Модель для представления
    public class DatabaseViewModel
    {
        public List<Teacher> Teachers { get; set; } = new List<Teacher>();
        public List<Group> Groups { get; set; } = new List<Group>();
        public List<Discipline> Disciplines { get; set; } = new List<Discipline>();
        public List<Department> Departments { get; set; } = new List<Department>();
        public List<Auditorium> Auditoria { get; set; } = new List<Auditorium>();
        public List<DisciplineTeacherGroup> DisciplineTeacherGroups { get; set; } = new List<DisciplineTeacherGroup>();

        // Для добавления новых записей
        public Teacher NewTeacher { get; set; } = new Teacher();
        public Group NewGroup { get; set; } = new Group();
        public Discipline NewDiscipline { get; set; } = new Discipline();

        // Для добавления связи
        public int SelectedDisciplineId { get; set; }
        public int SelectedTeacherId { get; set; }
        public int SelectedGroupId { get; set; }
        public int SelectedAuditoriumId { get; set; } = 1; // По умолчанию аудитория 101
    }
}