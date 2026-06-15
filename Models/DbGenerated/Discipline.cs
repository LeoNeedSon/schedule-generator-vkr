using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

#nullable disable

namespace WebApplication.Models.DbGenerated
{
    public partial class Discipline
    {
        public Discipline()
        {
            DisciplineTeacherGroups = new HashSet<DisciplineTeacherGroup>();
        }

        public int Id { get; set; }

        [StringLength(50)]
        public string Name { get; set; }

        [NotMapped]
        public int TeacherId { get; set; }
        [NotMapped]
        public int DepartmentId { get; set; }
        [NotMapped]
        public int Hours { get; set; }
        public int Semester { get; set; } = 1;

        [NotMapped]
        public virtual Department Department { get; set; }
        [NotMapped]
        public virtual Teacher Teacher { get; set; }
        public virtual ICollection<DisciplineTeacherGroup> DisciplineTeacherGroups { get; set; }
    }
}