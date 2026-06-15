using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

#nullable disable

namespace WebApplication.Models.DbGenerated
{
    public partial class Auditorium
    {
        public Auditorium()
        {
            DisciplineTeacherGroups = new HashSet<DisciplineTeacherGroup>();
        }

        public int Id { get; set; }

        [StringLength(50)]
        public string Name { get; set; }

        public virtual ICollection<DisciplineTeacherGroup> DisciplineTeacherGroups { get; set; }
    }
}