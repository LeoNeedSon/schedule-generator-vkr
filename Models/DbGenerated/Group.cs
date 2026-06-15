using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

#nullable disable

namespace WebApplication.Models.DbGenerated
{
    public partial class Group
    {
        public Group()
        {
            DisciplineTeacherGroups = new HashSet<DisciplineTeacherGroup>();
        }

        public int Id { get; set; }

        [StringLength(50)]
        public string Name { get; set; }

        public int DepartmentId { get; set; }

        public virtual Department Department { get; set; }
        public virtual ICollection<DisciplineTeacherGroup> DisciplineTeacherGroups { get; set; }
    }
}