using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
#nullable disable

namespace WebApplication.Models.DbGenerated
{
    public partial class DisciplineTeacherGroup
    {
        public int Id { get; set; }
        public int DisciplineId { get; set; }
        public int TeacherId { get; set; }
        public int GroupId { get; set; }
        public int AuditoriumId { get; set; }
        [Column("Hours")]
        public int Hours { get; set; }
        [Column("lesson_type")]
        public string LessonType { get; set; }

        public virtual Auditorium Auditorium { get; set; }
        public virtual Discipline Discipline { get; set; }
        public virtual Group Group { get; set; }
        public virtual Teacher Teacher { get; set; }
    }
}
