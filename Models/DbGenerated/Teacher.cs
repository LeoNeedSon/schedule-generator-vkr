using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

#nullable disable

namespace WebApplication.Models.DbGenerated
{
    public partial class Teacher
    {
        public Teacher()
        {
            DisciplineTeacherGroups = new HashSet<DisciplineTeacherGroup>();
            Disciplines = new HashSet<Discipline>();
        }

        public int Id { get; set; }

        public string FullName { get; set; }

        public string LastName { get; set; }

        public string FirstName { get; set; }

        public string MiddleName { get; set; }

        public int DepartmentId { get; set; }

        public string Title { get; set; }

        public virtual Department Department { get; set; }

        public virtual ICollection<DisciplineTeacherGroup> DisciplineTeacherGroups { get; set; }

        [NotMapped]
        public virtual ICollection<Discipline> Disciplines { get; set; }

        // короткое отображение
        public string ShortName
        {
            get
            {
                if (!string.IsNullOrEmpty(LastName) &&
                    !string.IsNullOrEmpty(FirstName) &&
                    !string.IsNullOrEmpty(MiddleName))
                {
                    return $"{LastName} {FirstName}.{MiddleName}.";
                }

                return FullName;
            }
        }

        // полное ФИО
        public string FullDisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(LastName))
                {
                    return $"{LastName} {FirstName} {MiddleName}";
                }

                return FullName;
            }
        }
    }
}