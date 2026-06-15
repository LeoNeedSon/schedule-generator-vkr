using System.Collections.Generic;

namespace WebApplication.Models
{
    public class HeDiscipline
    {
        public string Name { get; set; }

        public List<string> TeacherNames { get; set; } = new List<string>();

        public List<string> GroupNames { get; set; } = new List<string>();

        public int Hours { get; set; } // ✅ Добавлено свойство часов
    }
}
