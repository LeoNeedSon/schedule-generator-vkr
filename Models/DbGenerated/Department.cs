using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

#nullable disable

namespace WebApplication.Models.DbGenerated
{
    public partial class Department
    {
        public Department()
        {
            Disciplines = new HashSet<Discipline>();
            Groups = new HashSet<Group>();
            Teachers = new HashSet<Teacher>();
        }

        public int Id { get; set; }

        [StringLength(50)] // 🔹 ДОБАВЬТЕ ЭТОТ АТРИБУТ
        public string Name { get; set; }

        [NotMapped]
        public virtual ICollection<Discipline> Disciplines { get; set; }
        public virtual ICollection<Group> Groups { get; set; }
        public virtual ICollection<Teacher> Teachers { get; set; }
    }
}